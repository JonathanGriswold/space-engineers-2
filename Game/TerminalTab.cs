using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Keen.Game2.Client.UI.TerminalScreen;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.VRage.DCS.Components;
using Keen.VRage.Library.Localization;
using SE2Core;

namespace SE2BlueprintTerminal.Game;

/// <summary>
/// Adds the "Blueprint Terminal" tab to the game's terminal screen when it was opened from our
/// block, and shows it first, unless the player asked for the inventory (F on the drawer).
/// It has two sub-tabs: Components (ours) and Blueprints (the game's own blueprint manager).
/// </summary>
internal static class TerminalTab
{
    private const string CategoryName = "BlueprintTerminal";
    private const string ScreenName = CategoryName + "/Main";
    private const string ManagerName = CategoryName + "/Blueprints";

    private static PropertyInfo? _categories, _subScreens;
    private static FieldInfo? _lifetime;
    private static volatile BlueprintTerminalView? _view;   // set and used on the UI thread; null while no tab is open
    private static bool _loggedUi;

    public static void Declare(Feature f)
    {
        f.Postfix(typeof(TerminalScreenViewModel), ".ctor", typeof(TerminalTab), nameof(CtorPostfix));
        _categories = f.NeedProperty(typeof(TerminalScreenViewModel), "Categories");
        _subScreens = f.NeedProperty(typeof(TerminalScreenViewModel), "SubScreens");
        _lifetime = f.NeedField(typeof(TerminalScreenViewModel), "_lifetime");
    }

    private static void CtorPostfix(TerminalScreenViewModel __instance, TerminalScreenId? initialScreen)
    {
        var vm = __instance;
        var block = vm.Interacted;
        if (block == null || !BelongsOn(block))
            return;

        var category = new TerminalCategoryTab(new TerminalCategoryId(CategoryName), LocKey.FromString(NewBlock.DisplayName), true);
        var screen = new TerminalSubScreen(category, new TerminalScreenId(ScreenName), LocKey.FromString("Components"), true,
            typeof(TabContent), _ => new TabContent(vm, block));
        var screens = vm.SubScreens.Append(screen);
        // The game's blueprint manager, shown a second time under our tab. It has to be the very same
        // view model as in the G menu: each one switches the blueprint messages to another style and
        // puts back what it found when it goes away, so with two of them the switch would stay on.
        var stock = StockManager(vm);
        if (stock != null)
            screens = screens.Append(new TerminalSubScreen(category, new TerminalScreenId(ManagerName),
                LocKey.FromString(stock.LocalizedHeader), true, null, _ => stock.Content));
        else
            Log.Write("The game's blueprint manager was not found, so there is no Blueprints sub-tab.");
        _categories!.SetValue(vm, vm.Categories.Append(category).ToArray());
        _subScreens!.SetValue(vm, screens.ToArray());
        if (initialScreen == TerminalScreenId.From(GridScreenMode.Inventory))
        {
            Log.Write("Tab added, inventory opened.");
            return;
        }
        bool selected = vm.TrySelect(new TerminalScreenId(ScreenName));
        Log.Write($"Tab added{(selected ? " and opened" : ", but it could not be selected")}.");
    }

    private static TerminalSubScreen? StockManager(TerminalScreenViewModel vm) =>
        vm.SubScreens.FirstOrDefault(s => s.Id == TerminalScreenId.From(BuildScreenMode.Blueprints) && s.IsVisible);

    private static bool BelongsOn(Entity block)
    {
        var definition = block.TryGet<CubeBlockComponent>()?.Definition;
        if (definition == null)
            return false;
        // If the block could not be added to the game, offer the tab on every block's terminal
        // instead, so the feature is still usable.
        return NewBlock.IsOurs(definition.Guid) || !NewBlock.Injected;
    }

    /// <summary>
    /// Engine thread, 1 Hz: keeps an open tab up to date.
    /// Never touch Dispatcher.UIThread unless a tab is open. This runs from before the game sets up
    /// its UI, and the first use of Dispatcher.UIThread creates it for good: too early, it becomes a
    /// dummy that runs nothing, and the whole game stays a black screen.
    /// </summary>
    public static void Tick()
    {
        if (!_loggedUi)
        {
            _loggedUi = true;
            Log.Write($"First tick, game UI is {(Application.Current == null ? "not set up yet" : "already up")}.");
        }
        if (_view == null)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            try { _view?.Poll(); }
            catch (Exception ex) { Log.Write($"Tab refresh failed: {ex}"); }
        });
    }

    /// <summary>What the terminal screen holds: our view, plus the game's "terminal is closing" call.</summary>
    private sealed class TabContent : Decorator, ITerminalScreenClose
    {
        private readonly BlueprintTerminalView _own;

        public TabContent(TerminalScreenViewModel vm, Entity block)
        {
            _own = new BlueprintTerminalView(new TerminalModel(new Backend(vm, block)));
            Child = _own;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            _view = _own;
        }

        public void OnClose()
        {
            if (ReferenceEquals(_view, _own))
                _view = null;
            // The game reuses its terminal screen and leaves controls it didn't make in there for
            // good, so take ourselves out once it is done closing.
            Dispatcher.UIThread.Post(() => (Parent as Panel)?.Children.Remove(this));
        }
    }

    private sealed class Backend : ITerminalBackend
    {
        private readonly TerminalScreenViewModel _vm;
        private readonly Entity _block;
        private readonly SavedBlueprints _blueprints;

        public Backend(TerminalScreenViewModel vm, Entity block)
        {
            _vm = vm;
            _block = block;
            _blueprints = new SavedBlueprints(_lifetime!.GetValue(vm)!);
        }

        public void LoadBlueprints(bool forceRefresh, Action<IReadOnlyList<BlueprintEntry>, bool> done, Action<string> failed) =>
            _blueprints.List(forceRefresh, done, failed);

        public void LoadNeeds(string blueprintKey, Action<BlueprintNeeds> done, Action<string> failed) =>
            _blueprints.Needs(blueprintKey, done, failed);

        public void Scan(Action<NetworkSnapshot> done, Action<string> failed) =>
            Production.Scan(_block, done, failed);

        public void QueueMissing(IReadOnlyDictionary<Guid, double> required, Action<QueueResult> done, Action<string> failed) =>
            Production.QueueMissing(_block, required, done, failed);

        public void OpenBlueprintManager() =>
            _vm.TrySelect(new TerminalScreenId(ManagerName));
    }
}
