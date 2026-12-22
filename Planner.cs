namespace SE2BlueprintTerminal;

/// <summary>One saved blueprint as the list shows it. Plain data; Game\ keeps the real object by Key.</summary>
public sealed record BlueprintEntry(string Key, string Title, int Blocks);

/// <summary>What one blueprint needs, for a single copy.</summary>
public sealed record BlueprintNeeds(string Key, string Title, int Blocks,
    IReadOnlyDictionary<Guid, double> Items, IReadOnlyDictionary<Guid, string> Names);

/// <summary>A recipe some connected station can run.</summary>
public sealed record RecipeInfo(double OutputPerCraft, IReadOnlyList<(Guid Item, double Amount)> Inputs);

/// <summary>What the terminal's network holds and can make at one moment.</summary>
public sealed class NetworkSnapshot
{
    public Dictionary<Guid, double> Stock { get; } = new();
    /// <summary>What the stations' queues will still produce.</summary>
    public Dictionary<Guid, double> Queued { get; } = new();
    /// <summary>What the stations' queues will still use up. It sits in storage but is spoken for.</summary>
    public Dictionary<Guid, double> Reserved { get; } = new();
    public Dictionary<Guid, RecipeInfo> Recipes { get; } = new();
    public Dictionary<Guid, string> Names { get; } = new();
    public int Inventories { get; set; }
    public int Stations { get; set; }
    /// <summary>Stations that are switched off, damaged or without power.</summary>
    public int IdleStations { get; set; }
    /// <summary>True: only what the terminal reaches over conveyors. False: the whole ship/station.</summary>
    public bool ViaConveyors { get; set; }
}

/// <summary>One line of the component table. Missing = Required + ForParts - Stock - Queued (never below 0).</summary>
public sealed record PlanRow(
    Guid Item, string Name,
    double Required,    // the blueprint itself
    double ForParts,    // used up making other components, here or already queued
    double Stock, double Queued, double Missing,
    int Crafts, bool CanProduce);

public sealed record RawShortage(string Name, double Needed, double Stock);

public sealed class Plan
{
    /// <summary>Components of the blueprint, plus intermediate parts that must be made for them.</summary>
    public List<PlanRow> Rows { get; } = new();
    /// <summary>Raw inputs (ore: nothing connected makes them) that run short.</summary>
    public List<RawShortage> RawShortages { get; } = new();
    public bool Complete => Rows.All(r => r.Missing <= 0);
    public bool AnythingToQueue => Rows.Any(r => r.Crafts > 0);
}

/// <summary>
/// Works out what has to be produced. Making a missing component uses up other components the
/// blueprint may need too (heavy duty plates eat steel plates), so demand is pushed down through
/// the recipes until it settles, instead of only comparing the blueprint against storage.
/// </summary>
public static class Planner
{
    private const double Epsilon = 1e-6;
    private const int MaxPasses = 64;   // recipe chains are a few levels deep; this only stops cycles

    public static Plan Compute(IReadOnlyDictionary<Guid, double> required, NetworkSnapshot net, IReadOnlyDictionary<Guid, string>? names = null)
    {
        double Stock(Guid id) => net.Stock.GetValueOrDefault(id);
        double Queued(Guid id) => net.Queued.GetValueOrDefault(id);
        double Reserved(Guid id) => net.Reserved.GetValueOrDefault(id);
        string Name(Guid id) =>
            net.Names.TryGetValue(id, out var n) || (names != null && names.TryGetValue(id, out n)) ? n : id.ToString("N")[..8];

        // Recompute the extra demand from crafting from scratch each pass until nothing changes.
        var extra = new Dictionary<Guid, double>();
        var crafts = new Dictionary<Guid, int>();
        for (int pass = 0; pass < MaxPasses; pass++)
        {
            crafts = new Dictionary<Guid, int>();
            var nextExtra = new Dictionary<Guid, double>();
            foreach (var id in required.Keys.Union(extra.Keys))
            {
                double missing = required.GetValueOrDefault(id) + extra.GetValueOrDefault(id)
                    + Reserved(id) - Stock(id) - Queued(id);
                if (missing <= Epsilon || !net.Recipes.TryGetValue(id, out var recipe) || recipe.OutputPerCraft <= 0)
                    continue;
                int times = (int)Math.Min(int.MaxValue / 2, Math.Ceiling(missing / recipe.OutputPerCraft - Epsilon));
                crafts[id] = times;
                foreach (var (item, amount) in recipe.Inputs)
                    nextExtra[item] = nextExtra.GetValueOrDefault(item) + amount * times;
            }
            bool settled = nextExtra.Count == extra.Count
                && nextExtra.All(kv => Math.Abs(kv.Value - extra.GetValueOrDefault(kv.Key, double.NaN)) < Epsilon);
            extra = nextExtra;
            if (settled)
                break;
        }

        var plan = new Plan();
        foreach (var id in required.Keys.Union(extra.Keys))
        {
            double req = required.GetValueOrDefault(id), parts = extra.GetValueOrDefault(id) + Reserved(id);
            double missing = req + parts - Stock(id) - Queued(id);
            if (missing <= Epsilon)
                missing = 0;
            bool canProduce = net.Recipes.ContainsKey(id);
            if (req <= 0)
            {
                // Not in the blueprint, only needed to make something: worth a line only if short.
                if (missing <= 0)
                    continue;
                if (!canProduce)
                {
                    plan.RawShortages.Add(new RawShortage(Name(id), parts, Stock(id)));
                    continue;
                }
            }
            plan.Rows.Add(new PlanRow(id, Name(id), req, parts, Stock(id), Queued(id), missing,
                crafts.GetValueOrDefault(id), canProduce));
        }
        plan.Rows.Sort((a, b) =>
        {
            int c = (b.Missing > 0).CompareTo(a.Missing > 0);
            return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        });
        plan.RawShortages.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return plan;
    }

    /// <summary>
    /// The rows to produce, basic parts before the parts made out of them. Station queues are
    /// short, so if not everything fits, what did fit is still usable.
    /// </summary>
    public static List<PlanRow> ProductionOrder(Plan plan, NetworkSnapshot net)
    {
        var depth = new Dictionary<Guid, int>();
        int Depth(Guid id)
        {
            if (depth.TryGetValue(id, out var d))
                return d;
            depth[id] = 0;   // also stops cycles
            if (net.Recipes.TryGetValue(id, out var recipe))
                depth[id] = 1 + recipe.Inputs.Select(i => Depth(i.Item)).DefaultIfEmpty(0).Max();
            return depth[id];
        }
        return plan.Rows.Where(r => r.Crafts > 0).OrderBy(r => Depth(r.Item)).ToList();
    }

    /// <summary>Splits a number of crafts over stations as evenly as possible (first ones get the remainder).</summary>
    public static int[] Split(int crafts, int stations)
    {
        if (stations <= 0 || crafts <= 0)
            return Array.Empty<int>();
        var parts = new int[Math.Min(crafts, stations)];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = crafts / parts.Length + (i < crafts % parts.Length ? 1 : 0);
        return parts;
    }

    public static Dictionary<Guid, double> Scale(IReadOnlyDictionary<Guid, double> items, int copies) =>
        items.ToDictionary(kv => kv.Key, kv => kv.Value * copies);
}
