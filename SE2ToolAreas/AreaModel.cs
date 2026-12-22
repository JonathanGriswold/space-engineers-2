// The prototype's own logic on plain data: what to draw, in which colour, and the learned
// per-block-type sphere offsets used for the ghost block. No game types except math.
using System.Collections.Concurrent;
using System.Text.Json;
using Keen.VRage.Library.Mathematics;
using SE2Core;

namespace SE2ToolAreas;

internal enum ToolKind { Drill, Grinder, Welder }

internal enum ShowMode { Auto, Always, Off }

/// <summary>One working-area sphere in world space. Secondary = the drill's wider second brush.</summary>
internal readonly record struct AreaSphere(ToolKind Kind, Vector3D Center, float Radius, bool Secondary, Quaternion Orientation);

/// <summary>A sphere relative to its block's world transform, learned from a placed block.</summary>
internal readonly record struct LearnedSphere(ToolKind Kind, Vector3D Offset, float Radius, bool Secondary);

internal static class AreaModel
{
    /// <summary>Spheres of every placed tool block, republished by the server scan (~10 Hz).</summary>
    public static volatile AreaSphere[] Placed = Array.Empty<AreaSphere>();

    public static volatile ShowMode Mode = ShowMode.Auto;

    /// <summary>Block definition GUID -> its spheres in block space. Filled from placed blocks,
    /// saved next to the DLL so the ghost knows a tool type from the first placement on.</summary>
    public static readonly ConcurrentDictionary<Guid, LearnedSphere[]> Learned = new();

    private static volatile bool _dirty;
    private static DateTime _lastSave = DateTime.MinValue;

    public static ShowMode NextMode(ShowMode m) => m switch
    {
        ShowMode.Auto => ShowMode.Always,
        ShowMode.Always => ShowMode.Off,
        _ => ShowMode.Auto,
    };

    public static (float R, float G, float B) Color(ToolKind k) => k switch
    {
        ToolKind.Drill => (1.00f, 0.55f, 0.10f),   // orange
        ToolKind.Grinder => (1.00f, 0.20f, 0.20f), // red
        _ => (0.20f, 0.85f, 1.00f),                // cyan (welder)
    };

    public static void Learn(Guid blockType, LearnedSphere[] spheres)
    {
        if (blockType == Guid.Empty || spheres.Length == 0)
            return;
        if (Learned.TryGetValue(blockType, out var old) && Same(old, spheres))
            return;
        bool first = !Learned.ContainsKey(blockType);
        Learned[blockType] = spheres;
        _dirty = true;
        if (first)
            Log.Write($"Learned {spheres.Length} area sphere(s) for block type {blockType}: " +
                      string.Join(", ", spheres.Select(s => $"{s.Kind}{(s.Secondary ? "/2" : "")} r={s.Radius:0.##} off=({s.Offset.X:0.##},{s.Offset.Y:0.##},{s.Offset.Z:0.##})")));
    }

    private static bool Same(LearnedSphere[] a, LearnedSphere[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].Kind != b[i].Kind || a[i].Secondary != b[i].Secondary ||
                Math.Abs(a[i].Radius - b[i].Radius) > 1e-3 || (a[i].Offset - b[i].Offset).LengthSquared() > 1e-4)
                return false;
        return true;
    }

    // ---- persistence (learned-areas.json next to the plugin DLL) ----

    private sealed record Row(string Type, string Kind, double X, double Y, double Z, float Radius, bool Secondary);

    private static string FilePath =>
        Path.Combine(Path.GetDirectoryName(typeof(AreaModel).Assembly.Location) ?? ".", "learned-areas.json");

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return;
            var rows = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(FilePath)) ?? new();
            foreach (var g in rows.GroupBy(r => r.Type))
                if (Guid.TryParse(g.Key, out var id))
                    Learned[id] = g.Select(r => new LearnedSphere(Enum.Parse<ToolKind>(r.Kind), new Vector3D(r.X, r.Y, r.Z), r.Radius, r.Secondary)).ToArray();
            Log.Write($"Loaded learned areas for {Learned.Count} block type(s) from {FilePath}");
        }
        catch (Exception ex) { Log.Write($"Could not read learned areas: {ex.Message}"); }
    }

    /// <summary>Saves at most every 5 s, only when something changed. Any thread.</summary>
    public static void SaveIfDirty()
    {
        if (!_dirty || DateTime.UtcNow - _lastSave < TimeSpan.FromSeconds(5))
            return;
        _dirty = false;
        _lastSave = DateTime.UtcNow;
        try
        {
            var rows = Learned.SelectMany(kv => kv.Value.Select(s =>
                new Row(kv.Key.ToString(), s.Kind.ToString(), s.Offset.X, s.Offset.Y, s.Offset.Z, s.Radius, s.Secondary))).ToList();
            File.WriteAllText(FilePath, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Write($"Could not save learned areas: {ex.Message}"); }
    }

    // ---- geometry ----

    public const int RingSegments = 40;

    /// <summary>Appends the line segments of a ring (centre, radius, two perpendicular unit axes).</summary>
    public static void Ring(List<(Vector3D A, Vector3D B)> into, Vector3D c, double r, Vector3D u, Vector3D v, int segments = RingSegments)
    {
        Vector3D prev = c + u * r;
        for (int i = 1; i <= segments; i++)
        {
            double a = i * (2 * Math.PI / segments);
            Vector3D p = c + (u * Math.Cos(a) + v * Math.Sin(a)) * r;
            into.Add((prev, p));
            prev = p;
        }
    }

    /// <summary>Any unit vector perpendicular to n.</summary>
    public static Vector3D Perpendicular(Vector3D n)
    {
        Vector3D t = Math.Abs(n.X) < 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
        Vector3D p = Vector3D.Cross(n, t);
        return p / p.Length();
    }
}
