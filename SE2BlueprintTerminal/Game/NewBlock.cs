using System.Collections.Immutable;
using System.Text;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.Game2.Simulation.StreamedUI.Terminal.Inventories;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Core.EngineComponents.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Serialization;
using Keen.VRage.Library.Threading;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// Adds the "Blueprint Terminal" block to the game at load time, without touching game files.
///
/// The definition loader natively supports "partial copy" definitions: take an existing
/// definition, apply a few overrides, give it a new guid. Each entry below is one of those, based
/// on the stock Contract Terminal, so the new block keeps its model, LCD, placement, conveyor port
/// and drawer. The drawer opens the connected inventories; the terminal itself stores nothing. The
/// stock Contract Terminal is never modified. The definitions are slipped in by wrapping the locator
/// the game uses to find definitions, for whichever set holds the Contract Terminal.
/// </summary>
internal static class NewBlock
{
    public const string DisplayName = "Blueprint Terminal";

    // Never change these guids: worlds saved with the block refer to them.
    public static readonly Guid Block = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0011");
    private static readonly Guid ServerComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0012");
    private static readonly Guid ClientComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0013");
    private static readonly Guid ServerPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0014");
    private static readonly Guid ClientPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0015");
    private static readonly Guid Binding = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0016");
    private static readonly Guid Inventory = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0017");
    private static readonly Guid Recipe = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0018");
    private static readonly Guid Kind = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0008");
    private static readonly Guid Group = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0009");

    // The first version of the block, based on the Trade Terminal. No longer in the block picker,
    // but still defined and working, so worlds that already have one keep loading.
    private static readonly Guid OldBlock = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0001");
    private static readonly Guid OldServerComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0002");
    private static readonly Guid OldClientComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0003");
    private static readonly Guid OldServerPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0004");
    private static readonly Guid OldClientPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0005");
    private static readonly Guid OldBinding = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0006");
    private static readonly Guid OldInventory = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0007");
    private static readonly Guid OldKind = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0019");

    // Component slots of the stock composites.
    private const string BlockSlot = "4f2bc5f9-6a6d-4347-a1eb-5937cbce6727";
    private const string InventorySlot = "45ee7b55-faa0-4885-96b2-692b28134f53";
    private const string ContractSlot = "3e84ee8b-809f-48a0-9cba-58b8789b270c";
    private const string TradeInventorySlot = "3ecff74d-2278-4331-8e46-43b34469fb44";
    private const string TradeInventoryProviderSlot = "d901fd52-a5b5-4f83-b818-95788f05fe83";
    private const string TraderSlot = "4fa09c06-c456-460a-83e7-818e98c4a208";

    private const string ComponentsSubcategory = "660ba468-402b-4490-aa33-4874a9a1cb2b";

    // Build cost.
    private const string SteelPlate = "292eba9e-e5f8-4951-8038-e476a677b584";
    private const string Motor = "13fe6b89-4d27-4291-88c0-d0ba06065fa0";
    private const string ElectronicParts = "3df97616-e714-4ddc-baa6-d8fa2df800ce";

    /// <summary>True for the block and its first version.</summary>
    public static bool IsOurs(Guid block) => block == Block || block == OldBlock;

    /// <summary>
    /// One added definition. Normally "Base with these overrides"; Standalone = a complete definition
    /// of its own, where Base only says what type it is.
    /// </summary>
    private sealed record Copy(Guid Guid, Guid Base, string Json, bool Standalone = false);

    // $Bundles = the schema version each snippet is written in (same as the stock files), so the
    // game's own migrations bring it up to date on newer builds.
    private static string Def(string game, string vrage, string type, string body) =>
        $$"""{"$Bundles":{"Game2":"{{game}}","System.Runtime":"1.0.0.0","VRage":"{{vrage}}"},"$Type":"{{type}}","$Value":{{body}}}""";

    // The stock inventory is bottomless. Ours accepts nothing, so the terminal has no storage of its
    // own: the inventory is only its foothold on the conveyors.
    private static string NoStorage(Guid guid) => Def("2.2.0.1203", "2.2.0.1203",
        "Game2:Keen.Game2.Simulation.WorldObjects.Items.InventoryDefinitionObjectBuilder",
        $$"""{"Guid":"{{guid}}","WhitelistedTypes":"PresetNone"}""");

