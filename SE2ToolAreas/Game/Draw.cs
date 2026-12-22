// CLIENT side: draws the outlines from a postfix on UI3DSessionComponent.UpdateTransform (the only
// place UI3D accepts draws). Reads the server's published spheres and the local block placer.
using Keen.Game2.Client.GameSystems.BlockPlacement.BlockPlacer;
using Keen.Game2.Client.GameSystems.UI3D;
using Keen.VRage.Core;
using Keen.VRage.Library.Mathematics;
using DepthBehavior = Keen.Game2.Client.GameSystems.UI3D.UI3DSessionComponent.DepthBehavior;

namespace SE2ToolAreas.Game;

internal static class Draw
{
    private const double MaxDistance = 250;   // metres from the camera
    private const int MaxSpheres = 16;        // nearest N placed spheres
    private const double RingsWithin = 40;    // block-aligned rings only this close (m)
    private const int Segments = 32;
    private const double GapProbe = 6;        // ghost: show gap/overlap to neighbours within this (m)

    private static WeakReference<BlockPlacerEntityComponent>? _placer;
    private static readonly List<(Vector3D A, Vector3D B)> Lines = new(4096);

    public static void CapturePlacer(BlockPlacerEntityComponent placer) => _placer = new(placer);

    /// <summary>The active block placer, or null when no block is in hand.</summary>
    private static BlockPlacerEntityComponent? ActivePlacer()
    {
        if (_placer == null || !_placer.TryGetTarget(out var p))
            return null;
        try
        {
            return p.IsActive() ? p : null;
        }
        catch (NullReferenceException)
        {
            // The game replaced the placer (seat, respawn, reload): its entity data is gone and
            // IsActive() throws inside the DCS lookup. Forget it; the next block pick captures the new one.
            _placer = null;
            return null;
        }
    }

    private static AreaSphere[] _near = new AreaSphere[64];
    private static double[] _nearKey = new double[64];

    public static void Frame(UI3DSessionComponent ui)
    {
        if (AreaModel.Mode == ShowMode.Off)
            return; // before the placer check: Off costs nothing per frame

        // Without the Ghost feature the placer is unknown: Auto then behaves like Always.
        var placer = Hooks.Ghost.On ? Hooks.Ghost.Run<BlockPlacerEntityComponent?>(ActivePlacer, null) : null;
        bool inHand = placer != null || !Hooks.Ghost.On;
        bool show = AreaModel.Mode == ShowMode.Always || (AreaModel.Mode == ShowMode.Auto && inHand);
        if (!show)
            return;

        Vector3D cam = ui.CameraTransform;

        // Placed tools: nearest first, capped (no per-frame LINQ).
        var all = AreaModel.Placed;
        if (_near.Length < all.Length) { _near = new AreaSphere[all.Length]; _nearKey = new double[all.Length]; }
        int n = 0;
        foreach (var s in all)
        {
            double d2 = (s.Center - cam).LengthSquared();
            if (d2 < MaxDistance * MaxDistance) { _near[n] = s; _nearKey[n] = d2; n++; }
        }
        Array.Sort(_nearKey, _near, 0, n);
        n = Math.Min(n, MaxSpheres);
        for (int i = 0; i < n; i++)
            DrawSphere(ui, _near[i], cam, ghost: false);

        // Ghost block in hand: its spheres from the learned offsets of that block type.
        if (placer != null)
            Hooks.Ghost.Run(() => DrawGhost(ui, placer, cam, n));
    }

    private static void DrawGhost(UI3DSessionComponent ui, BlockPlacerEntityComponent placer, Vector3D cam, int nearCount)
    {
        var def = placer.ActivePrefab?.Definition;
        if (def == null || !AreaModel.Learned.TryGetValue(def.Guid, out var learned))
            return;
        WorldTransform snapped = placer.Transforms.SnappedTransform;
        foreach (var l in learned)
        {
            var g = new AreaSphere(l.Kind, WorldTransform.Transform(l.Offset, in snapped), l.Radius, l.Secondary, snapped.Orientation);
            DrawSphere(ui, g, cam, ghost: true);
            if (!g.Secondary)
                DrawGap(ui, g, _near, nearCount);
        }
    }

