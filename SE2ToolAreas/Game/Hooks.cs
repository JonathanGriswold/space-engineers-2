using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels;
using Keen.VRage.Core;
using Keen.VRage.Core.Input;
using Keen.VRage.DCS.Scenes;
using Keen.VRage.Input.EngineComponents;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2ToolAreas.Game;

/// <summary>
/// Features:
///  - "Tool area scan": server tick reads every drill/grinder/welder block's working sphere.
///  - "Tool area outlines": draws them while a block is in hand (Numpad5 cycles Auto/Always/Off).
///  - "Ghost block area": also outlines the block being placed, from learned per-type offsets.
/// </summary>
[FeatureDeclarations]
internal static class Hooks
{
    public static Feature ScanFeature = null!, Outlines = null!, Ghost = null!;

    private static readonly DigitalInput ModeKey = PluginKeys.Get("mode", "Keyboard::Numpad5");
    private static bool _inputHooked, _modeKeyWasDown, _loaded, _firstScan, _firstDraw;

    public static void Declare()
    {
        ScanFeature = Feature.Define("Tool area scan", f =>
        {
            f.Postfix(typeof(Scene), "Tick", typeof(Hooks), nameof(SceneTickPostfix));
            Scan.DrillPrimary = f.NeedField(typeof(DrillComponent), "_primaryTransform");
            Scan.DrillSecondary = f.NeedField(typeof(DrillComponent), "_secondaryTransform");
            Scan.DrillDefinitionField = f.NeedField(typeof(DrillComponent), "_definition");
            Scan.DrillWorldTransform = f.NeedMethod(typeof(DrillComponent), "GetDrillWorldTransform");
            Scan.AreaQuerySphere = f.NeedMethod(typeof(AreaIntegrityToolEntityDetectorComponent), "GetQuerySphere");
        });

        Outlines = Feature.Define("Tool area outlines", f =>
        {
            f.Postfix(typeof(UI3DSessionComponent), "UpdateTransform", typeof(Hooks), nameof(UpdateTransformPostfix));
        }, ScanFeature);

        Ghost = Feature.Define("Ghost block area", f =>
        {
            f.Postfix(typeof(BlockPlacerEntityComponent), "LoadBundleToPreview", typeof(Hooks), nameof(LoadBundlePostfix));
        }, Outlines);
    }

    /// <summary>Engine thread, 1 Hz (called by the plugin's pump).</summary>
    public static void Tick() => Outlines.Run(() =>
    {
        if (!_loaded)
        {
            _loaded = true;
            AreaModel.Load();
        }
        AreaModel.SaveIfDirty();
        if (Sessions.Server == null && AreaModel.Placed.Length > 0)
            Scan.Reset(); // back in the menu: drop the last world's spheres

        if (!_inputHooked)
        {
            var input = Singleton<VRageCore>.Instance.Engine?.Get<InputEngineComponent>();
            if (input != null)
            {
                _inputHooked = true;
                input.DeviceManager.OnBeforeProcessInput += dm => Outlines.Run(() =>
                {
                    bool down = dm.Keyboard?.GetDigitalState(ModeKey) == true;
                    if (down && !_modeKeyWasDown)
                    {
                        AreaModel.Mode = AreaModel.NextMode(AreaModel.Mode);
                        Log.Write($"Outline mode: {AreaModel.Mode}");
                    }
                    _modeKeyWasDown = down;
                });
                Log.Write($"Mode key: {PluginKeys.Label("mode", "Keyboard::Numpad5")}");
            }
        }
    });

    // Server scene only (its own thread in single player); Scan throttles itself.
    private static void SceneTickPostfix(Scene __instance)
    {
        var server = Sessions.Server;
        if (server == null || !ReferenceEquals(__instance, server.Scene))
            return;
        ScanFeature.Run(() =>
        {
            Scan.ServerTick(server);
            if (!_firstScan && AreaModel.Placed.Length > 0)
            {
                _firstScan = true;
                Log.Write($"First scan: {AreaModel.Placed.Length} area sphere(s) " +
                          string.Join(", ", AreaModel.Placed.GroupBy(s => s.Kind).Select(g => $"{g.Key}={g.Count()}")));
            }
        });
    }

    private static void UpdateTransformPostfix(UI3DSessionComponent __instance)
    {
        Draw.Frame(__instance);
        if (!_firstDraw)
        {
            _firstDraw = true;
            Log.Write("UI3D draw hook fired.");
        }
    }

    private static void LoadBundlePostfix(BlockPlacerEntityComponent __instance)
    {
        Draw.CapturePlacer(__instance);
        var def = __instance.ActivePrefab?.Definition;
        Log.Write($"Block in hand: {def?.UIData?.Name} ({def?.Guid}) learned={(def != null && AreaModel.Learned.ContainsKey(def.Guid))}");
    }
}
