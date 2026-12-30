using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;


namespace FigureTools;

public partial class Toolbox
{
    Window? library;
    Action? updateLibrary;

    internal void Changed()
    {
        Save(); Refresh(); updateLibrary?.Invoke();
    }

    string AskName(string label, string title, string initial = "")
    {
        var owner = library ?? this;
        var dialog = new Window {
            Owner = owner, Title = title, Width = 370, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FontFamily = FontFamily, FontSize = 14, Foreground = Foreground, Background = Brushes.White
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        var panel = new StackPanel { Margin = new Thickness(18) };
        var input = new TextBox { Text = initial, Height = 38, Margin = new Thickness(0,8,0,16) };
        panel.Children.Add(new TextBlock { Text = label });
        panel.Children.Add(input);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "确定", IsDefault = true, IsEnabled = initial.Trim() != "" };
        input.TextChanged += (_,_) => ok.IsEnabled = input.Text.Trim() != "";
        ok.Click += (_,_) => dialog.DialogResult = true;
        buttons.Children.Add(new Button { Content = "取消", IsCancel = true, Background = Brushes.White, Margin = new Thickness(0,0,6,0) });
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        dialog.Loaded += (_,_) => { input.Focus(); input.SelectAll(); };
        editingName = true;
        try { return dialog.ShowDialog() == true ? input.Text.Trim() : ""; }
        finally { editingName = false; }
    }

    bool editingName;
    void NewGroup(object sender, RoutedEventArgs e)
    {
        string group = AskName("输入新分组名称", "新建分组").Trim();
        if (group == "") return;
        if (!State.Groups.Contains(group)) State.Groups.Add(group);
        SelectGroup(group);
        updateLibrary?.Invoke();
        if (library == null) Open();
    }

