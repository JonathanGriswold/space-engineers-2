using System.Collections.Immutable;
using System.Text;
using Keen.Game2.Simulation.GameSystems.Progression;
using Keen.Game2.Simulation.StreamedUI.Terminal.Inventories;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Core.EngineComponents.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.DCS.Definitions;
using Keen.VRage.DCS.ObjectBuilders;
using Keen.VRage.DCS.Serialization;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Serialization;
using Keen.VRage.Library.Threading;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// Adds the "Blueprint Terminal" block, in two sizes, to the game at load time, without touching
/// game files.
///
/// The definition loader natively supports "partial copy" definitions: take an existing
/// definition, apply a few overrides, give it a new guid. Each entry below is one of those. Both
/// sizes work like the stock Contract Terminal, and have their own models (see OwnModels): the full
/// size one is built around the Trade Terminal, the wall insert around the Wall Insert Conveyor. The
/// drawer opens the connected inventories; the terminal itself stores nothing. The stock blocks are
/// never modified. The definitions are slipped in by wrapping the locator the game uses to find
/// definitions, for whichever set holds the Contract Terminal.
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
    private static readonly Guid Model = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0031");
    private static readonly Guid Lcd = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0032");

    // The wall insert. Same kind as the full size block, which is what makes R switch between them.
    public static readonly Guid InsertBlock = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0041");
    private static readonly Guid InsertServerComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0042");
    private static readonly Guid InsertClientComposite = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0043");
    private static readonly Guid InsertServerPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0044");
    private static readonly Guid InsertClientPrefab = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0045");
    private static readonly Guid InsertBinding = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0046");
    private static readonly Guid InsertModel = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0047");
    private static readonly Guid InsertRecipe = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0048");
    private static readonly Guid InsertLcd = new("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0049");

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

    // How the Trade Terminal and the Wall Insert Conveyor break apart, to go with their meshes.
    private static readonly Guid TradeBreakable = new("318b3ced-36ba-49bc-90c8-c42e0d1a79ec");
    private static readonly Guid InsertBreakable = new("12cd7cb2-93fa-4d6a-9588-4dc14319c914");

    // Component slots of the stock composites.
    private const string ModelSlot = "d358358e-30b3-484a-b8b8-2e5568c7298b";
    private const string BreakableSlot = "bc5652a0-1296-4040-adc3-a2b9c35d5afc";
    private const string LcdSlot = "5717b469-9f52-44b1-91f9-ddf8e85d7270";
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

    // The stock Contract Terminal's three screens. Keeping their ids keeps what players set on them.
    private const string MainScreen = "02f3e5f8-1a80-4d4b-ac05-ef4da0e81f4d";
    private const string SideScreen = "db84fb09-32c3-4468-81d9-6e04a66127d7";
    private const string SmallScreen = "f6d0c64c-3e6b-45fc-a526-3e3351509022";

    // What a zone on a model does when a player points at it.
    private const string OpensTerminal = "25e5525b-ad06-487f-b585-96c7a550c64e";
    private const string OpensInventory = "18ebca70-b1ac-46e0-9965-a3dc257a21b4";
    private const string ConveyorPort = "e4203734-4c68-4490-a77e-7e299ad6839d";
    private const string Particles = "e9f28118-a0cf-4c6c-b6ad-2e0719e6cf5a";

    /// <summary>True for both sizes of the block and its first version.</summary>
    public static bool IsOurs(Guid block) => block == Block || block == InsertBlock || block == OldBlock;

    private static bool IsOurComposite(Guid composite) => composite == ServerComposite || composite == InsertServerComposite;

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

    // The slots of the stock Contract Terminal's composites that ours keep, in order. In a change to a keyed list the
    // game moves every entry that is mentioned to where "Keys" has it, so always give the whole order.
    private static readonly string[] ServerOrder =
    {
        "b7bf405c-71aa-46a1-a5ec-4c690f2ab7e3", "e58b8f69-45da-40d4-82b0-f1a82564a53a", ModelSlot, BreakableSlot, BlockSlot,
        "7dce0918-5edf-4d6c-8d1d-6795781fa1d1", "53af152d-1ca2-45f8-baff-a451bd31ecc3",
        InventorySlot, LcdSlot, "69e278a2-03db-474a-b7ef-7f4b60b86ea5", "40fdba3e-77bb-4506-93c0-81bed75faddd",
    };
    private static readonly string[] ClientOrder =
    {
        "b7bf405c-71aa-46a1-a5ec-4c690f2ab7e3", "e58b8f69-45da-40d4-82b0-f1a82564a53a", "a1687822-b4c2-4bcb-961e-3e44fae3221d",
        ModelSlot, BreakableSlot, BlockSlot, "72e2ef60-d699-48a2-9959-4e246eecdacc", "24f8dfe2-6b3f-4764-a9db-6e4383dcae5d",
        "7dce0918-5edf-4d6c-8d1d-6795781fa1d1", LcdSlot, "5e179bee-f091-4f0c-bec3-6aded4a80fdb", "69e278a2-03db-474a-b7ef-7f4b60b86ea5",
        "5a42995a-d988-4777-8347-7aa310605103",
    };

    /// <summary>A change to a composite's component list: these slots get these definitions.</summary>
    private static string Slots(string[] order, string? removed, params (string Slot, Guid Definition)[] slots) =>
        $$$"""
        {"$DeltaEncoded":true,"Keys":[{{{string.Join(",", order.Select(s => $"\"{s}\""))}}}],
         "Changed":[{{{string.Join(",", slots.Select(s => $$$"""{"Kind":"Update","Index":{{{Array.IndexOf(order, s.Slot)}}},"Value":{"Definition":"{{{s.Definition}}}"}}"""))}}}],
         "Removed":[{{{(removed == null ? "" : $"\"{removed}\"")}}}]}
        """;

    /// <summary>
    /// A box on the model that reacts when a player points at it. Size and position in metres; in
    /// front view +X is to the left and -Z towards the player. tilt = degrees around X. The section is
    /// the part of the mesh that lights up; one that isn't in the mesh lights up the whole block.
    /// Where boxes overlap, the last one in the list wins. The mesh in a zone must not stick out more than
    /// a few cm from the block's collision shape, or the game looks through it: Art\source\aimcheck.py.
    /// </summary>
    private static string Zone(string name, string type, (double X, double Y, double Z) at, (double X, double Y, double Z) size,
        string? section, double tilt = 0, bool backwards = false)
    {
        double half = tilt * Math.PI / 360;
        var turn = backwards ? """{"X":0,"Y":1,"Z":0,"W":0}""" : FormattableString.Invariant($$"""{"X":{{Math.Sin(half)}},"Y":0,"Z":0,"W":{{Math.Cos(half)}}}""");
        return FormattableString.Invariant($$$"""
            {"Name":"{{{name}}}","Transform":{"Transform":{"Position":{"X":{{{at.X}}},"Y":{{{at.Y}}},"Z":{{{at.Z}}}},"Orientation":{{{turn}}}},
              "EulerHint":{"X":{{{tilt}}},"Y":{{{(backwards ? 180 : 0)}}},"Z":0}},
             "Scale":{"X":{{{size.X}}},"Y":{{{size.Y}}},"Z":{{{size.Z}}}},"Type":"{{{type}}}","SupportingFracture":null,
             "HighlightSection":{{{(section == null ? "null" : $$"""{"Id":"{{section}}"}""")}}}}
            """);
    }

    /// <summary>A change to a model's list of zones: takes some away, keeps some, and adds these behind them.</summary>
    private static string Zones(string[] removed, string[] kept, params (string Key, string Zone)[] added) =>
        $$$"""
        {"$DeltaEncoded":true,"Keys":[{{{string.Join(",", kept.Concat(added.Select(z => z.Key)).Select(k => $"\"{k}\""))}}}],
         "Changed":[{{{string.Join(",", added.Select((z, i) => $$$"""{"Kind":"Insert","Index":{{{kept.Length + i}}},"Value":{{{z.Zone}}}}"""))}}}],
         "Removed":[{{{string.Join(",", removed.Select(r => $"\"{r}\""))}}}]}
        """;

    private static string Parts(Guid recipe, string keys, int plates, int motors, int electronics) => Def("2.2.0.1203", "2.2.0.1203",
        "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.CubeBlockRecipeDefinitionObjectBuilder",
        $$"""
        {"Guid":"{{recipe}}","CriticalItems":[
           {"Key":"{{keys}}1","Value":{"Item":"{{SteelPlate}}","Amount":{{plates}}} },
           {"Key":"{{keys}}2","Value":{"Item":"{{Motor}}","Amount":{{motors}}} },
           {"Key":"{{keys}}3","Value":{"Item":"{{ElectronicParts}}","Amount":{{electronics}}} }],
         "OptionalItems":null,"BuildTimePerItem":1299997}
        """);

    // Replaced by the version without own models when those can't be loaded.
    private static Copy[] Copies = Make(ownModels: true);

    private static Copy[] Make(bool ownModels) =>
        All(ownModels).Where(c => ownModels || (c.Guid != Model && c.Guid != Lcd)).ToArray();

    private static Copy[] All(bool ownModels) => new Copy[]
    {
        new(Block, new("ad4ab791-ff02-4a67-93dd-ae8f0a0e5bab"), Def("2.2.0.1442", "2.2.0.1442",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.PowerableBlockDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{Block}}}","UIData":{"Name":"{{{DisplayName}}}"{{{(ownModels ? $$""","Icon":"{G}{{OwnModels.FullIcon}}" """ : "")}}}},
             "Recipe":"{{{Recipe}}}","BlockKind":"{{{Kind}}}","CreativeOnly":false}
            """)),

        // The Trade Terminal's model definition knows the build stages that go with its meshes. Its own
        // zones are for trading and go; ours sit on the same screen and keyboard, plus the drawer.
        new(Model, new("4ab0019c-3741-4117-a772-948ce980b96f"), Def("4.0.0.427", "4.0.0.427",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models.BlockModelComponentDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{Model}}}","Model":"{G}{{{OwnModels.Full}}}","FractureModel":"{G}{{{OwnModels.FullFractured}}}","DamagedModel":"{G}{{{OwnModels.FullDeformed}}}",
             "Dummies":{{{Zones(new[] { "6cc8cb15-f210-445f-8214-255361a9b727", "fb094900-73d3-4998-889c-b36b9d044e46", "69ec1934-4868-424c-8940-768dc4421b76" }, Array.Empty<string>(),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0033", Zone("ParticleEffects", Particles, (.125, .125, .904), (1, 1, 1), null)),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0034", Zone("Screen", OpensTerminal, (-.509, .448, -.6465), (.75, .45, .05), "Terminal01")),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0035", Zone("Keyboard", OpensTerminal, (-.5044, .0115, -.7205), (.5, .3, .05), "Terminal01", tilt: 73)),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0036", Zone("ConveyorBack", ConveyorPort, (.125, .125, 1.1158451), (1.5, 1.5, .05), "ConveyorBack", backwards: true)),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d0037", Zone("Drawer", OpensInventory, (.7035, .0535, -.15), (1.09, .28, .06), "Drawer")))}}},
             "BuildProgressModels":{"$DeltaEncoded":true,"Keys":["cb925461-659e-425e-b66d-49cc4f65668c","913279bc-522b-48ae-99e8-d5f8ff801349"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"Model":"{G}{{{OwnModels.FullFractured}}}"}},
                          {"Kind":"Update","Index":1,"Value":{"Model":"{G}{{{OwnModels.Full}}}"}}],"Removed":[]}}
            """)),

        new(Lcd, new("799101f7-3310-4da2-ac56-b0184ccd2d32"), Def("4.0.0.502", "4.0.0.502",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd.LcdMultiPanelDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{Lcd}}}","Surfaces":{"$DeltaEncoded":true,"Keys":["{{{MainScreen}}}","{{{SideScreen}}}","{{{SmallScreen}}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"MeshPartName":"CustomDisplay01"}},
                          {"Kind":"Update","Index":1,"Value":{"MeshPartName":"CustomDisplay02","AspectRatio":3}},
                          {"Kind":"Update","Index":2,"Value":{"MeshPartName":"CustomDisplay03","Resolution":{"X":256,"Y":128},"AspectRatio":3.25}}],"Removed":[]}}
            """)),

        // The game multiplies these by round(block mass / mass of the parts), at least 1. The parts
        // weigh 1040 kg and a full 2.5 m block of this density about 1050 kg, so the amounts stay as
        // written; that would change from 1560 kg. LogCost shows what the game really made of it.
        new(Recipe, new("3f1662b4-0d5e-4993-87c4-94bc2d7735a5"), Parts(Recipe, "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d002", 22, 10, 4), Standalone: true),

        new(Kind, new("8b84fa18-5e01-46c5-b614-d5d4438e6f8a"), Def("2.2.0.1330", "2.2.0.1330",
            "Game2:Keen.Game2.Simulation.StreamedUI.Categories.BlockKindDefinitionObjectBuilder",
            $$"""
            {"Guid":"{{Kind}}","Name":"{{DisplayName}}",
             "Description":"Pick a blueprint, see which components your storage is missing, and queue them on connected production blocks. The drawer opens the connected inventories. Comes full size and as a wall insert.",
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
            $$$"""
            {"Guid":"{{{ServerComposite}}}",
             "TagSlots":{"$DeltaEncoded":true,"RemovedKeys":["ContractBlockComponent"],"ModifiedKeys":[]},
             "Components":{{{(ownModels
                 ? Slots(ServerOrder, ContractSlot, (ModelSlot, Model), (BreakableSlot, TradeBreakable), (BlockSlot, Block), (InventorySlot, Inventory), (LcdSlot, Lcd))
                 : Slots(ServerOrder, ContractSlot, (BlockSlot, Block), (InventorySlot, Inventory)))}}}}
            """)),

        new(ClientComposite, new("12452eab-0d51-4934-8570-ac035877fa52"), Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{ClientComposite}}}",
             "Components":{{{(ownModels
                 ? Slots(ClientOrder, null, (ModelSlot, Model), (BreakableSlot, TradeBreakable), (BlockSlot, Block), (LcdSlot, Lcd))
                 : Slots(ClientOrder, null, (BlockSlot, Block)))}}}}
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

        // The wall insert: the full size terminal in the Wall Insert Conveyor's place. It goes in even
        // without own models (then it looks like that conveyor), or worlds that have one would lose it.
        new(InsertBlock, Block, Def("2.2.0.1442", "2.2.0.1442",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.PowerableBlockDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{InsertBlock}}}","UIData":{"Name":"{{{DisplayName}}} (Wall Insert)","Icon":"{G}{{{(ownModels ? OwnModels.InsertIcon : "15edb693-a75f-42b3-a341-8d4dca287247")}}}"},
             "PlacerDefinition":"7a5ec376-a288-4120-ad1c-42058fdb54a4","Recipe":"{{{InsertRecipe}}}"}
            """)),

        new(InsertRecipe, new("3f1662b4-0d5e-4993-87c4-94bc2d7735a5"), Parts(InsertRecipe, "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d005", 6, 2, 4), Standalone: true),

        // Keeps the port on its back. The one on the front makes room for the screen and the drawer.
        new(InsertModel, new("9e3e4e01-de3b-4a18-9664-7eff9a8dd8ca"), Def("4.0.0.427", "4.0.0.427",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Models.BlockModelComponentDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{InsertModel}}}",{{{(ownModels ? $$$"""
             "Model":"{G}{{{OwnModels.Insert}}}",
             "BuildProgressModels":{"$DeltaEncoded":true,"Keys":["851cb8f4-cf61-490b-b1a0-ae55d5a61c1b","c941b415-dbe1-46b9-96af-7a5a9e65636f"],
               "Changed":[{"Kind":"Update","Index":1,"Value":{"Model":"{G}{{{OwnModels.Insert}}}"}}],"Removed":[]},
             """ : "")}}}
             "Dummies":{{{Zones(new[] { "00b748ac-7c6f-4df8-8f62-ceadc07872c9" }, new[] { "ac183c88-a1fd-4271-978e-e63c57ef9599", "ce8d66d7-3ad0-44ab-9fea-154171d091a6" },
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d004a", Zone("Screen", OpensTerminal, (.125, .353, -.09), (.80, .46, .05), "Terminal01")),
                 ("b1e9a001-5e2b-4c70-9d1a-3f7c2a6d004b", Zone("Drawer", OpensInventory, (.125, -.22, -.10), (1.04, .42, .06), "Drawer")))}}}}
            """)),

        new(InsertLcd, new("799101f7-3310-4da2-ac56-b0184ccd2d32"), Def("4.0.0.502", "4.0.0.502",
            "Game2:Keen.Game2.Simulation.WorldObjects.CubeBlocks.Lcd.LcdMultiPanelDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{InsertLcd}}}","Surfaces":{"$DeltaEncoded":true,"Keys":["{{{MainScreen}}}"],
               "Changed":[{"Kind":"Update","Index":0,"Value":{"MeshPartName":"CustomDisplay01"}}],"Removed":["{{{SideScreen}}}","{{{SmallScreen}}}"]}}
            """)),

        new(InsertServerComposite, ServerComposite, Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{InsertServerComposite}}}",
             "Components":{{{Slots(ServerOrder, null, (ModelSlot, InsertModel), (BreakableSlot, InsertBreakable), (BlockSlot, InsertBlock), (LcdSlot, InsertLcd))}}}}
            """)),

        new(InsertClientComposite, ClientComposite, Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.DCS.Definitions.EntityCompositeDefinitionObjectBuilder",
            $$$"""
            {"Guid":"{{{InsertClientComposite}}}",
             "Components":{{{Slots(ClientOrder, null, (ModelSlot, InsertModel), (BreakableSlot, InsertBreakable), (BlockSlot, InsertBlock), (LcdSlot, InsertLcd))}}}}
            """)),

        new(InsertServerPrefab, ServerPrefab, Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""{"Guid":"{{InsertServerPrefab}}","_entity":{"Definition":"{{InsertServerComposite}}"} }""")),

        new(InsertClientPrefab, ClientPrefab, Def("2.3.0.1631", "2.2.0.1203",
            "VRage:Keen.VRage.Core.Game.Definitions.PrefabDefinitionObjectBuilder",
            $$"""{"Guid":"{{InsertClientPrefab}}","_entity":{"Definition":"{{InsertClientComposite}}"} }""")),

        new(InsertBinding, Binding, Def("2.2.0.1203", "2.2.0.1203",
            "VRage:Keen.VRage.Multiplayer.Data.PrefabBindingDefinitionObjectBuilder",
            $$"""{"Guid":"{{InsertBinding}}","ServerComposite":"{{InsertServerComposite}}","ClientPrefab":"{{InsertClientPrefab}}"}""")),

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

    private static Dictionary<Guid, Copy> ByGuid = Copies.ToDictionary(c => c.Guid);

    /// <summary>True once the block's definitions went into a set the game loaded.</summary>
    public static volatile bool Injected;

    // Safety net. The game reads our definitions after we hand them over; if a game update ever makes
    // it choke on them, no world would load. So a marker file is left at the two moments it can
    // choke (background read at startup, finishing the set when a world loads) and removed when that
    // moment has passed. Still there on the next start: it went wrong, so that start uses stock looks
    // instead of our own models. If that goes wrong as well, the start after it leaves the blocks out.
    private enum Attempt { OwnModels, StockLook, LeaveOut }
    private static Attempt _attempt;
    private static readonly TimeSpan BackgroundRead = TimeSpan.FromSeconds(30);
    private static volatile bool _marked, _confirmed, _finishing;
    private static bool _costLogged;
    private static DateTime _markedAt;
    private static string? Marker => Log.Path == null ? null : Path.Combine(Path.GetDirectoryName(Log.Path)!, "block-loading.marker");

    private static Attempt ThisAttempt()
    {
        if (Injected || _attempt != Attempt.OwnModels || Marker is not { } marker)
            return _attempt;   // already checked in this run (sets can be requested more than once)
        try
        {
            if (File.Exists(marker))
            {
                bool stockFailed = File.ReadAllText(marker).Contains(nameof(Attempt.StockLook));
                _attempt = stockFailed ? Attempt.LeaveOut : Attempt.StockLook;
            }
            if (_attempt == Attempt.LeaveOut)
                File.Delete(marker);
            else
                Mark(marker);
        }
        catch (IOException ex) { Log.Write($"No load marker: {ex.Message}"); }
        return _attempt;
    }

    private static void Mark(string marker)
    {
        File.WriteAllText(marker, $"The Blueprint Terminal block is being loaded ({_attempt}). See NewBlock.cs.");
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
        if (_costLogged || !SingletonManager.TryGet<DefinitionManager>(out var definitions))
            return;
        foreach (var guid in new[] { Block, InsertBlock })
        {
            if (!definitions.TryGetDefinition(guid, out var found) || found is not CubeBlockDefinition { Items.Length: > 0 } block)
                return;
            Log.Write($"{(guid == Block ? "The full size terminal" : "The wall insert")} costs {string.Join(", ", block.Items.Select(i => $"{(double)i.Amount} x {i.Item.DisplayName}"))}. Weighs {block.Mass} kg.");
        }
        _costLogged = true;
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
        if (!__result && block != null && IsOurComposite(block.Guid))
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
        if (__result && entity.GetComposition()?.Guid is { } guid && (IsOurComposite(guid) || guid == OldServerComposite))
            __result = false;
    }

    /// <summary>
    /// Without the plugin the game removes our block from the ships, but not from everything (a
    /// projection keeps it). If the world is then saved, the saved description of the block names
    /// none of its components while still listing their types, because the game takes the names from
    /// the definition it doesn't have. With the plugin back, the game trips over that and refuses
    /// the whole world. Fill the names in again before it looks.
    /// </summary>
    public static void DeclareSaveRepair(Feature f) =>
        f.Prefix(typeof(EOBUpdateContext), "PrepareMigrations", typeof(NewBlock), nameof(RepairPrefix));

    private static void RepairPrefix(EOBUpdateContext __instance, Func<Guid, EntityObjectBuilder> getDefaultOBForComposite)
    {
        foreach (var guid in new[] { ServerComposite, InsertServerComposite, OldServerComposite })
        {
            if (!__instance.Snapshots.TryGetValue(guid, out var saved))
                continue;
            // Nothing may escape from here: the game's own step would then be skipped for the whole world.
            string why = "its parts have changed since";
            try
            {
                if (saved.Components.Length == saved.ObjectBuilders.Length)
                    continue;
                if (SameParts(saved, getDefaultOBForComposite(guid)))
                {
                    saved.Components = ImmutableArray.Create(saved.Definition.Ids.AsSpan()); // a copy: the game may edit it in place
                    Log.Write($"This world was saved without the plugin. Repaired its description of our block ({guid}); terminals removed by that save stay removed.");
                    continue;
                }
            }
            catch (Exception e)
            {
                why = e.GetType().Name + ": " + e.Message;
            }
            // Do what the game does with a block it doesn't know.
            __instance.Snapshots.Remove(guid);
            __instance.LostComposites.Add(guid);
            Log.Write($"WARNING: this world was saved without the plugin and its description of our block ({guid}) can't be repaired ({why}). Leaving out what is left of it. To keep it, don't save; load an older version of the save.");
        }
    }
    private static bool SameParts(EOBSnapshot saved, EntityObjectBuilder now)
    {
        if (saved.Definition.Ids.Length != saved.ObjectBuilders.Length || now.ObjectBuilders.Count != saved.ObjectBuilders.Length)
            return false;
        // A part with no type on one side is fine, the game itself fills those in.
        for (int i = 0; i < saved.ObjectBuilders.Length; i++)
            if (now.ObjectBuilders[i]?.GetType() is { } today && saved.ObjectBuilders[i] is { } then && today != then)
                return false;
        return true;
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
                if (!stock.ContainsKey(copy.Base) && !ByGuid.ContainsKey(copy.Base))
                {
                    Log.Write($"Set \"{_setName}\" has the Contract Terminal but not {copy.Base}; the game changed it, block not added.");
                    return null;
                }
            }

            var attempt = ThisAttempt();
            if (attempt == Attempt.LeaveOut)
            {
                Log.Write("The last two starts with the block never finished loading, so it is left out this time. Start again to retry.");
                return null;
            }
            if (attempt == Attempt.StockLook)
                Log.Write("The last start never finished loading, so the terminals get a stock look this time. Start again for their own models.");

            Copies = Make(attempt == Attempt.OwnModels && OwnModels.Ready());
            ByGuid = Copies.ToDictionary(c => c.Guid);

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
