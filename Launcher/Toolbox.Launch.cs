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
}
