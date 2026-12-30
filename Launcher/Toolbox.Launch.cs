using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FigureTools;

public partial class Toolbox
{
    readonly Dictionary<string, Window> windows = new();
    InputTarget? target;
    int generation;

    string? selection;
    void SetSelection(string? text)
    {
        selection = text;
        SelectionBadge.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        SelectionBadge.Content = text == null ? "" : $"已选 {text.Length} 字符  ×";
    }

    void ReleaseWindow(string id)
    {
        if (!windows.Remove(id, out var old)) return;
        old.Content = null;
        old.Close();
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
            if (tool is IInsertTextTool insertion && !options)
            {
                var text = insertion.GenerateText();
                inserted = destination != null && await destination.InsertText(text);
                if (generation != request || !catalog.Items.TryGetValue(id, out var current) || current.Tool != tool) return;
                if (!inserted) fallback = text;
            }
            if (!inserted && tool is ITool view)
            {
                if (selected == null && State.UseSelection && view is ISelectedTextTool && destination != null)
                {
                    selected = await destination.ReadSelectionByCopyAsync();
                    if (generation != request || !catalog.Items.TryGetValue(id, out var current) || current.Tool != tool) return;
                }
                if (!windows.TryGetValue(id, out var w))
                {
                    w = CreateToolWindow(id, view);
                    windows.Add(id, w);
                }
                if (selected is { Length: > 0 } && view is ISelectedTextTool receiver)
                    receiver.SetSelectedText(selected);
                if (fallback != null) ((IInsertTextTool)tool).ShowFallback(fallback);
                w.Title = tool is IInsertTextTool insertTool ? insertTool.WindowTitle : catalog.Name(id);
                if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                w.Show(); w.Activate();
            }
            else if (tool is IQuickAction action) action.Execute();
            catalog.RecordUse(id, DateTimeOffset.UtcNow);
            Save();
        }
        catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, "工具打开失败"); }
    }

    Window CreateToolWindow(string id, ITool tool)
    {
        var size = tool as IToolWindowSize;
        var w = new Window
        {
            Title = catalog.Name(id),
            Width = size?.Width ?? 504,
            Height = size?.Height ?? 444,
            MinWidth = size?.MinWidth ?? 480,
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
        void Return() { w.Close(); Open(); }
        back.Click += (_, _) => Return();
        bar.Children.Add(pin);
        if (tool is IToolSettings settings)
        {
            var gear = new Button { Content = "设置", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            gear.Click += (_, _) => ShowToolSettings(id, settings, w);
            DockPanel.SetDock(gear, Dock.Right);
            bar.Children.Add(gear);
        }
        bar.Children.Add(back);
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        var content = tool.CreateView();
        var viewer = content is DockPanel ? null : new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(viewer ?? content);
        w.Content = panel;
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) Return(); };
        w.Closed += (_, _) =>
        {
            if (windows.TryGetValue(id, out var cached) && cached == w) windows.Remove(id);
            if (viewer != null) viewer.Content = null;
            else panel.Children.Remove(content);
            w.Content = null;
        };
        return w;
    }

    internal void ShowToolSettings(string id, IToolSettings settings, Window? owner = null)
    {
        var host = owner ?? library ?? this;
        var dialog = new Window
        {
            Title = $"{catalog.Name(id)} - 设置",
            Width = 390,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = host.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            Topmost = host.Topmost,
            FontFamily = FontFamily,
            FontSize = 14,
            Foreground = Foreground,
            Background = Brushes.White
        };
        if (host.IsVisible) dialog.Owner = host;
        dialog.Resources.MergedDictionaries.Add(Resources);
        var layout = new StackPanel { Margin = new Thickness(18) };
        layout.Children.Add(settings.CreateSettingsView());
        var close = new Button { Content = "完成", IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(16, 6, 16, 6) };
        close.Click += (_, _) => dialog.Close();
        layout.Children.Add(close);
        dialog.Content = layout;
        dialog.ShowDialog();
    }
}
