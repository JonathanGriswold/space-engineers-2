using System.Collections.Concurrent;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks.Production.ItemConverters;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.ResourceDistribution.Conveyors;
using Keen.Game2.Simulation.WorldObjects.Items;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Multiplayer.Replications.InProcess;
using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// Reads storage and production around a terminal, and queues recipes. All of it is server state,
/// so requests are queued here and run from the server scene's own tick.
/// </summary>
internal static class Production
{
    private static readonly ConcurrentQueue<Action> Work = new();
    private static (int, int, bool) _lastSeen;   // server thread only

    public static void Declare(Feature f) =>
        f.Postfix(typeof(Scene), "Tick", typeof(Production), nameof(TickPostfix));

    private static void TickPostfix(Scene __instance)
    {
        // Every scene ticks through here every frame: get out fast.
        if (Work.IsEmpty || !ReferenceEquals(__instance, Sessions.Server?.Scene))
            return;
        while (Work.TryDequeue(out var work))
            work();
    }

    /// <summary>Counts what the terminal can reach. Any thread; callbacks come on the server thread.</summary>
    public static void Scan(Entity clientBlock, Action<NetworkSnapshot> done, Action<string> failed) =>
        OnServer(clientBlock, block =>
        {
            var snap = Look(block).Snapshot;
            var seen = (snap.Inventories, snap.Stations, snap.ViaConveyors);
            if (seen != _lastSeen)
            {
                _lastSeen = seen;
                Log.Write($"Terminal sees {snap.Inventories} inventories and {snap.Stations} stations {(snap.ViaConveyors ? "by conveyor" : "on the whole ship")}.");
            }
            done(snap);
        }, failed);

    /// <summary>Queues everything still missing for <paramref name="required"/>, judged by storage as it is right now.</summary>
    public static void QueueMissing(Entity clientBlock, IReadOnlyDictionary<Guid, double> required, Action<QueueResult> done, Action<string> failed) =>
        OnServer(clientBlock, block => done(Queue(block, required)), failed);

    private static void OnServer(Entity clientBlock, Action<Entity> work, Action<string> failed)
    {
        // In someone else's multiplayer game the server isn't in this process.
        var pairing = Sessions.Client?.TryGet<IInProcessReplicationPairingProvider>();
        if (Sessions.Server == null || pairing == null)
        {
            failed("only works in single player for now.");
            return;
        }
        Work.Enqueue(() =>
        {
            try
            {
                Entity? block;
                try { block = pairing.GetPairedObject(clientBlock); }
                catch (Exception ex)
                {
                    Log.Write($"No server block for this terminal: {ex.Message}");
                    block = null;
                }
                if (block == null)
                    failed("this terminal no longer exists.");
                else
                    work(block);
            }
            catch (Exception ex)
            {
                Log.Write($"Server work failed: {ex}");
                failed("something went wrong, see the plugin log.");
            }
        });
    }

    /// <summary>The network with the real objects behind the snapshot.</summary>
    private sealed class Network
    {
        public NetworkSnapshot Snapshot { get; } = new();
        public List<Station> Stations { get; } = new();
        /// <summary>The recipe used for each item, by the item's guid.</summary>
        public Dictionary<Guid, ItemRecipeDefinition> Chosen { get; } = new();
    }

    private sealed record Station(ItemConverterComponent Converter, bool Running, HashSet<ItemRecipeDefinition> Recipes);