    ContextMenu Actions(string id)
    {
        var menu = new ContextMenu();
        void Item(string label, Action fn, ItemsControl? parent = null)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => { if (catalog.Items.ContainsKey(id)) { fn(); Changed(); } };
            (parent ?? menu).Items.Add(item);
        }
        if (catalog.Items[id].Tool is IInsertTextTool insertion) Item(insertion.OptionsLabel, () => Launch(id, true));
        if (catalog.Items[id].Tool is IToolSettings settings)
        {
            var item = new MenuItem { Header = "设置" };
            item.Click += (_, _) => { if (catalog.Items.ContainsKey(id)) ShowToolSettings(id, settings); };
            menu.Items.Add(item);
        }
        int pin = Array.IndexOf(State.Pins, id);
        if (pin >= 0) Item("取消固定", () => State.Pins[pin] = null);
        else
        {
            var slots = new MenuItem { Header = "固定到常用" };
            menu.Items.Add(slots);
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                Item($"{i + 1}   " + (State.Pins[i] is string other ? catalog.Name(other) : "空位"), () => catalog.Pin(id, slot), slots);
            }
        }
        var groups = new MenuItem { Header = "移动到分组" };
        menu.Items.Add(groups);
        foreach (string group in State.Groups)
            Item(group, () => catalog.Move(id, group), groups);
        Item("编辑名称", () =>
        {
            var name = AskName("显示名称", "编辑工具", catalog.Name(id)).Trim();
            if (name != "") State.Names[id] = name;
        });
        if (State.Hidden.Contains(id)) Item("启用", () => catalog.SetToolEnabled(id, true));
        else Item("关闭", () => catalog.SetToolEnabled(id, false));
        if (catalog.Items[id].File is string file)
            Item("卸载插件…", () =>
            {
                if (MessageBox.Show($"停用 {Path.GetFileName(file)} 中的全部工具？相关窗口将关闭，文件保留为 .disabled。", "卸载插件", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                try { catalog.DisablePlugin(file); }
                catch (Exception e) { MessageBox.Show(e.Message); }
            });
        return menu;
    }

    static FrameworkElement ToggleSwitch(bool enabled)
    {
        var track = new Border
        {
            Width = 36,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(enabled ? Color.FromRgb(0x25, 0x63, 0xEB) : Color.FromRgb(0xCB, 0xD5, 0xE1)),
            Child = new System.Windows.Shapes.Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = Brushes.White,
                HorizontalAlignment = enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            }
        };
        return track;
    }

    void Manage(object sender, RoutedEventArgs e) => Library();

    void InstallFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "选择已编译的插件文件夹" };
        if (dialog.ShowDialog(library) != true) return;
        if (MessageBox.Show(library, "将复制整个目录并以当前用户权限运行插件。确认安装此可信文件夹？", "安装文件夹", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            int count = catalog.InstallFolder(dialog.FolderName);
            Changed();
            MessageBox.Show(library, $"已加载 {count} 项工具。", "安装文件夹");
        }
        catch (Exception ex) { MessageBox.Show(library, ex.GetBaseException().Message, "安装失败"); }
    }

    void Install()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "指尖工具插件 (*.dll)|*.dll" };
        if (dialog.ShowDialog(library) != true) return;
        var replacing = File.Exists(Path.Combine(catalog.PluginFolder, Path.GetFileName(dialog.FileName)));
        var message = replacing ? "将替换同名插件并关闭其窗口。请先保存输入。" : "";
        if (MessageBox.Show(library, message+"插件将以当前用户权限执行代码。确认安装此可信 DLL？",
            "安装插件", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try
        {
            int count = catalog.InstallPlugin(dialog.FileName);
            Changed();
            MessageBox.Show(library, $"已加载 {count} 项工具。", "安装插件");
        }
        catch (Exception e) { MessageBox.Show(library, e.GetBaseException().Message, "插件安装失败"); }
    }

    void RefreshPlugins()
    {
        if (catalog.ReloadPlugins()) Changed();
        var report = catalog.PluginErrors.Count == 0
            ? $"已刷新，当前有 {catalog.Items.Values.Count(entry => entry.File != null)} 项插件工具。"
            : string.Join(Environment.NewLine, catalog.PluginErrors);
        MessageBox.Show(library, report, "刷新插件");
    }

    internal void Library(int slot = -1)
    {
        var selected = selection;
        Hide();
        library?.Close();
        var w = new Window
        {
            Title = slot < 0 ? "指尖工具 · 工具库" : $"选择常用工具 · 位置 {slot + 1}",
            Width = 710,
            Height = 530,
            MinWidth = 665,
            MinHeight = 320,
            FontFamily = FontFamily,
            FontSize = 14,
            Background = Brushes.White,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        library = w;
        WatchOutside(w, () => State.CloseLibraryOutside, w.Close);
        w.Resources.MergedDictionaries.Add(Resources);
        var panel = new DockPanel { Margin = new Thickness(18) };
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var search = new TextBox { Padding = new Thickness(6), ToolTip = "搜索名称、分组或拼音首字母" };
        Button ButtonFor(string text, Action action)
        {
            var b = new Button { Content = text, Margin = new Thickness(5, 0, 0, 0), Padding = new Thickness(10, 6, 10, 6) };
            b.Click += (_, _) => action();
            DockPanel.SetDock(b, Dock.Right);
            return b;
        }
        bar.Children.Add(ButtonFor("安装 DLL", Install));
        bar.Children.Add(ButtonFor("安装文件夹", InstallFolder));
        bar.Children.Add(ButtonFor("刷新插件", RefreshPlugins));
        bar.Children.Add(ButtonFor("新建分组", () => NewGroup(w, new RoutedEventArgs())));
        bar.Children.Add(new TextBlock { Text = "搜索  ", VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(search);
        DockPanel.SetDock(bar, Dock.Top); panel.Children.Add(bar);
        var filter = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var selector = new ComboBox { Width = 180, Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left };
        filter.Children.Add(ButtonFor("删除空组", () =>
        {
            if (selector.SelectedIndex < 1) return;
            var group = State.Groups[selector.SelectedIndex - 1];
            if (State.Groups.Count <= 1 || catalog.Items.Keys.Any(id => catalog.Group(id) == group))
            { MessageBox.Show("请保留至少一个分组，并先移走组内全部工具（包括隐藏项）。"); return; }
            State.Groups.Remove(group);
            if (State.Current == group) State.Current = State.Groups[0];
            Changed();
        }));
        filter.Children.Add(selector);
        DockPanel.SetDock(filter, Dock.Top); panel.Children.Add(filter);
        var rows = new StackPanel();
        panel.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        w.Content = panel;
        void Render()
        {
            rows.Children.Clear();
            var group = selector.SelectedIndex > 0 ? selector.SelectedItem as string : null;
            foreach (var id in catalog.Find(search.Text, true).Where(i => group == null || catalog.Group(i) == group))
            {
                var row = new DockPanel { Margin = new Thickness(0, 4, 4, 4) };
                bool enabled = !State.Hidden.Contains(id);
                var toggle = ButtonFor("", () => { catalog.SetToolEnabled(id, !enabled); Changed(); });
                toggle.Padding = new Thickness(4);
                toggle.Margin = new Thickness(0, 0, 8, 0);
                toggle.Background = Brushes.Transparent;
                toggle.VerticalAlignment = VerticalAlignment.Center;
                toggle.ToolTip = enabled ? "已启用，点击停用" : "已停用，点击启用";
                toggle.Content = ToggleSwitch(enabled);
                var more = ButtonFor("管理", () => { });
                more.Click += (_, _) =>
                {
                    if (!catalog.Items.ContainsKey(id)) return;
                    var menu = Actions(id);
                    menu.PlacementTarget = more;
                    menu.IsOpen = true;
                };
                row.Children.Add(more);
                row.Children.Add(toggle);
                if (enabled && slot >= 0)
                {
                    row.Children.Add(ButtonFor("固定", () =>
                    {
                        catalog.Pin(id, slot); Changed(); w.Close(); Open();
                    }));
                }
                var tone = id == "calc" ? Brushes.Teal : id == "stamp" ? Brushes.RoyalBlue : id switch { "copy-s" or "hash" => Brushes.Chocolate, "json" or "base64" => Brushes.Teal, "url" or "radix" => Brushes.RoyalBlue, _ => Brushes.SlateBlue };
                var iconBtn = new Button
                {
                    Width = 30,
                    Height = 30,
                    Padding = new Thickness(0),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = enabled,
                    Background = new SolidColorBrush(tone.Color) { Opacity = enabled ? 0.12 : 0.06 },
                    ToolTip = enabled ? (slot >= 0 ? "点击固定到常用" : "点击使用") : "已停用",
                    Content = new TextBlock
                    {
                        Text = catalog.Items[id].Icon,
                        Foreground = enabled ? tone : Brushes.SlateGray,
                        FontSize = catalog.Items[id].Icon.Length > 1 ? 12 : 17,
                        FontWeight = FontWeights.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                iconBtn.Click += (_, _) =>
                {
                    if (slot >= 0) { catalog.Pin(id, slot); Changed(); w.Close(); Open(); }
                    else { w.Close(); Launch(id, true, selected); }
                };
                DockPanel.SetDock(iconBtn, Dock.Left);
                row.Children.Add(iconBtn);
                row.Children.Add(new TextBlock
                {
                    Text = catalog.Name(id),
                    Width = 175,
                    Foreground = enabled ? Foreground : Brushes.SlateGray,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = catalog.Items[id].File ?? "内置工具"
                });
                string status = !enabled ? " · 已停用" : State.Pins.Contains(id) ? " · 常用" : "";
                row.Children.Add(new TextBlock
                {
                    Text = catalog.Group(id) + status,
                    Foreground = Brushes.SlateGray,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                });
                rows.Children.Add(row);
            }
            if (rows.Children.Count == 0) rows.Children.Add(new TextBlock { Text = "没有匹配的工具" });
        }
        search.TextChanged += (_, _) => Render();
        selector.SelectionChanged += (_, _) => Render();
        updateLibrary = () =>
        {
            int current = selector.SelectedIndex;
            selector.ItemsSource = new[] { "全部分组" }.Concat(State.Groups).ToArray();
            selector.SelectedIndex = Math.Clamp(current, 0, State.Groups.Count);
            Render();
        };
        updateLibrary();
        w.Closed += (_, _) => { library = null; updateLibrary = null; };
        w.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { w.Close(); Open(); } };
        w.Show(); w.Activate(); search.Focus();
    }
}
