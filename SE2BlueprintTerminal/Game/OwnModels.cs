using Keen.VRage.Library.Filesystem;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// Makes the terminal models and icons in the Content folder next to the plugin known to the game, by
/// mounting that folder into the game's (read-only) content like a mod's. No game file is touched.
/// The files come from Art\build.ps1, which also fixes their ids.
/// </summary>
internal static class OwnModels
{
    private const string Project = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1000";
    public const string Full = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1210";
    public const string FullFractured = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1211";
    public const string FullDeformed = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1212";
    public const string FullIcon = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1220";
    public const string Insert = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1310";
    public const string InsertIcon = "b1e9a001-5e2b-4c70-9d1a-3f7c2a6d1320";

    private static readonly (string Id, string File)[] Files =
    {
        (Full, "Full.vrm"), (FullFractured, "FullFractured.vrm"), (FullDeformed, "FullDeformed.vrm"), (FullIcon, "FullIcon.png"),
        (Insert, "Insert.vrm"), (InsertIcon, "InsertIcon.png"),
    };

    private static readonly object Gate = new();
    private static bool? _ready;

    /// <summary>
    /// Mounts the folder, once; later calls repeat the first answer. False = the models can't be used (reason in the
    /// log), and the blocks must do with stock ones. Any thread: the game locks its content tables.
    /// </summary>
    public static bool Ready()
    {
        lock (Gate)
            return _ready ??= Mount();
    }

    private static bool Mount()
    {
        try
        {
            var folder = Path.Combine(Path.GetDirectoryName(typeof(OwnModels).Assembly.Location) ?? AppContext.BaseDirectory, "Content");
            var missing = Files.Select(f => Path.Combine("BlueprintTerminal", f.File)).Prepend("contentcache.vrb")
                .Where(f => !File.Exists(Path.Combine(folder, f))).ToList();
            if (missing.Count > 0)
                return No($"{string.Join(", ", missing)} not found in {folder}");
            // The game's class for a folder on disk is internal; this public one makes it for us.
            if (Bind.Field(typeof(RootPathSetup), "FileSystem", out var why)?.GetValue(new RootPathSetup(folder)) is not IFileReader files)
                return No($"the game can't open the folder ({why ?? "no file system"})");
            FileSystem.Content.MountPath(Project, files);
            if (!Known())
                return No("the game doesn't recognise the files");
            Log.Write($"Terminal models mounted from {folder}.");
            return true;
        }
        catch (Exception ex)
        {
            return No(ex.ToString());
        }
    }

    private static bool Known() =>
        Files.All(f => Singleton<FileSystem>.Instance.ContentCache.TryTranslateResourceHandle(new ResourceHandle(new Guid(f.Id)), out _));

    private static bool No(string why)
    {
        Log.Write($"The terminals get a stock look instead of their own models: {why}");
        return false;
    }
}