    private static Network Look(Entity block)
    {
        var net = new Network();
        var snap = net.Snapshot;
        var inventories = ByConveyor(block);
        snap.ViaConveyors = inventories.Count > 0;
        if (!snap.ViaConveyors)
            inventories = WholeShip(block);
        snap.Inventories = inventories.Count;

        var owners = new HashSet<Entity>(ReferenceEqualityComparer.Instance);
        foreach (var inventory in inventories)
        {
            foreach (var stack in inventory.Items)
            {
                if (stack.Definition != null)
                    Add(snap.Stock, snap, stack.Definition, (double)stack.Amount);
            }
            owners.Add(inventory.Entity);
        }

        foreach (var owner in owners)
        {
            foreach (var component in owner.Components)
            {
                if (component is ItemConverterComponent { Definition.MaxQueueSize: > 0 } converter)
                    net.Stations.Add(ReadStation(converter, snap));
            }
        }
        snap.Stations = net.Stations.Count;
        snap.IdleStations = net.Stations.Count(s => !s.Running);
        ChooseRecipes(net);
        return net;
    }

    private static List<InventoryComponent> ByConveyor(Entity block)
    {
        var found = new HashSet<InventoryComponent>(ReferenceEqualityComparer.Instance);
        foreach (var component in block.Components)
        {
            if (component is not InventoryComponent { ConveyorSystem: { } system } own || !system.ConveyorGraph.IsInventoryRegistered(own))
                continue;
            // Both directions: one-way sorters may let things out of a container but not in.
            foreach (var inventory in ConveyorSystemComponent.IterateReachableInventories(own, null, followEdgeDirection: true))
                found.Add(inventory);
            foreach (var inventory in ConveyorSystemComponent.IterateReachableInventories(own, null, followEdgeDirection: false))
                found.Add(inventory);
        }
        return found.ToList();
    }

    private static List<InventoryComponent> WholeShip(Entity block)
    {
        var found = new HashSet<InventoryComponent>(ReferenceEqualityComparer.Instance);
        var grid = block.TryGet<CubeBlockComponent>()?.Grid;
        if (grid == null)
            return new List<InventoryComponent>();
        foreach (var entity in grid.GetAllGridsInShip().Append(grid.Entity).Distinct())
        {
            entity.TryGet<CubeGridComponent>()?.VisitAllBlocksWithComponent<CubeBlockComponent>(b =>
            {
                foreach (var component in b.Entity.Components)
                {
                    if (component is InventoryComponent inventory && !ReferenceEquals(b.Entity, block))
                        found.Add(inventory);
                }
            }, includeSubgrids: false);
        }
        return found.ToList();
    }

    private static Station ReadStation(ItemConverterComponent converter, NetworkSnapshot snap)
    {
        var data = converter.Entity.Data;
        // Inputs leave and outputs arrive together when a craft finishes, so everything still in
        // the queue (the running item included) counts fully on both sides.
        if (data.TryGet<ItemConverterComponent.ConversionQueueItem>(out var running))
            AddQueued(running, snap);
        if (data.TryGet<ItemConverterComponent.ConversionQueueData>(out var queue))
        {
            for (int i = 0; i < queue.ConversionQueue.Count; i++)
                AddQueued(queue.ConversionQueue[i], snap);
        }

        var recipes = new HashSet<ItemRecipeDefinition>(ReferenceEqualityComparer.Instance);
        foreach (var category in converter.Definition.RecipeDefinitions)
        {
            foreach (var list in category.Value)
            {
                foreach (var recipe in list.Recipes)
                {
                    if (recipe != null && !recipe.Outputs.IsDefaultOrEmpty)
                        recipes.Add(recipe);
                }
            }
        }
        return new Station(converter, !data.Has<DisabledTag>(), recipes);
    }

    private static void AddQueued(ItemConverterComponent.ConversionQueueItem item, NetworkSnapshot snap)
    {
        var recipe = item.Recipe.Value;
        if (recipe == null || item.Times <= 0)
            return;
        foreach (var output in recipe.Outputs)
            Add(snap.Queued, snap, output.Item, (double)output.Amount * item.Times);
        foreach (var input in recipe.Inputs)
            Add(snap.Reserved, snap, input.Item, (double)input.Amount * item.Times);
    }

