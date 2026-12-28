using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace FigureTools;

public partial class Toolbox : Window
{
    readonly Catalog catalog;
    Layout State => catalog.State;
    const int SizePerPage = 8;
    int cursor;
    long lastWheel;
    bool refreshing;
    bool Filtering => !string.IsNullOrWhiteSpace(Search.Text);
    List<string> matches = new();
    readonly Dictionary<string, Window> windows = new();

    public Toolbox() : this(new Catalog()) { }
    internal Toolbox(Catalog source)
    {
        catalog = source;
        catalog.RemovingTool += id =>
        {
            if (!windows.Remove(id, out var old)) return;
            old.Content = null;
            old.Close();
        };
        InitializeComponent();
        BuildLabel.Text = "v" + typeof(Toolbox).Assembly.GetName().Version!.ToString(3);
        SelectionBadge.Click += (_, _) => { SetSelection(null); Search.Focus(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) SetSelection(null); };
        ClearSearch.Click += (_, _) => { Search.Clear(); Search.Focus(); };
        Search.TextChanged += (_, _) => { cursor = 0; Refresh(); };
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
                    if (matches.Count > 0) cursor = (cursor + matches.Count + (e.Key == Key.Down ? 1 : -1)) % matches.Count;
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
        Counter.Text = $"{page + 1} / {Math.Max(1, (matches.Count + 7) / 8)}";
        Pins.Children.Clear(); Tiles.Children.Clear(); Recent.Children.Clear();
        for (int i = 0; i < 4; i++) Pins.Children.Add(Tile(State.Pins[i], i, false));
        for (int i = page * 8; i < Math.Min(matches.Count, page * 8 + 8); i++)
            Tiles.Children.Add(Tile(matches[i], -1, i == cursor));
        Empty.Text = matches.Count > 0 ? "" : Filtering ? "没有匹配的工具" : "从工具库将工具移入此组";
        foreach (var id in State.Recent.Where(id => catalog.Items.ContainsKey(id) && !State.Hidden.Contains(id)).Take(State.ShowRecent ? 2 : 0))
        {
            var b = new Button { Content = ShortName(id), ToolTip = catalog.Name(id), FontSize = 12, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(3) };
            b.Click += (_, _) => Launch(id);
            if (id == "uuid") b.ContextMenu = Actions(id);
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
            ToolTip = id == null ? "从工具库选择" : id == "uuid" ? "单击插入 UUID · 右键批量生成或选择格式" : catalog.Name(id) + " · 右键管理"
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

    InputTarget? target;
    int generation;

    string? selection;
    void SetSelection(string? text)
    {
        selection = text;
        SelectionBadge.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        SelectionBadge.Content = text == null ? "" : $"已选 {text.Length} 字符  ×";
    }

    async void Launch(string id, bool options = false, string? librarySelection = null)
    {
        if (!catalog.Items.ContainsKey(id)) return;
        var selected = State.UseSelection ? librarySelection ?? selection : null;
        var destination = target;
        int request = ++generation;
        target = null;
        Hide();
        try
        {
            var tool = catalog.Items[id].Tool;
            string? fallback = null;
            bool inserted = false;
            if (id == "uuid" && !options)
            {
                var uuid = Guid.NewGuid();
                inserted = destination != null && await destination.InsertUuid(uuid);
                if (generation != request) return;
                if (!inserted) fallback = uuid.ToString("D");
            }
            if (!inserted && tool is ITool view)
            {
                if (!windows.TryGetValue(id, out var w))
                {
                    w = CreateToolWindow(id, view);
                    windows.Add(id, w);
                }
                if (selected is { Length: > 0 } && view is ISelectedTextTool receiver)
                    receiver.SetSelectedText(selected);
                if (fallback != null) ((DeveloperTool)tool).ShowFallback(fallback);
                w.Title = id == "uuid" ? "UUID 生成与格式" : catalog.Name(id);
                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                w.Show(); w.Activate();
            }
            else if (tool is IQuickAction action) action.Execute();
            State.Recent.Remove(id); State.Recent.Insert(0, id);
            State.Recent = State.Recent.Take(6).ToList();
            Save();
        }
        catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, "工具打开失败"); }
    }