    private static readonly Copy[] Copies =
    {
        new(Block, new("ad4ab791-ff02-4a67-93dd-ae8f0a0e5bab"), Def("2.2.0.1442", "2.2.0.1442",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.PowerableBlockDefinitionObjectBuilder",
            $$"""{"Guid":"{{Block}}","UIData":{"Name":"{{DisplayName}}"},"Recipe":"{{Recipe}}","BlockKind":"{{Kind}}","CreativeOnly":false}""")),

        // The game multiplies these by round(block mass / mass of the parts), at least 1. The parts
        // weigh 1040 kg and a full 2.5 m block of this density about 1050 kg, so the amounts stay as
        // written; that would change from 1560 kg. LogCost shows what the game really made of it.
        new(Recipe, new("3f1662b4-0d5e-4993-87c4-94bc2d7735a5"), Def("2.2.0.1203", "2.2.0.1203",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.CubeBlockRecipeDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{Recipe}}","CriticalItems":[
               {"Key":"b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0021","Value":{"Item":"{{SteelPlate}}","Amount":22} },
               {"Key":"b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0022","Value":{"Item":"{{Motor}}","Amount":10} },
               {"Key":"b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0023","Value":{"Item":"{{ElectronicParts}}","Amount":4} }],
             "OptionalItems":null,"BuildTimePerItem":1299997}
            """), Standalone: true),

        new(Kind, new("8b84fa18-5e01-46c5-b614-d5d4438e6f8a"), Def("2.2.0.1330", "2.2.0.1330",
            "Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{Kind}}","Name":"{{DisplayName}}",
             "Description":"Pick a blueprint, see which components your storage is missing, and queue them on connected production blocks. The drawer opens the connected inventories.",
             "OrderingPriority":0,"BlockGroups":[{"Key":"872b7264-34cf-45fe-b411-44105c52bf93","Value":"{{Group}}"}]}
            """), Standalone: true),

        // Its own tile in the block picker, next to the assemblers (Production > Components) rather
        // than among the creative-only trade and contract blocks.
        new(Group, new("73bdef7d-8a90-43cb-9392-9091eb51e6ca"), Def("2.2.0.1330", "2.2.0.1330",
            "Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockGroupDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{Group}}","Name":"{{DisplayName}}","Order":100,
             "Subcategories":[{"Key":"fc47fd07-c4e4-4c08-a23f-c30714e441b6","Value":"{{ComponentsSubcategory}}"}],"BlockKinds":[]}
            """), Standalone: true),

        new(Inventory, new("197168b5-7179-41cf-a31f-dfb60bda7c2e"), NoStorage(Inventory)),

        // Without the contract component the game does not let players claim contracts here. With it, it
        // would put the rewards in our inventory, which accepts nothing, and they would be lost.
        new(ServerComposite, new("84f519ef-0234-4445-94da-6a5897581c42"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{ServerComposite}}",
             "TagSlots":{"$DeltaEncoded":true,"RemovedKeys":["ContractBlockComponent"],"ModifiedKeys":[]},
             "Components":{"$DeltaEncoded":true,"Keys":["{{BlockSlot}}","{{InventorySlot}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"Definition":"{{Block}}"} },
                          {"Kind":"Update","Index":1,"Value":{"Definition":"{{Inventory}}"} }],"Removed":["{{ContractSlot}}"]} }
            """)),

        new(ClientComposite, new("12452eab-0d51-4934-8570-ac035877fa52"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{ClientComposite}}",
             "Components":{"$DeltaEncoded":true,"Keys":["{{BlockSlot}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"Definition":"{{Block}}"} }],"Removed":[]} }
            """)),

        new(ServerPrefab, new("d574e3c3-cd10-4451-97e2-c89474104642"), Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{ServerPrefab}}","_entity":{"Definition":"{{ServerComposite}}",
             "ObjectBuilders":{"$DeltaEncoded":true,"Keys":[],"Changed":[],"Removed":["{{ContractSlot}}"]} } }
            """)),

        new(ClientPrefab, new("b9be8497-55e7-43ce-895a-f2ba34604ec7"), Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""{"Guid":"{{ClientPrefab}}","_entity":{"Definition":"{{ClientComposite}}"} }""")),

        new(Binding, new("65a84ce3-01a2-4970-b956-98d557be55bf"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.Multiplayer.Data.PrefabBindingDefinitionObjectBuilder",
            $$"""{"Guid":"{{Binding}}","ServerComposite":"{{ServerComposite}}","ClientPrefab":"{{ClientPrefab}}"}""")),

        // From here on: the first version of the block. Being in no group keeps it out of the picker.
        new(OldBlock, new("49406a26-6959-4c70-87df-81e93ccb8316"), Def("2.2.0.1442", "2.2.0.1442",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.PowerableBlockDefinitionObjectBuilder",
            $$"""{"Guid":"{{OldBlock}}","UIData":{"Name":"{{DisplayName}} (old)"},"BlockKind":"{{OldKind}}","CreativeOnly":false}""")),

        new(OldKind, new("8b84fa18-5e01-46c5-b614-d5d4438e6f8a"), Def("2.2.0.1330", "2.2.0.1330",
            "Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{OldKind}}","Name":"{{DisplayName}} (old)","Description":"Replaced by the {{DisplayName}}.",
             "OrderingPriority":0,"BlockGroups":[]}
            """), Standalone: true),

        new(OldInventory, new("b2670899-cce1-4f1d-86aa-73aa4c1c4853"), NoStorage(OldInventory)),

        new(OldServerComposite, new("20537526-45e8-4bef-bb69-2a1656337f7d"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{OldServerComposite}}",
             "TagSlots":{"$DeltaEncoded":true,"RemovedKeys":["TradingInventoryProviderComponent","TraderComponent"],"ModifiedKeys":[]},
             "Components":{"$DeltaEncoded":true,"Keys":["{{BlockSlot}}","{{TradeInventorySlot}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"Definition":"{{OldBlock}}"} },
                          {"Kind":"Update","Index":1,"Value":{"Definition":"{{OldInventory}}"} }],
               "Removed":["{{TradeInventoryProviderSlot}}","{{TraderSlot}}"]} }
            """)),

        new(OldClientComposite, new("ce84c8a1-ef61-492c-8890-d5b5dd5eeaed"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{OldClientComposite}}",
             "Components":{"$DeltaEncoded":true,"Keys":["{{BlockSlot}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"Definition":"{{OldBlock}}"} }],"Removed":[]} }
            """)),

        new(OldServerPrefab, new("82218f59-3722-4804-a26c-014220246084"), Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{OldServerPrefab}}","_entity":{"Definition":"{{OldServerComposite}}",
             "ObjectBuilders":{"$DeltaEncoded":true,"Keys":[],"Changed":[],"Removed":["{{TradeInventoryProviderSlot}}","{{TraderSlot}}"]} } }
            """)),

        new(OldClientPrefab, new("b479333f-e879-4f5a-a476-c03142bc49d8"), Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""{"Guid":"{{OldClientPrefab}}","_entity":{"Definition":"{{OldClientComposite}}"} }""")),

        new(OldBinding, new("74207634-878a-4629-beb9-b9754c6d8a51"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.Multiplayer.Data.PrefabBindingDefinitionObjectBuilder",
            $$"""{"Guid":"{{OldBinding}}","ServerComposite":"{{OldServerComposite}}","ClientPrefab":"{{OldClientPrefab}}"}""")),
    };

    private static readonly Dictionary<Guid, Copy> ByGuid = Copies.ToDictionary(c => c.Guid);

    /// <summary>True once the block's definitions went into a set the game loaded.</summary>
    public static volatile bool Injected;

    // Safety net. The game reads our definitions after we hand them over; if a game update ever makes
    // it choke on them, no world would load. So a marker file is left at the two moments it can
    // choke (background read at startup, finishing the set when a world loads) and removed when that
    // moment has passed. Still there on the next start: it went wrong, so leave the block out once.
    private static readonly TimeSpan BackgroundRead = TimeSpan.FromSeconds(30);
    private static volatile bool _marked, _confirmed, _finishing;
    private static bool _costLogged;
    private static DateTime _markedAt;
    private static string? Marker => Log.Path == null ? null : Path.Combine(Path.GetDirectoryName(Log.Path)!, "block-loading.marker");

    private static bool LastLoadFailed()
    {
        if (Injected || Marker is not { } marker)
            return false;   // already checked in this run (sets can be requested more than once)
        try
        {
            if (File.Exists(marker))
            {
                File.Delete(marker);
                return true;
            }
            Mark(marker);
        }
        catch (IOException ex) { Log.Write($"No load marker: {ex.Message}"); }
        return false;
    }

    private static void Mark(string marker)
    {
        File.WriteAllText(marker, "The Blueprint Terminal block is being loaded. See NewBlock.cs.");
        _markedAt = DateTime.UtcNow;
        _marked = true;
    }

    private static void FinishingPrefix()
    {
        if (!Injected || _confirmed || _finishing || Marker is not { } marker)
            return;
        _finishing = true;
        Mark(marker);
    }

    /// <summary>Engine thread, 1 Hz: takes the marker away once a dangerous moment has passed.</summary>
    public static void ConfirmLoaded()
    {
        if (_confirmed)
            LogCost();
        if (_confirmed || !Injected || Marker is not { } marker)
            return;
        if (SingletonManager.TryGet<DefinitionManager>(out var definitions) && definitions.TryGetDefinition(Block, out _))
        {
            _confirmed = true;
            File.Delete(marker);
            Log.Write("The game loaded the block.");
        }
        else if (_marked && !_finishing && DateTime.UtcNow - _markedAt > BackgroundRead)
        {
            // Sitting in the main menu: the set is only finished when a world loads, which may be never.
            _marked = false;
            File.Delete(marker);
        }
    }

    /// <summary>The game works out the final part counts itself while a world loads, so log what came out.</summary>
    private static void LogCost()
    {
        if (_costLogged || !SingletonManager.TryGet<DefinitionManager>(out var definitions)
            || !definitions.TryGetDefinition(Block, out var found) || found is not CubeBlockDefinition { Items.Length: > 0 } block)
            return;
        _costLogged = true;
        Log.Write($"Build cost: {string.Join(", ", block.Items.Select(i => $"{(double)i.Amount} x {i.Item.DisplayName}"))}. Weighs {block.Mass} kg.");
    }

    public static void Declare(Feature f)
    {
        f.Postfix(typeof(ProjectBasedDefinitionSetManagerComponent), "GetDefinitionLocator", typeof(NewBlock), nameof(LocatorPostfix));
        f.Prefix(typeof(PreloadDefinitionSetLoaderComponent), "FinalizePush", typeof(NewBlock), nameof(FinishingPrefix));
        f.Need("installed before the world definitions load", () =>
        {
            // The hook only helps for sets that load after it. Say so instead of failing silently.
            if (SingletonManager.TryGet<DefinitionManager>(out var loaded) && loaded.TryGetDefinition(Copies[0].Base, out _))
                Log.Write("WARNING: the Contract Terminal was already loaded when the block hook was installed; the new block appears only if the definitions load again.");
            return true;
        });
    }

    /// <summary>
    /// With progression on, blocks no contract or research unlocks stay locked forever, and nothing
    /// in the stock game can unlock this one. Always allow it.
    /// </summary>
    public static void DeclareUnlock(Feature f) =>
        f.Postfix(typeof(ProgressionSessionComponent), "IsBlockUnlocked", typeof(NewBlock), nameof(UnlockedPostfix));

    private static void UnlockedPostfix(EntityCompositeDefinition block, ref bool __result)
    {
        if (!__result && block != null && block.Guid == ServerComposite)
            __result = true;
    }

    /// <summary>
    /// The terminal's own inventory holds nothing and is only its foothold on the conveyors, so it
    /// is left out of the containers the inventory screen lists.
    /// </summary>
    public static void DeclareNoContainer(Feature f) =>
        f.Postfix(typeof(StreamedInventorySessionComponent), "IsBlockEligible", typeof(NewBlock), nameof(ListedPostfix), args: new[] { typeof(Entity) });

    private static void ListedPostfix(Entity entity, ref bool __result)
    {
        if (__result && entity.GetComposition()?.Guid is { } guid && (guid == ServerComposite || guid == OldServerComposite))
            __result = false;
    }

    private static void LocatorPostfix(string setName, ref IDefinitionObjectBuilderLocator __result)
    {
        Log.Write($"Definition set \"{setName}\" requested.");
        __result = new InjectingLocator(__result, setName);
    }

    /// <summary>The game's locator plus our copies.</summary>
    [WithLifetimeAdapter(typeof(DefaultLifetimeAdapter))]
    private sealed class InjectingLocator : IDefinitionObjectBuilderLocator
    {
        private readonly IDefinitionObjectBuilderLocator _inner;
        private readonly string _setName;
        private IDefinitionLoader? _loader;

        public InjectingLocator(IDefinitionObjectBuilderLocator inner, string setName)
        {
            _inner = inner;
            _setName = setName;
        }

        public void BeforeLoading(IDefinitionLoader loader)
        {
            _loader = loader;
            _inner.BeforeLoading(loader);
        }

        public Keen.VRage.Library.Threading.Task<DictionaryReader<Guid, DefinitionLoadingData>> GetDefinitionsAsync()
        {
            var task = _inner.GetDefinitionsAsync();
            // The stock list locator answers at once. If a build ever makes it really async, leave
            // the game's answer alone rather than block here.
            if (!task.IsCompleted)
            {
                Log.Write($"Set \"{_setName}\" loads asynchronously; the block was not added.");
                return task;
            }
            var stock = task.GetAwaiter().GetResult();
            try
            {
                var merged = Merge(stock);
                if (merged != null)
                    return new Keen.VRage.Library.Threading.Task<DictionaryReader<Guid, DefinitionLoadingData>>(merged);
            }
            catch (Exception ex)
            {
                Log.Write($"Adding the block to set \"{_setName}\" failed, the game loads without it: {ex}");
            }
            return new Keen.VRage.Library.Threading.Task<DictionaryReader<Guid, DefinitionLoadingData>>(stock);
        }

        private Dictionary<Guid, DefinitionLoadingData>? Merge(DictionaryReader<Guid, DefinitionLoadingData> stock)
        {
            if (!stock.ContainsKey(Copies[0].Base))
                return null;   // some other set
            if (!stock.ContainsKey(new Guid(ComponentsSubcategory)))
            {
                Log.Write($"Set \"{_setName}\" has no Production > Components picker section any more; block not added.");
                return null;
            }
            foreach (var copy in Copies)
            {
                if (!stock.ContainsKey(copy.Base))
                {
                    Log.Write($"Set \"{_setName}\" has the Contract Terminal but not {copy.Base}; the game changed it, block not added.");
                    return null;
                }
            }

            if (LastLoadFailed())
            {
                Log.Write("The last start with the block never finished loading, so it is left out this time. Start again to retry.");
                return null;
            }

            var all = new Dictionary<Guid, DefinitionLoadingData>();
            foreach (var (guid, data) in stock)
                all[guid] = data;
            foreach (var copy in Copies)
            {
                var b = all[copy.Base];
                if (copy.Standalone)
                {
                    all[copy.Guid] = new DefinitionLoadingData(copy.Guid, b.Type);
                    continue;
                }
                // The loader reaches a partial copy through its base's list, not by itself.
                all[copy.Base] = new DefinitionLoadingData(b.Guid, b.Type, b.PriorityOverrides,
                    (b.PartialDefinitions.IsDefault ? ImmutableArray<Guid>.Empty : b.PartialDefinitions).Add(copy.Guid), b.PartialKind, b.BaseGuid, b.Flags);
                all[copy.Guid] = new DefinitionLoadingData(copy.Guid, b.Type, PartialDefinitionKind.Copy, copy.Base);
            }
            Injected = true;
            Log.Write($"Added \"{DisplayName}\" to set \"{_setName}\" ({Copies.Length} definitions on top of {stock.Count}).");
            return all;
        }

        public SerializationContext GetDefinitionContext(Guid definitionGuid)
        {
            if (!ByGuid.TryGetValue(definitionGuid, out var copy))
                return _inner.GetDefinitionContext(definitionGuid);
            var bytes = Encoding.UTF8.GetBytes(copy.Json);
            var services = default(ServiceLocatorContext.Builder);
            _loader!.ConfigureServices(definitionGuid, ref services);
            return new SerializationContext(new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: true),
                GetDebugName(definitionGuid), services);
        }

        public string GetDebugName(Guid definitionGuid) =>
            ByGuid.ContainsKey(definitionGuid) ? $"SE2BlueprintTerminal/{definitionGuid}.def" : _inner.GetDebugName(definitionGuid);

        public bool TryGetInstance(Guid definitionGuid, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out Definition instance)
        {
            if (!ByGuid.ContainsKey(definitionGuid))
                return _inner.TryGetInstance(definitionGuid, out instance);
            instance = null;
            return false;
        }
    }
}