    /// <summary>
    /// One recipe per item: one that a running station has, whose ingredients are around, on as many
    /// stations as possible. The guid only keeps the choice the same from one scan to the next.
    /// </summary>
    private static void ChooseRecipes(Network net)
    {
        var makeable = net.Stations.SelectMany(s => s.Recipes).SelectMany(r => r.Outputs).Select(o => o.Item.Guid).ToHashSet();
        bool Obtainable(ItemRecipeDefinition r) =>
            r.Inputs.All(i => makeable.Contains(i.Item.Guid) || net.Snapshot.Stock.ContainsKey(i.Item.Guid));

        var candidates = net.Stations
            .SelectMany(s => s.Recipes.Select(r => (Recipe: r, s.Running)))
            .GroupBy(x => x.Recipe)
            .Select(g => (Recipe: g.Key, Running: g.Count(x => x.Running), Total: g.Count()))
            .GroupBy(x => x.Recipe.Outputs[0].Item.Guid);
        foreach (var item in candidates)
        {
            var best = item
                .OrderByDescending(x => x.Running > 0)
                .ThenByDescending(x => Obtainable(x.Recipe))
                .ThenByDescending(x => x.Running)
                .ThenByDescending(x => x.Total)
                .ThenBy(x => x.Recipe.Guid)
                .First().Recipe;
            net.Chosen[item.Key] = best;
            Name(net.Snapshot, best.Outputs[0].Item);
            foreach (var input in best.Inputs)
                Name(net.Snapshot, input.Item);
            net.Snapshot.Recipes[item.Key] = new RecipeInfo((double)best.Outputs[0].Amount,
                best.Inputs.Select(i => (i.Item.Guid, (double)i.Amount)).ToList());
        }
    }

    private static QueueResult Queue(Entity block, IReadOnlyDictionary<Guid, double> required)
    {
        var net = Look(block);
        var plan = Planner.Compute(required, net.Snapshot);
        var queued = new List<(string, double)>();
        var didNotFit = new List<(string, double)>();
        var rows = Planner.ProductionOrder(plan, net.Snapshot).ToList();
        Log.Write($"Queue missing pressed: {rows.Count} kinds to make.");
        foreach (var row in rows)
        {
            var recipe = net.Chosen[row.Item];
            var able = net.Stations.Where(s => s.Recipes.Contains(recipe)).ToList();
            if (able.Any(s => s.Running))
                able.RemoveAll(s => !s.Running);

            int left = 0;
            ItemConverterComponent? accepted = null;
            var parts = Planner.Split(row.Crafts, able.Count);
            for (int i = 0; i < parts.Length; i++)
            {
                if (able[i].Converter.TryEnqueueRecipe(recipe, parts[i]))
                    accepted = able[i].Converter;
                else
                    left += parts[i];
            }
            // A full queue still accepts more of what's last in it, so a station that just took
            // some can take the rest too.
            if (left > 0 && accepted != null && accepted.TryEnqueueRecipe(recipe, left))
                left = 0;

            double perCraft = net.Snapshot.Recipes[row.Item].OutputPerCraft;
            if (row.Crafts > left)
                queued.Add((row.Name, (row.Crafts - left) * perCraft));
            if (left > 0)
                didNotFit.Add((row.Name, left * perCraft));
            Log.Write($"Queue {row.Name}: {row.Crafts - left} of {row.Crafts} crafts on {able.Count} station(s).");
        }
        return new QueueResult(queued, didNotFit, Look(block).Snapshot);
    }

    private static void Add(Dictionary<Guid, double> to, NetworkSnapshot snap, ItemDefinition item, double amount)
    {
        to[item.Guid] = to.GetValueOrDefault(item.Guid) + amount;
        Name(snap, item);
    }

    private static void Name(NetworkSnapshot snap, ItemDefinition item)
    {
        if (!snap.Names.ContainsKey(item.Guid))
            snap.Names[item.Guid] = item.DisplayName.ToString();
    }
}
