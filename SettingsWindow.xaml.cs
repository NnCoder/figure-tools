using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FigureTools;

public partial class SettingsWindow : Window
{
    readonly Action<AppSettings> apply;
    TriggerOptions choice;
    bool invalid;

    internal SettingsWindow(AppSettings layout, Action<AppSettings> apply)
    {
        this.apply = apply;
        choice = layout.Triggers;
        InitializeComponent();
        HotkeysTab.Checked += (_, _) => SwitchPage(false);
        PanelTab.Checked += (_, _) => SwitchPage(true);
        LoadOptions(layout);
        MouseChoice.ItemsSource = TriggerOptions.Names;
        MouseChoice.SelectedIndex = (int)choice.Mouse;
        MouseChoice.SelectionChanged += (_, _) =>
        {
            choice = choice with { Mouse = (TriggerButton)MouseChoice.SelectedIndex };
            if (!invalid) Update();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Update();
    }

    void SwitchPage(bool panel)
    {
        PanelPage.Visibility = panel ? Visibility.Visible : Visibility.Collapsed;
        HotkeysPage.Visibility = panel ? Visibility.Collapsed : Visibility.Visible;
        if (!invalid) Update();
    }

    void LoadOptions(AppSettings settings)
    {
        HidePanel.IsChecked = settings.HidePanelOutside;
        CloseLibrary.IsChecked = settings.CloseLibraryOutside;
        UseSelection.IsChecked = settings.UseSelection;
        StartAtLogin.IsChecked = settings.StartAtLogin;
        ShowOnStartup.IsChecked = settings.ShowOnStartup;
        WheelPaging.IsChecked = settings.WheelPaging;
        ShowRecent.IsChecked = settings.ShowRecent;
        DeveloperMode.IsChecked = settings.DeveloperMode;
    }

    internal AppSettings Selection => new(choice, HidePanel.IsChecked == true, CloseLibrary.IsChecked == true,
        ShowOnStartup.IsChecked == true, WheelPaging.IsChecked == true, ShowRecent.IsChecked == true, StartAtLogin.IsChecked == true, UseSelection.IsChecked == true, DeveloperMode.IsChecked == true);

    void Update()
    {
        invalid = false;
        Capture.Text = choice.Key == Key.None ? "点击后按下快捷键" : choice.Shortcut;
        Capture.Foreground = choice.Key == Key.None ? Brushes.SlateGray : Brushes.MidnightBlue;
        Notice.Foreground = Brushes.SteelBlue;
        Notice.Text = PanelTab.IsChecked == true ? "关闭“程序启动时显示面板”可让程序启动后仅在托盘运行。" :
            choice.Mouse == TriggerButton.None && choice.Key == Key.None ?
            "已关闭全局唤起，仍可左击托盘图标打开。" : "保存后生效 · " + choice.Summary;
    }

    void Error(string message)
    {
        Notice.Foreground = Brushes.Firebrick;
        Notice.Text = message;
    }

    void Record(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Tab or Key.Escape || (key == Key.F4 && Keyboard.Modifiers == ModifierKeys.Alt)) return;
        e.Handled = true;
        if (e.IsRepeat || key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key is Key.Delete or Key.Back) { ClearKey(sender, e); return; }
        var next = choice with { Modifiers = Keyboard.Modifiers, Key = key };
        if (!next.Valid)
        {
            invalid = true;
            Error("请使用 Ctrl、Alt 或 Win 搭配字母、数字或空格，或按 F1 至 F11。");
            return;
        }
        choice = next;
        Update();
    }

    void ClearKey(object sender, RoutedEventArgs e)
    {
        choice = choice with { Modifiers = ModifierKeys.None, Key = Key.None };
        Update();
    }
    void Reset(object sender, RoutedEventArgs e)
    {
        choice = new();
        LoadOptions(new AppSettings(choice));
        MouseChoice.SelectedIndex = (int)choice.Mouse;
        Update();
    }
    void Cancel(object sender, RoutedEventArgs e) => Close();
    void Save(object sender, RoutedEventArgs e)
    {
        if (invalid) { HotkeysTab.IsChecked = true; Capture.Focus(); return; }
        try { apply(Selection); Close(); }
        catch (Exception ex) { if (ex is InvalidOperationException) HotkeysTab.IsChecked = true; Error(ex.Message); }
    }
}