    Window CreateToolWindow(string id, ITool tool)
    {
        var w = new Window
        {
            Title = catalog.Name(id),
            Width = catalog.Items[id].Tool is DeveloperTool ? 620 : id == "calc" ? 550 : 504,
            Height = catalog.Items[id].Tool is DeveloperTool ? 558 : id == "stamp" ? 426 : id == "calc" ? 570 : 444,
            MinWidth = id == "calc" ? 530 : 480,
            MinHeight = 300,
            Background = Brushes.White,
            FontFamily = FontFamily,
            FontSize = 14,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        if (catalog.Items[id].File == null) w.Resources.MergedDictionaries.Add(Resources);
        else w.Resources[typeof(Button)] = Resources[typeof(Button)];
        var panel = new DockPanel { Margin = new Thickness(18, 12, 18, 12) };
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var pin = new CheckBox { Style = (Style)Resources["PinStyle"], Content = "置顶", VerticalAlignment = VerticalAlignment.Center };
        pin.Click += (_, _) => w.Topmost = pin.IsChecked == true;
        DockPanel.SetDock(pin, Dock.Right);
        var back = new Button { Content = "‹  工具箱", HorizontalAlignment = HorizontalAlignment.Left };
        void Return() { w.Hide(); Open(); }
        back.Click += (_, _) => Return();
        bar.Children.Add(pin); bar.Children.Add(back);
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(new ScrollViewer { Content = tool.CreateView(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        w.Content = panel;
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) Return(); };
        w.Closing += (_, e) =>
        {
            if (!windows.TryGetValue(id, out var cached) || cached != w) return;
            e.Cancel = true;
            w.Hide();
        };
        return w;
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

    void Open()
    {
        generation++;
        target = IsVisible ? null : InputTarget.Capture();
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
    Action<AppSettings>? applySettings;

    void Configure(object? sender, EventArgs e)
    {
        if (applySettings == null) return;
        Hide();
        if (settings != null) { settings.Activate(); return; }
        string? startupError = null;
        try { State.StartAtLogin = LoginStartup.Current.Enabled; }
        catch (Exception ex) { startupError = ex.Message; }
        settings = new SettingsWindow(State.Settings, applySettings);
        if (startupError != null)
        {
            settings.StartAtLogin.IsEnabled = false;
            settings.StartAtLogin.Content = "无法读取登录启动项";
            settings.StartAtLogin.ToolTip = startupError;
        }
        settings.Closed += (_, _) => settings = null;
        settings.Show();
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--exit-for-uninstall"]) return UninstallExit.Request();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (Array.Exists(args, x => x == "--check-hook"))
        {
            try
            {
                using var probe = new MouseTrigger(() => { }) { Enabled = false };
                SelfTest.CheckHotkeys();
                Console.WriteLine("Mouse hook and keyboard registration, conflict and rollback passed");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        if (Array.Exists(args, x => x == "--check-startup")) return SelfTest.CheckStartup();
        if (Array.Exists(args, x => x == "--check-selection")) return CheckSelection(app);
        if (Array.Exists(args, x => x == "--check-dismiss")) return CheckDismiss(app);
        if (Array.Exists(args, x => x == "--check-insert")) return CheckInsert(app);
        if (args.Length is 2 or 3 && args[0] == "--check-plugins") return CheckPlugins(app, args[1], args.ElementAtOrDefault(2));
        if (Array.Exists(args, x => x == "--self-test")) return SelfTest.Run();
        using var mutex = new Mutex(true, "FigureTools.Desktop", out bool first);
        if (!first) { MessageBox.Show("指尖工具已运行，请使用唤起键或托盘图标。"); return 0; }
        using var exitListener = UninstallExit.Listen(app);
        var window = new Toolbox();
        if (window.catalog.NeedsMigration && window.catalog.Errors.Count == 0) window.Save();
        if (window.catalog.Errors.Count > 0) MessageBox.Show(string.Join(Environment.NewLine, window.catalog.Errors), "插件加载失败");
        using var menu = new Forms.ContextMenuStrip();
        using var iconStream = Application.GetResourceStream(new Uri("pack://application:,,,/FigureTools;component/Assets/FigureTools.ico")).Stream;
        using var trayIcon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize);
        using var tray = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Text = "指尖工具",
            ContextMenuStrip = menu,
            Visible = true
        };
        PluginWatcher? watcher = null;
        try
        {
            watcher = new PluginWatcher(window.catalog.PluginFolder, () =>
            {
                bool changed = window.catalog.ReloadPlugins();
                if (changed) window.Changed();
                if (window.catalog.PluginErrors.Count != 0)
                    tray.ShowBalloonTip(4000, "插件加载异常", window.catalog.PluginErrors[0], Forms.ToolTipIcon.Warning);
                else if (changed)
                    tray.ShowBalloonTip(2000, "插件已更新", $"工具库现有 {window.catalog.Items.Count} 项工具。", Forms.ToolTipIcon.Info);
            });
        }
        catch (Exception ex) { MessageBox.Show("无法自动监听插件目录，请在工具库手动刷新。"+ex.Message); }
        using var watchLifetime = watcher;
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.Open(); };
        menu.Items.Add("打开指尖工具", null, (_, _) => window.Open());
        menu.Items.Add("工具库", null, (_, _) => window.Library());
        menu.Items.Add("设置", null, window.Configure);
        menu.Items.Add("退出", null, (_, _) => app.Shutdown());
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
        using var triggers = new Triggers(source, () => app.Dispatcher.BeginInvoke(() =>
        {
            if (window.settings != null) { window.settings.Activate(); return; }
            if (window.IsVisible) window.Hide(); else _ = window.OpenFromTrigger();
        }));
        var state = window.State;
        if (state.Triggers?.Valid != true) state.Triggers = new();
        void Status(TriggerOptions options) => tray.Text = "指尖工具 · " + options.Summary;
        window.applySettings = next =>
        {
            triggers.Apply(next.Triggers, () =>
            {
                var previous = state.Settings;
                state.Settings = next;
                try
                {
                    if (next.StartAtLogin != previous.StartAtLogin)
                        LoginStartup.Current.Apply(next.StartAtLogin, window.catalog.Save);
                    else window.catalog.Save();
                }
                catch { state.Settings = previous; throw; }
            });
            if (!next.UseSelection) window.SetSelection(null);
            Status(next.Triggers);
            window.Refresh();
        };
        try
        {
            triggers.Apply(state.Triggers, () => { });
            Status(state.Triggers);
        }
        catch (Exception ex)
        {
            var fallback = state.Triggers with { Key = Key.None, Modifiers = ModifierKeys.None };
            try { triggers.Apply(fallback, () => { }); }
            catch { fallback = new(TriggerButton.None); }
            Status(fallback);
            MessageBox.Show(ex.Message + Environment.NewLine + "当前可用方式：" + fallback.Summary + "。请从托盘打开设置。", "设置");
        }
        if (state.ShowOnStartup) window.Open();
        return app.Run();
    }
}















