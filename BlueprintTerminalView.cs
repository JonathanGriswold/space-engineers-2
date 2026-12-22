using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace SE2BlueprintTerminal;

/// <summary>
/// The tab: blueprints on the left; on the right what the picked one needs against what storage
/// holds, and the button that queues the difference. Built in code, on plain data only.
/// </summary>
public sealed class BlueprintTerminalView : UserControl
{
    // Names wrap; the numbers keep their room (enough for hundreds of millions).
    private const double NameWidth = 420, NumberWidth = 115, RowPadding = 8;
    // The game draws a scroll bar on top of its content's right edge, so lists leave this much free.
    private const double ScrollGutter = 20;

    private readonly TerminalModel _model;
    private readonly Palette _colors = new();

    private readonly StackPanel _list = new() { Spacing = 2, Margin = new Thickness(0, 0, ScrollGutter, 0) };
    private readonly StackPanel _rows = new() { Margin = new Thickness(0, 0, ScrollGutter, 0) };
    private readonly TextBlock _listNote, _title, _subtitle, _copies, _summary, _raw, _network, _status;
    private readonly Control _table, _copiesBar;
    private readonly FlatButton _queue;
    private readonly Dictionary<string, FlatButton> _entries = new();

    private IReadOnlyList<BlueprintEntry>? _shownList;
    private List<PlanRow>? _shownRows;
    private bool _started, _refreshDue;

    public BlueprintTerminalView(TerminalModel model)
    {
        _model = model;
        _listNote = Text("", 14, _colors.Muted);
        _title = Text("", 24, _colors.Text);
        _subtitle = Text("", 14, _colors.Muted);
        _copies = Text("1", 18, _colors.Text);
        _summary = Text("", 16, _colors.Text);
        _raw = Text("", 14, _colors.Warning);
        _network = Text("", 14, _colors.Muted);
        _status = Text("", 14, _colors.Text);
        _queue = Button("Queue missing", () => _model.QueueMissing(), strong: true);
        _copiesBar = BuildCopies();
        _table = BuildTable();

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("340,24,*"), Margin = new Thickness(24) };
        root.Children.Add(BuildLeft());
        var right = BuildRight();
        Grid.SetColumn(right, 2);
        root.Children.Add(right);
        Content = root;

