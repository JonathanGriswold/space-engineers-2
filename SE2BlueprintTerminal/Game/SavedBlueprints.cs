using System.Collections.Concurrent;
using Keen.Game2.Client.GameSystems.Blueprints;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.Library.Threading;
using SE2Core;
using KTask = Keen.VRage.Library.Threading.Task;

namespace SE2BlueprintTerminal.Game;

/// <summary>The player's saved and Workshop blueprints, through the game's own blueprint service.</summary>
internal sealed class SavedBlueprints
{
    private readonly object _lifetime;
    private readonly ConcurrentDictionary<string, Blueprint> _byKey = new();

    /// <param name="lifetime">
    /// The terminal screen's own lifetime. The game ends it when the screen goes away, which stops
    /// any loading still under way. One of our own that is never ended is reported as an error when
    /// the game exits.
    /// </param>
    public SavedBlueprints(object lifetime) => _lifetime = lifetime;

    private bool Closed => TaskLifetime.IsLifetimeExplicitlyExpired(_lifetime);

    /// <summary>
    /// Calls <paramref name="done"/> with the local blueprints at once, then again with the
    /// Workshop ones added (those can take a while, or fail when Steam is offline).
    /// </summary>
    public void List(bool forceRefresh, Action<IReadOnlyList<BlueprintEntry>, bool> done, Action<string> failed) =>
        ListAsync(forceRefresh, done, failed).SkipWait();

    /// <summary>Loads one blueprint and adds up what its blocks are built from.</summary>
    public void Needs(string key, Action<BlueprintNeeds> done, Action<string> failed) =>
        NeedsAsync(key, done, failed).SkipWait();

    private async KTask ListAsync(bool forceRefresh, Action<IReadOnlyList<BlueprintEntry>, bool> done, Action<string> failed)
    {
        await KTask.SetLifetime(_lifetime);
        var service = Sessions.Client?.TryGet<IBlueprints>();
        if (service == null)
        {
            failed("no world is loaded.");
            return;
        }
        var entries = new List<BlueprintEntry>();
        bool localDone = false;
        try
        {
            await foreach (var blueprint in service.EnumerateAllAsync(UGCEnumerationFlags.IncludeLocal, forceRefresh))
                AddEntry(blueprint, entries);
            done(Sorted(entries), false);
            localDone = true;
            int local = entries.Count;
            await foreach (var blueprint in service.EnumerateAllAsync(UGCEnumerationFlags.IncludeExternal, forceRefresh))
                AddEntry(blueprint, entries);
            done(Sorted(entries), true);
            Log.Write($"Blueprints: {local} local, {entries.Count - local} from the Workshop.");
        }
        catch (OperationCanceledException) when (Closed) { }   // the terminal was closed meanwhile
        catch (Exception ex)
        {
            Log.Write($"Listing {(localDone ? "Workshop" : "local")} blueprints failed: {ex.Message}");
            if (localDone)
                done(Sorted(entries), true);   // the local ones are still good
            else
                failed(ex.Message);
        }
    }

    private void AddEntry(Blueprint blueprint, List<BlueprintEntry> entries)
    {
        try
        {
            string key = $"{blueprint.Id.Id}|{blueprint.Id.UGCItemId}";
            string? title = blueprint.Meta.BaseMetadata?.Title;
            _byKey[key] = blueprint;
            entries.Add(new BlueprintEntry(key, string.IsNullOrWhiteSpace(title) ? blueprint.Id.ToString() : title, blueprint.Meta.BlockCount));
        }
        catch (Exception ex)
        {
            Log.Write($"Skipped an unreadable blueprint: {ex.Message}");
        }
    }

    private static IReadOnlyList<BlueprintEntry> Sorted(List<BlueprintEntry> entries) =>
        entries.OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    private async KTask NeedsAsync(string key, Action<BlueprintNeeds> done, Action<string> failed)
    {
        await KTask.SetLifetime(_lifetime);
        try
        {
            if (!_byKey.TryGetValue(key, out var blueprint))
            {
                failed("it is no longer in the list, refresh it.");
                return;
            }
            var loaded = await blueprint.TryLoadGridAsync(_lifetime);
            if (loaded == null)
            {
                failed("the game could not open it.");
                return;
            }
            string title = blueprint.Meta.BaseMetadata?.Title ?? blueprint.Id.ToString();
            done(AddUp(key, title, loaded.Bundle));
        }
        catch (OperationCanceledException) when (Closed) { }   // the terminal was closed meanwhile
        catch (Exception ex)
        {
            Log.Write($"Loading blueprint {key} failed: {ex}");
            failed(ex.Message);
        }
    }

    private static BlueprintNeeds AddUp(string key, string title, EntityBundle bundle)
    {
        int blocks = 0;
        var items = new Dictionary<Guid, double>();
        var names = new Dictionary<Guid, string>();
        // Subgrids are roots of their own; each root's direct children are its blocks.
        foreach (var grid in bundle.RootBuilders)
        {
            foreach (var child in grid.TryGetDirectChilds())
            {
                var block = child.Definition.TryGetDefinition<CubeBlockComponent, CubeBlockDefinition>();
                if (block == null)
                    continue;
                blocks++;
                foreach (var item in block.Items)
                {
                    var id = item.Item.Guid;
                    items[id] = items.GetValueOrDefault(id) + (double)item.Amount;
                    if (!names.ContainsKey(id))
                        names[id] = item.Item.DisplayName.ToString();
                }
            }
        }
        Log.Write($"Blueprint \"{title}\": {blocks} blocks, {items.Count} kinds of component.");
        return new BlueprintNeeds(key, title, blocks, items, names);
    }
}
