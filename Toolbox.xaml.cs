using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using System.Windows.Threading;

namespace FigureTools;

public partial class Toolbox : Window
{
    readonly Catalog catalog;
    readonly string versionText;
    readonly DispatcherTimer memoryTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    MemoryMonitorWindow? monitor;
    Layout State => catalog.State;
    const int SizePerPage = 8;
    int cursor;
    bool keyboardActive;
    long lastWheel;
    bool refreshing;
    bool Filtering => !string.IsNullOrWhiteSpace(Search.Text);
    List<string> matches = new();

    public Toolbox() : this(new Catalog()) { }
    internal Toolbox(Catalog source)
    {
        catalog = source;
        catalog.RemovingTool += ReleaseWindow;
        InitializeComponent();
        versionText = "v" + typeof(Toolbox).Assembly.GetName().Version!.ToString(3);
        BuildLabel.Text = versionText;
        BuildLabel.PreviewMouseLeftButtonDown += (_, e) => { if (State.DeveloperMode) { e.Handled = true; ShowMemoryMonitor(); } };
        memoryTimer.Tick += (_, _) => UpdateDeveloperLabel();
        SelectionBadge.Click += (_, _) => { SetSelection(null); Search.Focus(); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) SetSelection(null);
            SyncDeveloperTimer();
        };
        ClearSearch.Click += (_, _) => { Search.Clear(); Search.Focus(); };
        Search.TextChanged += (_, _) => { cursor = 0; keyboardActive = false; Refresh(); };
        Tiles.MouseEnter += (_, _) => { if (keyboardActive) { keyboardActive = false; Refresh(); } };
        Groups.SelectionChanged += (_, _) =>
        {
            if (!refreshing && Groups.SelectedItem is string group) SelectGroup(group);
        };
        Groups.DragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent("FigureTools.Id")) Groups.IsDropDownOpen = true;
        };
        var targetStyle = new Style(typeof(ComboBoxItem), (Style)Resources[typeof(ComboBoxItem)]);
        targetStyle.Setters.Add(new Setter(AllowDropProperty, true));
        targetStyle.Setters.Add(new EventSetter(DragDrop.DropEvent, new DragEventHandler((sender, e) =>
        {
            if (e.Data.GetData("FigureTools.Id") is not string id || !catalog.Items.ContainsKey(id)) return;
            if (sender is ComboBoxItem item && item.Content is string group)
            {
                Groups.IsDropDownOpen = false;
                catalog.Move(id, group);
                Changed();
                e.Handled = true;
            }
        })));
        Groups.ItemContainerStyle = targetStyle;
        PreviewMouseWheel += (_, e) =>
        {
            if (Groups.IsDropDownOpen) return;
            e.Handled = true;
            if (!State.WheelPaging) return;
            if (Environment.TickCount64 - lastWheel < 150) return;
            lastWheel = Environment.TickCount64;
            Turn(e.Delta < 0 ? 1 : -1);
        };
        PreviewKeyDown += (_, e) =>
        {
            if (Groups.IsDropDownOpen) return;
            switch (e.Key)
            {
                case Key.Escape: if (Search.Text.Length > 0) Search.Clear(); else Hide(); break;
                case Key.Enter when Search.IsKeyboardFocused && matches.Count > 0: Launch(matches[cursor]); break;
                case Key.Up or Key.Down when Search.IsKeyboardFocused:
                    if (matches.Count > 0) { keyboardActive = true; cursor = (cursor + matches.Count + (e.Key == Key.Down ? 1 : -1)) % matches.Count; }
                    Refresh(); break;
                default: return;
            }
            e.Handled = true;
        };
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        WatchOutside(this, () => State.HidePanelOutside, Hide);
        Refresh();
    }

    void Save()
    {
        try { catalog.Save(); }
        catch (Exception ex) { MessageBox.Show("无法保存布局。" + ex.Message); }
    }

    void SelectGroup(string group)
    {
        State.Current = group;
        cursor = 0;
        Search.Clear();
        Refresh(); Save(); Search.Focus();
    }
    void Next(object sender, RoutedEventArgs e) => Turn(1);
    void Previous(object sender, RoutedEventArgs e) => Turn(-1);
    void Turn(int direction)
    {
        if (!Forward.IsEnabled) return;
        int next = cursor / SizePerPage + direction;
        if (next >= 0 && next * SizePerPage < matches.Count) cursor = next * SizePerPage;
        else if (Filtering || State.Groups.Count == 1)
            cursor = direction > 0 ? 0 : Math.Max(0, matches.Count - 1) / SizePerPage * SizePerPage;
        else
        {
            int n = State.Groups.Count;
            State.Current = State.Groups[(State.Groups.IndexOf(State.Current) + direction + n) % n];
            cursor = direction > 0 ? 0 : Math.Max(0, catalog.Find("").Count - 1) / SizePerPage * SizePerPage;
            Save();
        }
        Refresh(); Search.Focus();
    }

    void Refresh()
    {
        refreshing = true;
        Tiles.Rows = State.Order.Count <= 4 ? 1 : 2;
        Height = Tiles.Rows == 1 ? 360 : 440;
        matches = catalog.Find(Search.Text);
        cursor = Math.Clamp(cursor, 0, Math.Max(0, matches.Count - 1));
        int page = cursor / SizePerPage;
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Groups.Visibility = Filtering ? Visibility.Collapsed : Visibility.Visible;
        Groups.ItemsSource = State.Groups.ToArray();
        Groups.SelectedItem = State.Current;
        Caption.Text = Filtering ? $"全部分组 · {matches.Count} 项" : State.WheelPaging ? "滚轮翻页" : "点击翻页";
        ClearSearch.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        bool canTurn = matches.Count > SizePerPage || (!Filtering && State.Groups.Count > 1);
        Forward.IsEnabled = Backward.IsEnabled = canTurn;
        if (!Filtering && !canTurn) Caption.Text = "当前分组";
        Counter.Text = $"{page + 1} / {Math.Max(1, (matches.Count + SizePerPage - 1) / SizePerPage)}";
        Pins.Children.Clear(); Tiles.Children.Clear(); Recent.Children.Clear();
        for (int i = 0; i < 4; i++) Pins.Children.Add(Tile(State.Pins[i], i, false));
        for (int i = page * SizePerPage; i < Math.Min(matches.Count, page * SizePerPage + SizePerPage); i++)
            Tiles.Children.Add(Tile(matches[i], -1, keyboardActive && i == cursor));
        Empty.Text = matches.Count > 0 ? "" : Filtering ? "没有匹配的工具" : "从工具库将工具移入此组";
        foreach (var id in State.Recent.Where(id => catalog.Items.ContainsKey(id) && !State.Hidden.Contains(id)).Take(State.ShowRecent ? 2 : 0))
        {
            var b = new Button { Content = ShortName(id), ToolTip = catalog.Name(id), FontSize = 12, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(3) };
            b.Click += (_, _) => Launch(id);
            if (catalog.Items[id].Tool is IInsertTextTool) b.ContextMenu = Actions(id);
            Recent.Children.Add(b);
        }
        RecentLabel.Text = Recent.Children.Count == 0 ? "右键管理工具 · 拖动调整位置" : "最近";
        Total.Text = $"共 {catalog.Items.Count} 项";
        refreshing = false;
    }

    string ShortName(string id)
    {
        string name = catalog.Name(id);
        return name.Length > 6 ? name[..5] + "…" : name;
    }

    Button Tile(string? id, int slot, bool selected)
    {
        var content = new StackPanel();
        var tone = id == null ? Brushes.SlateGray : id == "calc" ? Brushes.Teal : id == "stamp" ? Brushes.RoyalBlue : id switch { "copy-s" or "hash" => Brushes.Chocolate, "json" or "base64" => Brushes.Teal, "url" or "radix" => Brushes.RoyalBlue, _ => Brushes.SlateBlue };
        content.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(9),
            Width = 35,
            Height = 35,
            Background = new SolidColorBrush(tone.Color) { Opacity = 0.11 },
            Child = new TextBlock
            {
                Text = id == null ? "＋" : catalog.Items[id].Icon,
                Foreground = tone,
                FontSize = id != null && catalog.Items[id].Icon.Length > 1 ? 15 : 22,
                MaxWidth = 34,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
        content.Children.Add(new TextBlock
        {
            Text = id == null ? "添加常用" : catalog.Name(id),
            MaxWidth = 84,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        });
        var b = new Button
        {
            Content = content,
            Padding = new Thickness(0),
            Margin = new Thickness(2),
            AllowDrop = true,
            Foreground = id == null ? Brushes.SlateGray : Foreground,
            Background = selected ? new SolidColorBrush(Color.FromRgb(231, 240, 255)) : Brushes.White,
            ToolTip = id == null ? "从工具库选择" : catalog.Items[id].Tool is IInsertTextTool ? "单击插入 · 右键查看更多选项" : catalog.Name(id) + " · 右键管理"
        };
        b.Click += (_, _) => { if (id == null) Library(slot); else Launch(id); };
        if (id != null)
        {
            b.ContextMenu = new ContextMenu();
            b.ContextMenuOpening += (_, _) => b.ContextMenu = Actions(id);
            Point origin = default;
            b.PreviewMouseLeftButtonDown += (_, e) => origin = e.GetPosition(this);
            b.PreviewMouseMove += (_, e) =>
            {
                if (b.IsPressed && (e.GetPosition(this) - origin).Length > 6)
                {
                    b.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(b, new DataObject("FigureTools.Id", id), DragDropEffects.Move);
                    Groups.IsDropDownOpen = false;
                }
            };
        }
        b.Drop += (_, e) =>
        {
            if (e.Data.GetData("FigureTools.Id") is not string source || !catalog.Items.ContainsKey(source)) return;
            if (slot >= 0) catalog.Pin(source, slot);
            else if (id != null) catalog.Move(source, catalog.Group(id), id);
            Save(); Refresh();
        };
        return b;
    }

    void Drag(object sender, MouseButtonEventArgs e) => DragMove();
    void Dismiss(object sender, RoutedEventArgs e) => Hide();

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    async System.Threading.Tasks.Task OpenFromTrigger()
    {
        int request = ++generation;
        var source = InputTarget.Capture();
        string? text = State.UseSelection && source != null ? await source.ReadSelectionAsync() : null;
        if (generation != request || settings != null || IsVisible || Dispatcher.HasShutdownStarted) return;
        Open();
        if (text != null && source != null && target?.Focus == source.Focus && target.Window == source.Window)
            SetSelection(text);
    }

    internal void Open()
    {
        generation++;
        target = IsVisible ? null : InputTarget.Capture();
        if (!IsVisible)
        {
            catalog.RefreshUsageScores(DateTimeOffset.UtcNow);
            cursor = 0;
            keyboardActive = false;
        }
        Search.Clear(); Refresh(); var point = Forms.Cursor.Position;
        var area = Forms.Screen.FromPoint(point).WorkingArea;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        void Move(int x, int y) => SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);
        Move(area.Left, area.Top);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        int x = Math.Clamp(point.X + 10, area.Left, Math.Max(area.Left, area.Right - (int)Math.Ceiling(Width * dpi.DpiScaleX)));
        int y = Math.Clamp(point.Y + 10, area.Top, Math.Max(area.Top, area.Bottom - (int)Math.Ceiling(Height * dpi.DpiScaleY)));
        Move(x, y);
        Show();
        Activate(); Search.Focus(); Keyboard.Focus(Search);
    }

    SettingsWindow? settings;
    internal Action<AppSettings>? ApplySettings { get; set; }

    internal void Toggle()
    {
        if (settings != null) { settings.Activate(); return; }
        if (IsVisible) Hide();
        else _ = OpenFromTrigger();
    }

    internal void ReportStartupIssues()
    {
        if (catalog.NeedsMigration && catalog.Errors.Count == 0) Save();
        if (catalog.Errors.Count > 0)
            MessageBox.Show(string.Join(Environment.NewLine, catalog.Errors), "插件加载失败");
    }

    internal void SettingsChanged()
    {
        if (!State.UseSelection) SetSelection(null);
        if (!State.DeveloperMode) monitor?.Close();
        SyncDeveloperTimer();
        Refresh();
    }

    internal void ShowMemoryMonitor()
    {
        Hide();
        if (monitor != null) { monitor.Activate(); return; }
        monitor = new MemoryMonitorWindow(Resources, () => (catalog.Items.Count, windows.Count));
        monitor.Closed += (_, _) => monitor = null;
        monitor.Show();
    }

    void SyncDeveloperTimer()
    {
        if (State.DeveloperMode && IsVisible)
        {
            UpdateDeveloperLabel();
            if (!memoryTimer.IsEnabled) memoryTimer.Start();
        }
        else
        {
            memoryTimer.Stop();
            UpdateDeveloperLabel();
        }
    }

    void UpdateDeveloperLabel()
    {
        if (!State.DeveloperMode)
        {
            BuildLabel.Text = versionText;
            BuildLabel.Cursor = null;
            BuildLabel.ToolTip = null;
            return;
        }
        var snap = MemorySnapshot.Capture(catalog.Items.Count, windows.Count);
        BuildLabel.Text = $"RAM {snap.WorkingSetMb:F0} MB";
        BuildLabel.Cursor = Cursors.Hand;
        BuildLabel.ToolTip = $"{versionText} · 点击打开内存监控";
    }

    internal void Configure() => Configure(null, EventArgs.Empty);

    void Configure(object? sender, EventArgs e)
    {
        if (ApplySettings == null) return;
        Hide();
        if (settings != null) { settings.Activate(); return; }
        string? startupError = null;
        try { State.StartAtLogin = LoginStartup.Current.Enabled; }
        catch (Exception ex) { startupError = ex.Message; }
        settings = new SettingsWindow(State.Settings, ApplySettings);
        if (startupError != null)
        {
            settings.StartAtLogin.IsEnabled = false;
            settings.StartAtLogin.Content = "无法读取登录启动项";
            settings.StartAtLogin.ToolTip = startupError;
        }
        settings.Closed += (_, _) => settings = null;
        settings.Show();
    }

}
