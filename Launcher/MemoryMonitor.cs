using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace FigureTools;

readonly record struct MemorySnapshot(
    double WorkingSetMb,
    double PrivateMb,
    double ManagedMb,
    int Gen0,
    int Gen1,
    int Gen2,
    int ToolCount,
    int WindowCount)
{
    public static MemorySnapshot Capture(int toolCount, int windowCount)
    {
        using var process = Process.GetCurrentProcess();
        return new MemorySnapshot(
            process.WorkingSet64 / (1024d * 1024d),
            process.PrivateMemorySize64 / (1024d * 1024d),
            GC.GetTotalMemory(false) / (1024d * 1024d),
            GC.CollectionCount(0),
            GC.CollectionCount(1),
            GC.CollectionCount(2),
            toolCount,
            windowCount);
    }
}

sealed class MemoryMonitorWindow : Window
{
    readonly Func<(int tools, int windows)> counts;
    readonly TextBlock workingSet = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock privateMem = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock managedMem = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock gcCounts = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
    readonly TextBlock loadedInfo = new() { FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public MemoryMonitorWindow(ResourceDictionary resources, Func<(int tools, int windows)> counts)
    {
        this.counts = counts;
        Title = "开发者模式 · 内存监控";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        FontFamily = new FontFamily("Microsoft YaHei UI");
        FontSize = 14;
        Foreground = new SolidColorBrush(Color.FromRgb(0x19, 0x28, 0x40));
        Background = Brushes.White;
        Resources.MergedDictionaries.Add(resources);

        var root = new StackPanel { Margin = new Thickness(18) };
        root.Children.Add(new TextBlock
        {
            Text = "FigureTools 进程内存占用（每秒刷新）",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x59, 0x69, 0x7E)),
            Margin = new Thickness(0, 0, 0, 12)
        });

        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xFA)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 14)
        };
        var rows = new StackPanel();
        void AddRow(string label, TextBlock value, bool last = false)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, last ? 0 : 8) };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(new TextBlock { Text = label, Foreground = new SolidColorBrush(Color.FromRgb(0x52, 0x67, 0x80)) });
            rows.Children.Add(row);
        }
        AddRow("工作集内存 (RAM)", workingSet);
        AddRow("专用内存 (Private)", privateMem);
        AddRow("托管堆 (GC Heap)", managedMem);
        AddRow("GC 次数 (0/1/2)", gcCounts);
        AddRow("工具 / 缓存窗口", loadedInfo, last: true);
        card.Child = rows;
        root.Children.Add(card);

        var buttons = new DockPanel();
        var collect = new Button { Content = "手动触发 GC", Padding = new Thickness(12, 6, 12, 6) };
        collect.Click += (_, _) =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Sample();
        };
        var close = new Button { Content = "关闭", IsCancel = true, Padding = new Thickness(14, 6, 14, 6), Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xFA)) };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        buttons.Children.Add(close);
        buttons.Children.Add(collect);
        root.Children.Add(buttons);

        Content = root;
        timer.Tick += (_, _) => Sample();
        Closed += (_, _) => timer.Stop();
        Sample();
        timer.Start();
    }

    void Sample()
    {
        var (tools, windows) = counts();
        var snap = MemorySnapshot.Capture(tools, windows);
        workingSet.Text = $"{snap.WorkingSetMb:F1} MB";
        privateMem.Text = $"{snap.PrivateMb:F1} MB";
        managedMem.Text = $"{snap.ManagedMb:F1} MB";
        gcCounts.Text = $"{snap.Gen0} / {snap.Gen1} / {snap.Gen2}";
        loadedInfo.Text = $"{snap.ToolCount} / {snap.WindowCount}";
    }
}
