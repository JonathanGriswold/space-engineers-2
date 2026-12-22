using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2BlueprintTerminal;

/// <summary>
/// SE2 prototype: Blueprint Terminal.
///
/// Adds a new block, styled after the Contract Terminal. Its terminal has a tab where the player picks
/// a saved blueprint, sees which components it needs against what connected storage holds, and
/// queues the missing ones on connected production blocks.
///
/// Layout (keeps game updates cheap - see the skill's "Surviving game updates"):
///   Game\      the ONLY code that touches the game: feature declarations + hooks (Game\Hooks.cs)
///              and reads/writes of game state. A game update means fixing this folder.
///   *.cs       the prototype's own logic, on plain data. No Keen.* namespaces except math.
///   SE2Core\   shared core, vendored from the skill (log, sessions, features, compat). Don't edit.
///
/// Load: SpaceEngineers2.exe "-plugins:C:\path\to\SE2BlueprintTerminal.dll"
/// Log:  %APPDATA%\SpaceEngineers2\BlueprintTerminal\BlueprintTerminal*.log
/// </summary>
public class BlueprintTerminalPlugin : IPlugin, IDisposable
{
    // The new block has to be in place before the game loads its world definitions during startup,
    // so look for the engine often until the hooks are in, then drop to the normal once a second.
    private static readonly TimeSpan WaitingForEngine = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Running = TimeSpan.FromSeconds(1);

    private readonly Timer _timer;
    private int _installed;
    private int _tickQueued;
    private volatile bool _ready, _disposed;

    public BlueprintTerminalPlugin(PluginHost host)
    {
        // Keep the constructor tiny. The game relaunches itself once at startup, so this runs in
        // a bootstrapper process too, long before the engine or Avalonia exist. Never patch,
        // bind ports or touch game/Avalonia types here.
        Log.Init("BlueprintTerminal");
        Log.Write("Plugin loaded.");
        _timer = new Timer(_ => Pump(), null, WaitingForEngine, WaitingForEngine);
    }

    private void Pump()
    {
        try
        {
            // Only the process that brings up the engine gets past this check.
            if (!_disposed && VRageCore.HasValue)
            {
                if (Interlocked.Exchange(ref _installed, 1) == 0)
                {
                    // Declares every feature, checks all its game hooks/members exist, then patches
                    // only the features that are complete. Logs one ON/OFF line per feature.
                    try { Feature.InstallAll(new HarmonyLib.Harmony("se2.blueprintterminal")); }
                    catch (Exception ex) { Log.Write($"Install failed: {ex}"); }
                    _timer.Change(Running, Running);
                    _ready = true;
                }

                // Game state is only safe to touch on the engine thread: queue a 1 Hz tick there.
                if (_ready && Interlocked.CompareExchange(ref _tickQueued, 1, 0) == 0)
                {
                    Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
                    {
                        Interlocked.Exchange(ref _tickQueued, 0);
                        if (_disposed)
                            return;
                        try { Sessions.Refresh(); }
                        catch (Exception ex) { Log.Write($"Session refresh failed: {ex.Message}"); }
                        global::SE2BlueprintTerminal.Game.Hooks.Tick();
                    });
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"Pump error: {ex.Message}");
        }
        Log.Flush();
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Dispose();
        Log.Close();
    }
}
