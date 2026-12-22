using Avalonia.Threading;

namespace SE2BlueprintTerminal;

/// <summary>What the Game\ side offers the tab. Callbacks may come back on any thread.</summary>
public interface ITerminalBackend
{
    /// <summary>done may come twice: a first part of the list, then all of it (complete = true).</summary>
    void LoadBlueprints(bool forceRefresh, Action<IReadOnlyList<BlueprintEntry>, bool> done, Action<string> failed);
    void LoadNeeds(string blueprintKey, Action<BlueprintNeeds> done, Action<string> failed);
    void Scan(Action<NetworkSnapshot> done, Action<string> failed);
    void QueueMissing(IReadOnlyDictionary<Guid, double> required, Action<QueueResult> done, Action<string> failed);
    void OpenBlueprintManager();
}

/// <summary>What was queued, what didn't fit into the stations' queues, and the network afterwards.</summary>
public sealed record QueueResult(
    IReadOnlyList<(string Name, double Amount)> Queued,
    IReadOnlyList<(string Name, double Amount)> DidNotFit,
    NetworkSnapshot Network);

/// <summary>
/// State behind one opened Blueprint Terminal tab. Lives on the UI thread: backend callbacks are
/// marshalled here before they touch anything, and Changed always fires on the UI thread.
/// </summary>
public sealed class TerminalModel
{
    public const int MaxCopies = 999;

    private readonly ITerminalBackend _backend;
    private bool _scanPending;
    private DateTime _scanSince, _listSince;
    private int _listRun;

    public TerminalModel(ITerminalBackend backend) => _backend = backend;

    public event Action? Changed;

    public IReadOnlyList<BlueprintEntry> Blueprints { get; private set; } = Array.Empty<BlueprintEntry>();
    public bool LoadingList { get; private set; }
    public string? SelectedKey { get; private set; }
    public BlueprintNeeds? Needs { get; private set; }
    public int Copies { get; private set; } = 1;
    public NetworkSnapshot? Network { get; private set; }
    public string? NetworkProblem { get; private set; }
    public Plan? Plan { get; private set; }
    public bool Queueing { get; private set; }
    public string Status { get; private set; } = "";
    public bool StatusIsProblem { get; private set; }

    public bool CanQueue => !Queueing && Plan is { AnythingToQueue: true };

    /// <returns>False when an earlier listing is still running, so nothing was started.</returns>
    public bool RefreshList(bool force)
    {
        // The Workshop part can hang when Steam is unreachable; don't block Refresh forever.
        if (LoadingList && DateTime.UtcNow - _listSince < TimeSpan.FromSeconds(15))
            return false;
        LoadingList = true;
        _listSince = DateTime.UtcNow;
        int run = ++_listRun;
        Raise();
        _backend.LoadBlueprints(force,
            (list, complete) => Ui(() =>
            {
                if (run != _listRun)
                    return;   // a newer refresh took over
                LoadingList = !complete;
                Blueprints = list;
                if (complete && SelectedKey != null && list.All(b => b.Key != SelectedKey))
                {
                    SelectedKey = null;
                    Needs = null;
                }
                Recompute();
            }),
            error => Ui(() =>
            {
                if (run != _listRun)
                    return;
                LoadingList = false;
                Say($"Could not read your blueprints: {error}", problem: true);
            }));
        return true;
    }

    public void Select(string key)
    {
        if (key == SelectedKey && Needs != null)
            return;
        SelectedKey = key;
        Needs = null;
        Status = "";
        StatusIsProblem = false;
        Recompute();
        _backend.LoadNeeds(key,
            needs => Ui(() =>
            {
                if (SelectedKey != key)
                    return;   // another one was picked meanwhile
                Needs = needs;
                Recompute();
            }),
            error => Ui(() =>
            {
                if (SelectedKey == key)
                    Say($"Could not load this blueprint: {error}", problem: true);
            }));
        Poll();
    }

    public void AddCopies(int delta)
    {
        int copies = Math.Clamp(Copies + delta, 1, MaxCopies);
        if (copies == Copies)
            return;
        Copies = copies;
        Recompute();
    }

    /// <summary>Called every second while the tab is visible.</summary>
    public void Poll()
    {
        // A request can be lost when a world unloads; don't wait for it forever.
        if (_scanPending && DateTime.UtcNow - _scanSince < TimeSpan.FromSeconds(5))
            return;
        _scanPending = true;
        _scanSince = DateTime.UtcNow;
        _backend.Scan(
            net => Ui(() => { _scanPending = false; SetNetwork(net); }),
            error => Ui(() =>
            {
                _scanPending = false;
                Network = null;
                NetworkProblem = error;
                Recompute();
            }));
    }

    public void QueueMissing()
    {
        if (Needs == null || !CanQueue)
            return;
        Queueing = true;
        Say("Queueing...");
        _backend.QueueMissing(Planner.Scale(Needs.Items, Copies),
            result => Ui(() =>
            {
                Queueing = false;
                if (result.Queued.Count == 0 && result.DidNotFit.Count == 0)
                    Status = "Nothing to queue.";
                else
                    Status = (result.Queued.Count > 0 ? $"Queued {Join(result.Queued)}." : "Nothing was queued.")
                        + (result.DidNotFit.Count > 0 ? $" The stations' queues are full, still to do: {Join(result.DidNotFit)}." : "");
                StatusIsProblem = result.DidNotFit.Count > 0;
                SetNetwork(result.Network);
            }),
            error => Ui(() =>
            {
                Queueing = false;
                Say($"Could not queue: {error}", problem: true);
            }));
    }

    public void OpenBlueprintManager() => _backend.OpenBlueprintManager();

    private static string Join(IReadOnlyList<(string Name, double Amount)> items)
    {
        const int Shown = 6;
        var text = string.Join(", ", items.Take(Shown).Select(i => $"{i.Amount:N0} {i.Name}"));
        return items.Count > Shown ? $"{text} and {items.Count - Shown} more" : text;
    }

    private void SetNetwork(NetworkSnapshot net)
    {
        Network = net;
        NetworkProblem = null;
        Recompute();
    }

    private void Say(string text, bool problem = false)
    {
        Status = text;
        StatusIsProblem = problem;
        Raise();
    }

    private void Recompute()
    {
        Plan = Needs != null && Network != null
            ? Planner.Compute(Planner.Scale(Needs.Items, Copies), Network, Needs.Names)
            : null;
        Raise();
    }

    private void Raise() => Changed?.Invoke();

    private static void Ui(Action action) => Dispatcher.UIThread.Post(() =>
    {
        // Runs from the dispatcher, outside every hook guard: nothing may escape into the game.
        try { action(); }
        catch (Exception ex) { SE2Core.Log.Write($"Tab update failed: {ex}"); }
    });
}
