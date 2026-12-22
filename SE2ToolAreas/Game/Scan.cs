// SERVER side: finds every drill / grinder / welder block and publishes its working-area spheres
// in world space (AreaModel.Placed). Runs from the server Scene.Tick postfix (the server's own
// thread in single player), so it may read [ServerOnly] components.
using System.Diagnostics;
using System.Reflection;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids;
using Keen.Game2.Simulation.WorldObjects.Tools;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels;
using Keen.Game2.Simulation.WorldObjects.Tools.Voxels.TerrainBrushes;
using Keen.VRage.Core;
using Keen.VRage.Core.Game.Data;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2ToolAreas.Game;

internal static class Scan
{
    // Private game members, resolved (and checked) by the feature declaration in Hooks.
    public static FieldInfo? DrillPrimary, DrillSecondary, DrillDefinitionField;
    public static MethodBase? DrillWorldTransform, AreaQuerySphere;

    private sealed record ToolRef(Entity Block, Guid Type, ToolKind Kind, object Comp, bool IsDrill);

    private static List<ToolRef> _tools = new();
    private static readonly Stopwatch ListTimer = new(), SphereTimer = new();
    private static readonly HashSet<Guid> Reported = new();

    // Stock block types (content GUIDs, 4.1). Name matching covers variants not listed here.
    private static readonly Dictionary<Guid, ToolKind> KnownTypes = new()
    {
        [Guid.Parse("d6c5a8c6-605a-4bfa-9c20-fb8af4710e5c")] = ToolKind.Drill,   // Drill 350
        [Guid.Parse("51399829-d2a9-4598-b94a-284700e18bfe")] = ToolKind.Drill,   // Drill 500
        [Guid.Parse("4ec7f2c8-3298-4442-98ce-9bf43221d99b")] = ToolKind.Grinder, // Grinder 350
        [Guid.Parse("52c17136-7f54-4ce4-a936-6ca83b4574f2")] = ToolKind.Grinder, // Grinder 400
        [Guid.Parse("b6d8f9df-d9a7-4421-b419-59c5633178bd")] = ToolKind.Welder,  // Welder 350
        [Guid.Parse("5fbf0d9b-c139-4be1-8acf-1a5f93bd9b67")] = ToolKind.Welder,  // Welder 400
    };

    /// <summary>Server thread. Lists tool blocks once a second, recomputes spheres ~10 times a second.</summary>
    private static Session? _session;

    /// <summary>Forget the last world (unload / reload). Any thread; the arrays are swapped atomically.</summary>
    public static void Reset()
    {
        _tools = new();
        AreaModel.Placed = Array.Empty<AreaSphere>();
        ListTimer.Reset();
        SphereTimer.Reset();
    }

    public static void ServerTick(Session server)
    {
        if (!ReferenceEquals(server, _session))
        {
            Reset();
            _session = server;
        }
        if (AreaModel.Mode == ShowMode.Off)
        {
            // Nothing is drawn: skip the scan. Clearing the timers makes the next tick after
            // switching back on list and compute at once instead of waiting up to a second.
            ListTimer.Reset();
            SphereTimer.Reset();
            return;
        }
        if (!ListTimer.IsRunning || ListTimer.ElapsedMilliseconds > 1000)
        {
            ListTimer.Restart();
            _tools = ListTools(server);
        }
        if (SphereTimer.IsRunning && SphereTimer.ElapsedMilliseconds < 100)
            return;
        SphereTimer.Restart();

        var spheres = new List<AreaSphere>(_tools.Count * 2);
        foreach (var t in _tools)
        {
            try
            {
                WorldTransform block = t.Block.Data.GetWorldTransform();
                int start = spheres.Count;
                if (t.IsDrill)
                    AddDrill(t, spheres);
                else
                    AddArea(t, block, spheres);

                if (spheres.Count > start)
                {
                    var learned = new LearnedSphere[spheres.Count - start];
                    for (int i = start; i < spheres.Count; i++)
                        learned[i - start] = new LearnedSphere(spheres[i].Kind, WorldTransform.TransformInv(spheres[i].Center, block), spheres[i].Radius, spheres[i].Secondary);
                    AreaModel.Learn(t.Type, learned);
                }
            }
            catch (Exception ex) { ReportOnce(t.Type, $"sphere read failed for {t.Kind} {t.Type}: {ex.GetType().Name}: {ex.Message}"); }
        }
        AreaModel.Placed = spheres.ToArray();
    }