    private static void DrawSphere(UI3DSessionComponent ui, AreaSphere s, Vector3D cam, bool ghost)
    {
        var (r, gr, b) = AreaModel.Color(s.Kind);
        if (ghost) { r = Lerp(r, 1, 0.4f); gr = Lerp(gr, 1, 0.4f); b = Lerp(b, 1, 0.4f); }
        float alpha = s.Secondary ? 0.45f : 1f;
        float thick = ghost ? 5f : s.Secondary ? 1.5f : 3f;

        Lines.Clear();
        // Silhouette: the true outline of the sphere as seen from the camera.
        Vector3D toCam = cam - s.Center;
        double d = toCam.Length();
        if (d > s.Radius * 1.01)
        {
            Vector3D n = toCam / d;
            double rr = s.Radius * s.Radius;
            Vector3D c = s.Center + n * (rr / d);
            double sr = Math.Sqrt(Math.Max(0, rr - rr * rr / (d * d)));
            Vector3D u = AreaModel.Perpendicular(n);
            AreaModel.Ring(Lines, c, sr, u, Vector3D.Cross(n, u), Segments + 8);
        }
        // Block-aligned great circles give it volume: close-by primaries, the ghost, and any
        // sphere the camera is inside (it has no silhouette then).
        bool inside = d <= s.Radius * 1.01;
        if (inside || ghost || (!s.Secondary && d < RingsWithin))
        {
            Vector3D x = Vector3D.Transform(new Vector3D(1, 0, 0), s.Orientation);
            Vector3D y = Vector3D.Transform(new Vector3D(0, 1, 0), s.Orientation);
            Vector3D z = Vector3D.Transform(new Vector3D(0, 0, 1), s.Orientation);
            AreaModel.Ring(Lines, s.Center, s.Radius, x, y, Segments);
            AreaModel.Ring(Lines, s.Center, s.Radius, y, z, Segments);
            AreaModel.Ring(Lines, s.Center, s.Radius, z, x, Segments);
        }

        var front = new ColorSRGB(r, gr, b, alpha);
        var behind = new ColorSRGB(r, gr, b, alpha * 0.35f);
        bool xray = !s.Secondary; // faint see-through copy for primary spheres only
        foreach (var (a, e) in Lines)
        {
            UI3DDefaultRendering.DrawLine(ui, a, front, e, front, thick, DepthBehavior.InFront);
            if (xray)
                UI3DDefaultRendering.DrawLine(ui, a, behind, e, behind, thick * 0.5f, DepthBehavior.Behind);
        }
    }

    /// <summary>Ghost vs. the nearest placed sphere of the same kind: a green bar across the
    /// overlap, or a yellow bar across the uncovered gap between them.</summary>
    private static void DrawGap(UI3DSessionComponent ui, AreaSphere ghost, AreaSphere[] placed, int count)
    {
        AreaSphere? best = null;
        double bestGap = double.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var p = placed[i];
            if (p.Kind != ghost.Kind || p.Secondary)
                continue;
            double dist = (p.Center - ghost.Center).Length();
            if (dist < 0.05)
                continue; // the ghost sitting on a placed block of its own
            double gap = dist - p.Radius - ghost.Radius;
            if (gap < bestGap) { bestGap = gap; best = p; }
        }
        if (best is not AreaSphere o || bestGap > GapProbe)
            return;

        Vector3D dir = o.Center - ghost.Center;
        dir /= dir.Length();
        Vector3D a = ghost.Center + dir * ghost.Radius;    // ghost surface toward neighbour
        Vector3D b = o.Center - dir * o.Radius;            // neighbour surface toward ghost
        var col = bestGap > 0 ? new ColorSRGB(1f, 0.9f, 0.1f, 1f) : new ColorSRGB(0.2f, 1f, 0.3f, 1f);
        UI3DDefaultRendering.DrawLine(ui, a, col, b, col, 7f, DepthBehavior.Behind);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
