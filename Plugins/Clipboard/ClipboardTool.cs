using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Clip = System.Windows.Clipboard;

namespace FigureTools.Plugins.ClipboardHistory;

public sealed class ClipboardPack : IToolPack
{
    public IEnumerable<PluginTool> CreateTools(PluginPreferences preferences)
    {
        var tool = new ClipboardTool(preferences);
        yield return new PluginTool(typeof(ClipboardTool).FullName!, tool.Name, tool.Group, tool.Icon, tool.Keywords, tool);
    }
}

sealed class ClipboardTool : ITool, IToolInfo, IToolWindowSize, IToolSettings, IDisposable
{
    sealed record StoredImage(string FileName);

    sealed record PersistedEntry(
        string Kind,
        string SearchText,
        DateTime Recorded,
        string Source,
        bool Favorite,
        string[]? Files,
        string? ImageFile,
        long Bytes);

    sealed record Entry(string Kind, string SearchText, object Value, long Bytes)
    {
        public bool Favorite { get; set; }
        public DateTime Recorded { get; init; } = DateTime.Now;
        public string Source { get; set; } = "";
        public BitmapSource? AppIcon { get; set; }
        public Brush? ColorBrush { get; init; }
        public BitmapSource? Thumbnail { get; init; }
        public bool HasColor => ColorBrush != null;
        public string Day => Recorded.Date == DateTime.Today ? "今天" :
            Recorded.Date == DateTime.Today.AddDays(-1) ? "昨天" : Recorded.ToString("yyyy-MM-dd");
        public string RelativeTime
        {
            get
            {
                var span = DateTime.Now - Recorded;
                if (span.TotalMinutes < 1) return "刚刚";
                if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}分钟前";
                if (span.TotalDays < 1) return $"{(int)span.TotalHours}小时前";
                return Recorded.ToString("MM-dd");
            }
        }
        public string Meta => string.IsNullOrEmpty(Source) ? RelativeTime : $"{Source} · {RelativeTime}";
        public string Title => Value is string[] paths ? Path.GetFileName(paths[0]) :
            SearchText[..Math.Min(120, SearchText.Length)].ReplaceLineEndings(" ");
        public string Detail => Value is string[] paths ? $"{paths.Length} 个文件" :
            Value is byte[] or StoredImage ? SearchText : $"{SearchText.Length} 字";
        public string FooterMeta => string.IsNullOrEmpty(Source)
            ? $"{Kind} · {Detail} · {Recorded:HH:mm}"
            : $"{Kind} · {Detail} · {Recorded:HH:mm} · {Source}";
        public string Mark => Kind[..1];
    }

    readonly List<Entry> history = new();
    readonly Dictionary<string, BitmapSource?> iconCache = new(StringComparer.OrdinalIgnoreCase);
    readonly PluginPreferences? preferences;
    readonly string storageDir;
    readonly string imagesDir;
    readonly string historyFile;
    readonly HwndSource listener;
    readonly DispatcherTimer retry = new() { Interval = TimeSpan.FromMilliseconds(75) };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    bool allowEnterCopy;
    bool allowDoubleClickCopy;
    bool persistHistory = true;
    int maxHistory = 100;
    readonly TextBox search = new()
    {
        ToolTip = "按内容、来源或文件路径搜索",
        BorderThickness = new Thickness(0),
        Background = Brushes.Transparent,
        FontSize = 15,
        Padding = new Thickness(0),
        VerticalContentAlignment = VerticalAlignment.Center
    };
    readonly ComboBox filter = new() { ItemsSource = new[] { "全部", "文本", "图片", "文件", "收藏" }, SelectedIndex = 0, MinWidth = 74 };
    readonly CheckBox paused = new() { Content = "暂停记录", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
    readonly ListBox list = new()
    {
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Stretch
    };
    readonly TextBlock status = new() { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
    FrameworkElement? view;
    uint ownSequence;
    int attempts;
    bool disposed;
    const long Budget = 48 * 1024 * 1024;
    public string Name => "剪切板";
    public string Group => "开发";
    public string Keywords => "剪切板 剪贴板 clipboard jqb jtb 复制 粘贴 历史 收藏";
    public string Icon => "▤";
    public double Width => 710;
    public double Height => 565;

    [DllImport("user32.dll", SetLastError = true)] static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint id);
    [DllImport("user32.dll", SetLastError = true)] static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    public ClipboardTool(PluginPreferences? preferences = null)
    {
        this.preferences = preferences;
        storageDir = !string.IsNullOrWhiteSpace(preferences?.DataDirectory)
            ? preferences.DataDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FigureTools", "clipboard");
        imagesDir = Path.Combine(storageDir, "images");
        historyFile = Path.Combine(storageDir, "history.json");
        allowEnterCopy = preferences?.Read("copy.enter") == "true";
        allowDoubleClickCopy = preferences?.Read("copy.doubleClick") == "true";
        persistHistory = preferences?.Read("history.persist") != "false";
        if (int.TryParse(preferences?.Read("history.limit"), out int limit) && limit is 50 or 100 or 200 or 500)
            maxHistory = limit;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveHistory(); };
        if (persistHistory) LoadHistory();
        listener = new HwndSource(new HwndSourceParameters("FigureTools.ClipboardHistory") { ParentWindow = new IntPtr(-3) });
        listener.AddHook(OnMessage);
        if (!AddClipboardFormatListener(listener.Handle))
        {
            var error = new Win32Exception();
            listener.Dispose();
            throw error;
        }
        retry.Tick += (_, _) => ReadLatest();
    }

    IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x031D && paused.IsChecked != true)
        {
            attempts = 0;
            retry.Start();
        }
        return IntPtr.Zero;
    }

    void ReadLatest()
    {
        retry.Stop();
        var sequence = GetClipboardSequenceNumber();
        if (paused.IsChecked == true || sequence == ownSequence) return;
        try
        {
            var data = Clip.GetDataObject();
            if (data == null || data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false) ||
                data.GetDataPresent("CanIncludeInClipboardHistory", false)) return;
            var entry = ReadEntry(data);
            if (entry == null || sequence != GetClipboardSequenceNumber()) return;
            GetWindowThreadProcessId(GetClipboardOwner(), out uint pid);
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                entry.Source = process.ProcessName;
                var exePath = process.MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath)) entry.AppIcon = GetAppIcon(exePath);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { }
            var previous = history.FirstOrDefault(item => item.Kind == entry.Kind &&
                item.Kind != "图片" && item.SearchText == entry.SearchText);
            if (previous != null) { entry.Favorite = previous.Favorite; RemoveEntry(previous); }
            if (persistHistory && entry.Value is byte[] png) entry = StoreImageEntry(entry, png);
            history.Insert(0, entry);
            TrimHistory();
            ScheduleSave();
            Refresh();
        }
        catch (ExternalException) { if (++attempts < 5) retry.Start(); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or System.IO.IOException)
        { status.Text = "此条剪贴板内容无法读取。"; }
    }

    BitmapSource? GetAppIcon(string exePath)
    {
        if (iconCache.TryGetValue(exePath, out var cached)) return cached;
        BitmapSource? icon = null;
        var info = new SHFILEINFO();
        if (SHGetFileInfo(exePath, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 | 0x1) != IntPtr.Zero &&
            info.hIcon != IntPtr.Zero)
        {
            try
            {
                icon = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();
            }
            finally { DestroyIcon(info.hIcon); }
        }
        iconCache[exePath] = icon;
        return icon;
    }

    static Entry? ReadEntry(IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            var paths = string.Join(Environment.NewLine, files);
            return new Entry("文件", paths, files, paths.Length * 2L);
        }
        if (data.GetData(DataFormats.Bitmap) is BitmapSource image)
        {
            long rawBytes = 4L * image.PixelWidth * image.PixelHeight;
            if (rawBytes <= 0 || rawBytes > Budget) return null;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var ms = new System.IO.MemoryStream();
            encoder.Save(ms);
            var png = ms.ToArray();
            var thumb = new BitmapImage();
            thumb.BeginInit();
            thumb.CacheOption = BitmapCacheOption.OnLoad;
            thumb.DecodePixelHeight = Math.Min(130, image.PixelHeight);
            thumb.StreamSource = new System.IO.MemoryStream(png);
            thumb.EndInit();
            thumb.Freeze();
            return new Entry("图片", $"{image.PixelWidth} × {image.PixelHeight}", png, png.Length) { Thumbnail = thumb };
        }
        if (data.GetData(DataFormats.UnicodeText) is string text && text.Length is > 0 and <= 500000)
            return new Entry("文本", text, text, text.Length * 2L) { ColorBrush = TryParseColor(text) };
        return null;
    }

    static Brush? TryParseColor(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length is not (4 or 7 or 9) || trimmed[0] != '#') return null;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(trimmed);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch (FormatException) { return null; }
    }

    public FrameworkElement CreateView()
    {
        if (view != null) return view;
        using var stream = typeof(ClipboardTool).Assembly.GetManifestResourceStream("History.xaml")!;
        var templates = (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);

        var root = new DockPanel();

        // 顶部无边框搜索与筛选栏
        var searchBar = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(2, 2, 2, 10),
            Margin = new Thickness(0, 0, 0, 4)
        };
        DockPanel.SetDock(searchBar, Dock.Top);
        var bar = new DockPanel();
        filter.Style = (Style)templates["FilterCombo"];
        filter.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(filter, Dock.Right);
        bar.Children.Add(filter);
        var searchGlyph = new TextBlock
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            Text = "\uE721",
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 10, 0)
        };
        DockPanel.SetDock(searchGlyph, Dock.Left);
        bar.Children.Add(searchGlyph);
        var input = new Grid();
        var hint = new TextBlock
        {
            Text = "搜索剪贴板 · Tab 筛选",
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        input.Children.Add(hint);
        input.Children.Add(search);
        bar.Children.Add(input);
        searchBar.Child = bar;
        root.Children.Add(searchBar);

        // 底部单行状态与操作栏
        var footerBorder = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(2, 10, 2, 0),
            Margin = new Thickness(0, 6, 0, 0)
        };
        DockPanel.SetDock(footerBorder, Dock.Bottom);
        var footer = new DockPanel();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(actions, Dock.Right);

        var subtleStyle = (Style)templates["SubtleButton"];
        void SubtleButton(string label, Action action)
        {
            var button = new Button { Content = label, Style = subtleStyle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) };
            button.Click += (_, _) => action();
            actions.Children.Add(button);
        }
        SubtleButton("清空", () =>
        {
            if (history.Count > 0 && MessageBox.Show("清空本次会话的所有记录（含收藏）？", Name,
                MessageBoxButton.YesNo) == MessageBoxResult.Yes) { ClearAll(); Refresh(); }
        });
        paused.Foreground = new SolidColorBrush(Color.FromRgb(0x52, 0x67, 0x80));
        paused.VerticalContentAlignment = VerticalAlignment.Center;
        paused.Padding = new Thickness(4, 0, 0, 0);
        paused.Margin = new Thickness(6, 0, 2, 0);
        actions.Children.Add(paused);

        footer.Children.Add(actions);
        status.Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B));
        footer.Children.Add(status);
        footerBorder.Child = footer;
        root.Children.Add(footerBorder);

        // 中部列表填充剩余空间
        list.ItemContainerStyle = (Style)templates["HistoryItemStyle"];
        list.ItemTemplate = (DataTemplate)templates["HistoryRow"];
        list.GroupStyle.Add(new GroupStyle { HeaderTemplate = (DataTemplate)templates["DayHeader"] });
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetCanContentScroll(list, false);
        root.Children.Add(list);

        search.TextChanged += (_, _) => { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Refresh(); };
        filter.SelectionChanged += (_, _) => Refresh();
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)
            { filter.Focus(); filter.IsDropDownOpen = true; e.Handled = true; }
            else if (e.Key == Key.Down && list.SelectedItem != null)
            { (list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem)?.Focus(); e.Handled = true; }
            else if (e.Key == Key.Enter && allowEnterCopy) { Copy(); e.Handled = true; }
        };
        paused.Click += (_, _) => { retry.Stop(); Refresh(); };
        var rowMenu = new ContextMenu();
        var copyItem = new MenuItem { Header = "复制" };
        copyItem.Click += (_, _) => Copy();
        var favItem = new MenuItem { Header = "收藏" };
        favItem.Click += (_, _) => { if (list.SelectedItem is Entry e) { e.Favorite = !e.Favorite; ScheduleSave(); Refresh(); } };
        var deleteItem = new MenuItem { Header = "删除" };
        deleteItem.Click += (_, _) => { if (list.SelectedItem is Entry e) { RemoveEntry(e); ScheduleSave(); Refresh(); } };
        rowMenu.Items.Add(copyItem);
        rowMenu.Items.Add(favItem);
        rowMenu.Items.Add(new Separator());
        rowMenu.Items.Add(deleteItem);
        list.ContextMenu = rowMenu;
        list.ContextMenuOpening += (_, e) =>
        {
            if (list.SelectedItem is not Entry entry) { e.Handled = true; return; }
            favItem.Header = entry.Favorite ? "取消收藏" : "收藏";
        };
        list.MouseDoubleClick += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is not ListBoxItem) return;
            if (list.SelectedItem is Entry entry && GetImageBytes(entry) is byte[] png) ShowImagePreview(DecodeImage(png));
            else if (allowDoubleClickCopy) Copy();
        };
        list.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(list, e.OriginalSource as DependencyObject) is ListBoxItem item)
                item.IsSelected = true;
        };
        list.KeyDown += (_, e) => { if (e.Key == Key.Enter && allowEnterCopy) { Copy(); e.Handled = true; } };
        root.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (Keyboard.FocusedElement is TextBox tb && tb.SelectionLength > 0) return;
                Copy();
                e.Handled = true;
            }
        };
        root.Loaded += (_, _) => { if (list.ItemsSource == null) Refresh(); };
        root.Unloaded += (_, _) => list.ItemsSource = null;
        view = root;
        Refresh();
        return view;
    }

    static BitmapSource DecodeImage(byte[] png)
    {
        using var ms = new System.IO.MemoryStream(png);
        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    public FrameworkElement CreateSettingsView()
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "复制行为", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock
        {
            Text = "默认支持右键菜单与 Ctrl+C 复制",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        var enterCheck = new CheckBox
        {
            Content = "允许 Enter 键复制",
            IsChecked = allowEnterCopy,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 6)
        };
        enterCheck.Click += (_, _) =>
        {
            allowEnterCopy = enterCheck.IsChecked == true;
            preferences?.Write("copy.enter", allowEnterCopy ? "true" : "false");
        };
        panel.Children.Add(enterCheck);

        var dblCheck = new CheckBox
        {
            Content = "允许双击文本/文件复制（图片双击始终放大）",
            IsChecked = allowDoubleClickCopy,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14)
        };
        dblCheck.Click += (_, _) =>
        {
            allowDoubleClickCopy = dblCheck.IsChecked == true;
            preferences?.Write("copy.doubleClick", allowDoubleClickCopy ? "true" : "false");
        };
        panel.Children.Add(dblCheck);

        panel.Children.Add(new TextBlock { Text = "历史记录", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        var limitRow = new DockPanel();
        var limitLabel = new TextBlock { Text = "最大保留条数", VerticalAlignment = VerticalAlignment.Center };
        var limits = new[] { 50, 100, 200, 500 };
        var limitCombo = new ComboBox
        {
            Width = 110,
            Padding = new Thickness(8, 4, 8, 4),
            ItemsSource = limits.Select(n => $"{n} 条").ToArray(),
            SelectedIndex = Math.Max(0, Array.IndexOf(limits, maxHistory))
        };
        limitCombo.SelectionChanged += (_, _) =>
        {
            if (limitCombo.SelectedIndex < 0) return;
            maxHistory = limits[limitCombo.SelectedIndex];
            preferences?.Write("history.limit", maxHistory.ToString());
            TrimHistory();
            ScheduleSave();
            Refresh();
        };
        DockPanel.SetDock(limitCombo, Dock.Right);
        limitRow.Children.Add(limitCombo);
        limitRow.Children.Add(limitLabel);
        panel.Children.Add(limitRow);

        var persistCheck = new CheckBox
        {
            Content = "重启后保留历史记录",
            IsChecked = persistHistory,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0)
        };
        persistCheck.Click += (_, _) =>
        {
            persistHistory = persistCheck.IsChecked == true;
            preferences?.Write("history.persist", persistHistory ? "true" : "false");
            if (persistHistory)
            {
                for (int i = 0; i < history.Count; i++)
                    if (history[i].Value is byte[] png) history[i] = StoreImageEntry(history[i], png);
                SaveHistory();
            }
            else
            {
                saveTimer.Stop();
                for (int i = 0; i < history.Count; i++)
                    if (GetImageBytes(history[i]) is byte[] png && history[i].Value is StoredImage)
                        history[i] = history[i] with { Value = png };
                DeleteStorage();
            }
        };
        panel.Children.Add(persistCheck);
        return panel;
    }

    void TrimHistory()
    {
        while (history.Count > maxHistory || history.Sum(item => item.Bytes) > Budget)
        {
            int index = history.FindLastIndex(item => !item.Favorite);
            if (index < 0) break;
            RemoveEntry(history[index]);
        }
    }

    Entry StoreImageEntry(Entry entry, byte[] png)
    {
        Directory.CreateDirectory(imagesDir);
        var name = $"{Guid.NewGuid():N}.png";
        File.WriteAllBytes(Path.Combine(imagesDir, name), png);
        return entry with { Value = new StoredImage(name) };
    }

    byte[]? GetImageBytes(Entry entry)
    {
        if (entry.Value is byte[] png) return png;
        if (entry.Value is StoredImage img)
        {
            var path = Path.Combine(imagesDir, img.FileName);
            if (File.Exists(path)) return File.ReadAllBytes(path);
        }
        return null;
    }

    void RemoveEntry(Entry entry)
    {
        history.Remove(entry);
        if (entry.Value is StoredImage img)
        {
            try { File.Delete(Path.Combine(imagesDir, img.FileName)); }
            catch (IOException) { }
        }
    }

    void ClearAll()
    {
        history.Clear();
        DeleteStorage();
    }

    void DeleteStorage()
    {
        try
        {
            if (File.Exists(historyFile)) File.Delete(historyFile);
            if (Directory.Exists(imagesDir)) Directory.Delete(imagesDir, true);
        }
        catch (IOException) { }
    }

    void ScheduleSave()
    {
        if (!persistHistory) return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    void SaveHistory()
    {
        if (!persistHistory) return;
        try
        {
            Directory.CreateDirectory(storageDir);
            var data = history.Select(e => new PersistedEntry(
                e.Kind,
                e.SearchText,
                e.Recorded,
                e.Source,
                e.Favorite,
                e.Value as string[],
                e.Value is StoredImage img ? img.FileName : null,
                e.Bytes)).ToList();
            File.WriteAllText(historyFile, JsonSerializer.Serialize(data));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    void LoadHistory()
    {
        if (!File.Exists(historyFile)) return;
        try
        {
            var items = JsonSerializer.Deserialize<List<PersistedEntry>>(File.ReadAllText(historyFile));
            if (items == null) return;
            foreach (var item in items)
            {
                Entry? entry = item.Kind switch
                {
                    "文件" when item.Files is { Length: > 0 } => new Entry("文件", item.SearchText, item.Files, item.Bytes)
                    { Recorded = item.Recorded, Source = item.Source, Favorite = item.Favorite },
                    "文本" => new Entry("文本", item.SearchText, item.SearchText, item.Bytes)
                    { Recorded = item.Recorded, Source = item.Source, Favorite = item.Favorite, ColorBrush = TryParseColor(item.SearchText) },
                    "图片" when item.ImageFile != null && File.Exists(Path.Combine(imagesDir, item.ImageFile)) =>
                        new Entry("图片", item.SearchText, new StoredImage(item.ImageFile), item.Bytes)
                        {
                            Recorded = item.Recorded,
                            Source = item.Source,
                            Favorite = item.Favorite,
                            Thumbnail = MakeThumbnail(File.ReadAllBytes(Path.Combine(imagesDir, item.ImageFile)))
                        },
                    _ => null
                };
                if (entry != null) history.Add(entry);
            }
            TrimHistory();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }

    static BitmapSource MakeThumbnail(byte[] png)
    {
        var thumb = new BitmapImage();
        thumb.BeginInit();
        thumb.CacheOption = BitmapCacheOption.OnLoad;
        thumb.DecodePixelHeight = 130;
        thumb.StreamSource = new MemoryStream(png);
        thumb.EndInit();
        thumb.Freeze();
        return thumb;
    }

    void ShowImagePreview(BitmapSource image)
    {
        double maxW = SystemParameters.WorkArea.Width * 0.85;
        double maxH = SystemParameters.WorkArea.Height * 0.85;
        double fit = Math.Min(1.0, Math.Min((maxW - 32) / image.PixelWidth, (maxH - 64) / image.PixelHeight));
        double w = Math.Max(260, Math.Round(image.PixelWidth * fit) + 32);
        double h = Math.Max(220, Math.Round(image.PixelHeight * fit) + 64);

        var scale = new ScaleTransform(1, 1);
        var preview = new Image
        {
            Source = image,
            Stretch = Stretch.Uniform,
            LayoutTransform = scale,
            RenderTransformOrigin = new Point(0.5, 0.5)
        };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);

        var viewer = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            Content = preview,
            Padding = new Thickness(12)
        };

        var hint = new TextBlock
        {
            Text = $"{image.PixelWidth} × {image.PixelHeight}   ·   滚轮缩放   ·   Ctrl+C 复制   ·   Esc 关闭",
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 10)
        };
        DockPanel.SetDock(hint, Dock.Bottom);

        var layout = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(0x11, 0x18, 0x27)) };
        layout.Children.Add(hint);
        layout.Children.Add(viewer);

        var win = new Window
        {
            Title = $"图片预览 ({image.PixelWidth} × {image.PixelHeight})",
            Width = w,
            Height = h,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
            Content = layout
        };
        win.PreviewMouseWheel += (_, e) =>
        {
            double factor = e.Delta > 0 ? 1.15 : 1 / 1.15;
            double next = Math.Clamp(scale.ScaleX * factor, 0.2, 6.0);
            scale.ScaleX = scale.ScaleY = next;
            e.Handled = true;
        };
        win.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { win.Close(); e.Handled = true; }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                try { Clip.SetImage(image); ownSequence = GetClipboardSequenceNumber(); status.Text = "已写入剪贴板，可到目标窗口粘贴。"; }
                catch (ExternalException) { }
                e.Handled = true;
            }
        };
        win.Show();
    }

    void Refresh()
    {
        if (view == null) return;
        var selected = list.SelectedItem;
        var kind = filter.SelectedItem as string;
        var rows = history.Where(e => (kind == "全部" || kind == e.Kind || kind == "收藏" && e.Favorite) &&
            (e.SearchText.Contains(search.Text, StringComparison.OrdinalIgnoreCase) ||
             e.Source.Contains(search.Text, StringComparison.OrdinalIgnoreCase))).ToList();
        var grouped = new System.Windows.Data.ListCollectionView(rows);
        grouped.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(Entry.Day)));
        list.ItemsSource = grouped;
        list.SelectedItem = selected;
        if (list.SelectedIndex < 0 && list.Items.Count > 0) list.SelectedIndex = 0;
        status.Text = paused.IsChecked == true ? "已暂停记录"
            : history.Count == 0 ? "复制文本、图片或文件后，会显示在这里。"
            : list.Items.Count == history.Count ? $"{history.Count} 条"
            : $"{list.Items.Count} / {history.Count} 条";
    }

    void Copy()
    {
        if (list.SelectedItem is not Entry e) return;
        try
        {
            switch (e.Value)
            {
                case string text: Clip.SetText(text); break;
                case byte[] or StoredImage:
                    if (GetImageBytes(e) is byte[] png) Clip.SetImage(DecodeImage(png));
                    break;
                case string[] files:
                    var paths = new StringCollection();
                    paths.AddRange(files);
                    Clip.SetFileDropList(paths);
                    break;
            }
            ownSequence = GetClipboardSequenceNumber();
            status.Text = "已写入剪贴板，可到目标窗口粘贴。";
        }
        catch (ExternalException) { status.Text = "剪贴板正忙，请重试。"; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        retry.Stop();
        if (saveTimer.IsEnabled) { saveTimer.Stop(); SaveHistory(); }
        RemoveClipboardFormatListener(listener.Handle);
        listener.RemoveHook(OnMessage);
        listener.Dispose();
        history.Clear();
        iconCache.Clear();
    }
}