        _model.Changed += Render;
        Render();
    }

    /// <summary>UI thread, about once a second while the terminal is open.</summary>
    public void Poll()
    {
        bool visible = this.IsAttachedToVisualTree() && IsEffectivelyVisible;
        if (visible)
        {
            // Back from another tab, maybe the blueprint manager: something may have been renamed or
            // deleted. While an earlier listing is still running, try again next time.
            if (_refreshDue && _model.RefreshList(force: false))
                _refreshDue = false;
            _model.Poll();
        }
        else
        {
            _refreshDue = true;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_started)
            return;
        _started = true;
        _model.RefreshList(force: false);
        _model.Poll();
    }

    private Control BuildLeft()
    {
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 8) };
        header.Children.Add(Text("Your blueprints", 18, _colors.Text));
        var refresh = Button("Refresh", () => _model.RefreshList(force: true));
        Grid.SetColumn(refresh, 1);
        header.Children.Add(refresh);

        var manage = Button("Manage blueprints...", () => _model.OpenBlueprintManager());
        manage.Margin = new Thickness(0, 8, 0, 0);

        var panel = new DockPanel();
        Dock(panel, header, Avalonia.Controls.Dock.Top);
        Dock(panel, _listNote, Avalonia.Controls.Dock.Top);
        Dock(panel, manage, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(new ScrollViewer { Content = _list });
        return panel;
    }

    private Control BuildRight()
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
        var titles = new StackPanel { Spacing = 2 };
        titles.Children.Add(_title);
        titles.Children.Add(_subtitle);
        head.Children.Add(titles);
        Grid.SetColumn(_copiesBar, 1);
        head.Children.Add(_copiesBar);

        var foot = new StackPanel { Spacing = 6, Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(_summary);
        foot.Children.Add(_raw);
        foot.Children.Add(_network);
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,16,*") };
        actions.Children.Add(_queue);
        Grid.SetColumn(_status, 2);
        _status.VerticalAlignment = VerticalAlignment.Center;
        actions.Children.Add(_status);
        foot.Children.Add(actions);

        var panel = new DockPanel();
        Dock(panel, head, Avalonia.Controls.Dock.Top);
        Dock(panel, foot, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(_table);
        return panel;
    }

    private Control BuildCopies()
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var label = Text("Copies", 14, _colors.Muted);
        label.VerticalAlignment = VerticalAlignment.Center;
        _copies.VerticalAlignment = VerticalAlignment.Center;
        _copies.MinWidth = 44;
        _copies.TextAlignment = TextAlignment.Center;
        bar.Children.Add(label);
        bar.Children.Add(Button("-10", () => _model.AddCopies(-10)));
        bar.Children.Add(Button("-1", () => _model.AddCopies(-1)));
        bar.Children.Add(_copies);
        bar.Children.Add(Button("+1", () => _model.AddCopies(1)));
        bar.Children.Add(Button("+10", () => _model.AddCopies(10)));
        return bar;
    }

    private Control BuildTable()
    {
        var head = Row(_colors.Text, 15, "Component", "Required", "For parts", "In storage", "Queued", "Missing");
        var panel = new DockPanel();
        Dock(panel, new Border { Child = head, Padding = new Thickness(RowPadding, 0, RowPadding + ScrollGutter, 6) }, Avalonia.Controls.Dock.Top);
        // The line is an element of its own: the game's renderer paints a border with only some
        // sides over the whole area, which hid these headings.
        Dock(panel, new Border { Height = 1, Background = _colors.Muted }, Avalonia.Controls.Dock.Top);
        panel.Children.Add(new ScrollViewer { Content = _rows });
        // Only as wide as the columns need, so the numbers stay next to the names.
        double widest = NameWidth + 5 * NumberWidth + 2 * RowPadding + ScrollGutter;
        return new Grid { ColumnDefinitions = { new ColumnDefinition(1, GridUnitType.Star) { MaxWidth = widest } }, Children = { panel } };
    }

    private void Render()
    {
        RenderList();
        var needs = _model.Needs;
        var plan = _model.Plan;
        var picked = _model.Blueprints.FirstOrDefault(b => b.Key == _model.SelectedKey);

        _title.Text = picked?.Title ?? needs?.Title ?? "Pick a blueprint";   // the list knows about a rename first
        _subtitle.Text = needs != null ? $"{needs.Blocks:N0} blocks"
            : picked != null ? (_model.StatusIsProblem ? "" : "Loading...")
            : "See which components it needs, what your storage holds, and queue the rest.";
        _copies.Text = _model.Copies.ToString();
        _copiesBar.IsVisible = needs != null;
        _table.IsVisible = plan != null;
        _queue.IsVisible = plan != null;
        _queue.IsEnabled = _model.CanQueue;

        RenderRows(plan);
        RenderSummary(plan);

        _network.Text = _model.NetworkProblem != null ? $"Storage and production can't be read: {_model.NetworkProblem}"
            : _model.Network is { } net ? Describe(net) : "Reading storage...";
        _network.Foreground = _model.NetworkProblem != null ? _colors.Error : _colors.Muted;
        _status.Text = _model.Status;
        _status.Foreground = _model.StatusIsProblem ? _colors.Warning : _colors.Text;
    }

    private void RenderList()
    {
        if (!ReferenceEquals(_shownList, _model.Blueprints))
        {
            _shownList = _model.Blueprints;
            _list.Children.Clear();
            _entries.Clear();
            foreach (var entry in _shownList)
            {
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                var name = Text(entry.Title, 15, null);
                name.TextWrapping = TextWrapping.NoWrap;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                line.Children.Add(name);
                var blocks = Text(entry.Blocks > 0 ? $"{entry.Blocks:N0}" : "", 13, null);
                blocks.Margin = new Thickness(12, 0, 0, 0);
                blocks.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(blocks, 1);
                line.Children.Add(blocks);
                var button = new FlatButton(_colors, line, () => _model.Select(entry.Key)) { HorizontalContentAlignment = HorizontalAlignment.Stretch };
                _entries[entry.Key] = button;
                _list.Children.Add(button);
            }
        }
        foreach (var (key, button) in _entries)
            button.Selected = key == _model.SelectedKey;
        _listNote.Text = _model.LoadingList ? (_model.Blueprints.Count == 0 ? "Loading..." : "Loading Workshop blueprints...") : _model.Blueprints.Count == 0 ? "No saved blueprints yet." : "";
        _listNote.IsVisible = _listNote.Text.Length > 0;
    }

    private void RenderRows(Plan? plan)
    {
        // Storage is re-read every second; only touch the table when a number really changed.
        if (plan == null)
        {
            _shownRows = null;
            _rows.Children.Clear();
            return;
        }
        if (_shownRows != null && _shownRows.SequenceEqual(plan.Rows))
            return;
        _shownRows = plan.Rows;
        _rows.Children.Clear();
        for (int i = 0; i < plan.Rows.Count; i++)
        {
            var r = plan.Rows[i];
            string name = r.Missing > 0 && !r.CanProduce ? $"{r.Name} (nothing connected makes this)"
                : r.Required <= 0 ? $"{r.Name} (part of other components)" : r.Name;
            var line = Row(_colors.Text, 15, name, Number(r.Required), Number(r.ForParts), Number(r.Stock), Number(r.Queued),
                r.Missing > 0 ? Number(r.Missing) : "OK");
            var missing = (TextBlock)line.Children[^1];
            missing.Foreground = r.Missing <= 0 ? _colors.Success : r.CanProduce ? _colors.Warning : _colors.Error;
            _rows.Children.Add(new Border { Child = line, Padding = new Thickness(RowPadding, 5), Background = i % 2 == 0 ? _colors.Stripe : null });
        }
    }

    private void RenderSummary(Plan? plan)
    {
        _summary.IsVisible = plan != null;
        _raw.IsVisible = plan is { RawShortages.Count: > 0 };
        if (plan == null)
            return;
        int missing = plan.Rows.Count(r => r.Missing > 0);
        int stuck = plan.Rows.Count(r => r.Missing > 0 && !r.CanProduce);
        bool waiting = plan.Rows.Any(r => r.Stock < r.Required + r.ForParts);
        _summary.Text = plan.Complete
            ? (waiting ? "Everything missing is already queued." : "Everything it needs is in storage.")
            : $"{missing} kind{(missing == 1 ? "" : "s")} of component missing"
                + (stuck > 0 ? $", {stuck} of them can't be made by any connected station." : ".");
        _summary.Foreground = plan.Complete ? _colors.Success : _colors.Text;
        _raw.Text = "Not enough raw material: " + string.Join(", ",
            plan.RawShortages.Select(s => $"{s.Name} ({Number(s.Needed)} needed, {Number(s.Stock)} in storage)"));
    }

    private static string Describe(NetworkSnapshot net)
    {
        string stations = net.Stations == 0 ? "no production blocks"
            : $"{net.Stations} production block{(net.Stations == 1 ? "" : "s")}"
                + (net.IdleStations > 0 ? $" ({net.IdleStations} off or without power)" : "");
        string storage = $"{net.Inventories} inventor{(net.Inventories == 1 ? "y" : "ies")}";
        return net.ViaConveyors
            ? $"Connected by conveyor: {storage}, {stations}."
            : $"This terminal reaches no storage by conveyor, so the whole ship or station is counted: {storage}, {stations}.";
    }

    private static string Number(double value) =>
        value <= 0 ? "-" : value < 10 && value % 1 != 0 ? value.ToString("0.#") : value.ToString("N0");

    private static Grid Row(IBrush brush, double size, params string[] cells)
    {
        var grid = new Grid();
        for (int i = 0; i < cells.Length; i++)
        {
            grid.ColumnDefinitions.Add(i == 0 ? new ColumnDefinition(1, GridUnitType.Star) : new ColumnDefinition(NumberWidth, GridUnitType.Pixel));
            var cell = Text(cells[i], size, brush);
            cell.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
            Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private FlatButton Button(string text, Action click, bool strong = false) =>
        new(_colors, Text(text, 15, null), click) { Strong = strong, HorizontalAlignment = HorizontalAlignment.Left };

    private static TextBlock Text(string text, double size, IBrush? brush)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (brush != null)
            block.Foreground = brush;
        return block;
    }

    private static void Dock(DockPanel panel, Control child, Dock side)
    {
        DockPanel.SetDock(child, side);
        panel.Children.Add(child);
    }

    /// <summary>The game's own palette, with its current values as fallback. Create on the UI thread.</summary>
    private sealed class Palette
    {
        public IBrush Text { get; } = Find("HighContrast", 0xFFFFFFFF);
        public IBrush Muted { get; } = Find("Primary", 0xFF94AFB6);
        public IBrush Accent { get; } = Find("Highlight", 0xFFE08A0D);
        public IBrush OnAccent { get; } = Find("Black", 0xFF000000);
        public IBrush Button { get; } = Find("Passive", 0xFF003B47);
        public IBrush Hover { get; } = Find("Secondary", 0xFF627C82);
        public IBrush Off { get; } = Find("Disabled", 0xFF626262);
        public IBrush Success { get; } = Find("Success", 0xFF2EA25A);
        public IBrush Warning { get; } = Find("Warning", 0xFFFFDB1C);
        public IBrush Error { get; } = Find("Error", 0xFFD0222A);
        public IBrush Stripe { get; } = new SolidColorBrush(Color.FromUInt32(0x18FFFFFF));

        private static IBrush Find(string key, uint fallback)
        {
            if (Application.Current is { } app && app.TryGetResource(key, null, out var value))
            {
                if (value is Color color)
                    return new SolidColorBrush(color);
                if (value is ISolidColorBrush brush)
                    return new SolidColorBrush(brush.Color);
            }
            return new SolidColorBrush(Color.FromUInt32(fallback));
        }
    }

    /// <summary>
    /// A plain button with its own template: the game's button styles are made for its own layouts
    /// (fixed sizes, attached state), so nothing of theirs is used.
    /// </summary>
    private sealed class FlatButton : Button
    {
        private readonly Palette _colors;
        private bool _selected, _strong;

        public FlatButton(Palette colors, Control content, Action click)
        {
            _colors = colors;
            Template = new FuncControlTemplate<FlatButton>((b, _) => new Border
            {
                [!Border.BackgroundProperty] = b[!BackgroundProperty],
                [!Border.PaddingProperty] = b[!PaddingProperty],
                Child = new ContentPresenter
                {
                    Name = "PART_ContentPresenter",
                    [!ContentPresenter.ContentProperty] = b[!ContentProperty],
                    [!ContentPresenter.HorizontalContentAlignmentProperty] = b[!HorizontalContentAlignmentProperty],
                },
            });
            Content = content;
            Padding = new Thickness(12, 7);
            HorizontalAlignment = HorizontalAlignment.Stretch;
            Focusable = false;   // keep keys with the terminal screen (Esc, G)
            Click += (_, _) => click();
            Paint();
        }

        public bool Selected { get => _selected; set { if (_selected != value) { _selected = value; Paint(); } } }
        public bool Strong { get => _strong; set { _strong = value; Paint(); } }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsPointerOverProperty || change.Property == IsEffectivelyEnabledProperty)
                Paint();
        }

        private void Paint()
        {
            if (_colors == null)
                return;   // property changes raised by the base constructor
            bool lit = IsEffectivelyEnabled && (_selected || _strong);
            Background = !IsEffectivelyEnabled ? _colors.Button : lit ? _colors.Accent : IsPointerOver ? _colors.Hover : _colors.Button;
            Foreground = !IsEffectivelyEnabled ? _colors.Off : lit ? _colors.OnAccent : _colors.Text;
        }
    }
}