    private static void AddDrill(ToolRef t, List<AreaSphere> into)
    {
        var world = (WorldTransform)DrillWorldTransform!.Invoke(t.Comp, null)!;
        var def = DrillDefinitionField!.GetValue(t.Comp) as DrillDefinition;
        if (def == null)
            return;
        AddBrush(t, into, DrillPrimary!.GetValue(t.Comp), def.PrimaryBrushShape, world, secondary: false);
        AddBrush(t, into, DrillSecondary!.GetValue(t.Comp), def.SecondaryBrushShape, world, secondary: true);
    }

    private static void AddBrush(ToolRef t, List<AreaSphere> into, object? rel, object? shape, WorldTransform world, bool secondary)
    {
        if (rel is not RelativeTransform r || shape is not SphereShapeDefinition sphere)
        {
            if (shape != null && shape is not SphereShapeDefinition)
                ReportOnce(t.Type, $"drill brush is a {shape.GetType().Name}, not a sphere - skipped");
            return;
        }
        WorldTransform brush = r * world;
        into.Add(new AreaSphere(ToolKind.Drill, brush.Position, sphere.Radius, secondary, world.Orientation));
    }

    private static void AddArea(ToolRef t, WorldTransform block, List<AreaSphere> into)
    {
        var s = (BoundingSphereD)AreaQuerySphere!.Invoke(t.Comp, null)!;
        if (s.Radius <= 0)
            return;
        into.Add(new AreaSphere(t.Kind, s.Center, (float)s.Radius, false, block.Orientation));
    }

    private static List<ToolRef> ListTools(Session server)
    {
        var list = new List<ToolRef>();
        foreach (var gridEntity in server.GetEntitiesOfType<CubeGridComponent>())
        {
            var grid = gridEntity.TryGet<CubeGridComponent>();
            if (grid == null)
                continue;
            grid.VisitAllBlocksWithComponent<CubeBlockComponent>(b =>
            {
                var def = b.Definition;
                Guid type = def?.Guid ?? Guid.Empty;
                ToolKind? byName = Classify(type, def?.UIData?.Name.ToString());
                if (byName == null)
                    return; // not a tool: don't touch its components

                bool found = false;
                foreach (var c in b.Entity.Components)
                {
                    if (c is DrillComponent)
                    {
                        list.Add(new ToolRef(b.Entity, type, ToolKind.Drill, c, true));
                        found = true;
                    }
                    else if (c is AreaIntegrityToolEntityDetectorComponent)
                    {
                        if (byName is ToolKind k && k != ToolKind.Drill)
                            list.Add(new ToolRef(b.Entity, type, k, c, false));
                        else
                            ReportOnce(type, $"area tool block {type} ({def?.UIData?.Name}) is neither grinder nor welder by name - skipped");
                        found = true;
                    }
                }
                if (!found && byName != null)
                    ReportOnce(type, $"{byName} block {type} ({def?.UIData?.Name}) has no tool component on its entity. Components: " +
                                     string.Join(", ", b.Entity.Components.Select(c => c.GetType().Name)));
            }, includeSubgrids: false);
        }
        return list;
    }

    private static ToolKind? Classify(Guid type, string? name)
    {
        if (KnownTypes.TryGetValue(type, out var k))
            return k;
        name = name?.ToLowerInvariant() ?? "";
        if (name.Contains("grind")) return ToolKind.Grinder;
        if (name.Contains("weld")) return ToolKind.Welder;
        if (name.Contains("drill")) return ToolKind.Drill;
        return null;
    }

    private static void ReportOnce(Guid type, string message)
    {
        lock (Reported)
            if (!Reported.Add(type))
                return;
        Log.Write(message);
    }
}
