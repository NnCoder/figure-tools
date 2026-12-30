using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace FigureTools;

public partial class TimestampView : UserControl
{
    readonly UserControl layout = PluginViews.Load("TimestampView");
    internal Button FillNowButton => (Button)layout.FindName("FillNowButton");
    internal TextBlock Clock => (TextBlock)layout.FindName("Clock");
    internal RadioButton AutoUnit => (RadioButton)layout.FindName("AutoUnit");
    internal RadioButton Seconds => (RadioButton)layout.FindName("Seconds");
    internal RadioButton Millis => (RadioButton)layout.FindName("Millis");
    internal TextBlock UnitLabel => (TextBlock)layout.FindName("UnitLabel");
    internal Button CopyUnix => (Button)layout.FindName("CopyUnix");
    internal TextBox Unix => (TextBox)layout.FindName("Unix");
    internal RadioButton Local => (RadioButton)layout.FindName("Local");
    internal RadioButton Utc => (RadioButton)layout.FindName("Utc");
    internal TextBlock Offset => (TextBlock)layout.FindName("Offset");
    internal Button CopyDate => (Button)layout.FindName("CopyDate");
    internal TextBox Date => (TextBox)layout.FindName("Date");
    internal Button ClearButton => (Button)layout.FindName("ClearButton");
    internal TextBlock Feedback => (TextBlock)layout.FindName("Feedback");

    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    DateTimeOffset? instant;
    bool updating;
    bool fromUnix = true;
    bool detectedMillis = true;
    bool Milliseconds => AutoUnit.IsChecked == true ? detectedMillis : Millis.IsChecked == true;
    bool Universal => Utc.IsChecked == true;

    public TimestampView()
    {
        Content = layout;
        Resources = layout.Resources;
        FillNowButton.Click += FillNow;
        ClearButton.Click += Clear;
        clock.Tick += (_, _) => Tick();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { Tick(); clock.Start(); }
            else clock.Stop();
        };
        Unix.TextChanged += (_, _) => ConvertInput(true);
        Date.TextChanged += (_, _) => ConvertInput(false);
        AutoUnit.Checked += ChangeUnit;
        Seconds.Checked += ChangeUnit;
        Millis.Checked += ChangeUnit;
        Local.Checked += ChangeZone;
        Utc.Checked += ChangeZone;
        CopyUnix.Click += (_, _) => Copy(Unix);
        CopyDate.Click += (_, _) => Copy(Date);
        Loaded += (_, _) => { var field = fromUnix ? Unix : Date; field.Focus(); field.SelectAll(); };
        Tick();
        SetNow();
    }

    internal void FillSelection(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var field = long.TryParse(text, out _) ? Unix : Date;
        if (field.Text == text) ConvertInput(field == Unix);
        else field.Text = text;
    }

    void Tick() => Clock.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    void SetNow()
    {
        instant = DateTimeOffset.Now;
        fromUnix = true;
        detectedMillis = true;
        Display();
    }

    void FillNow(object sender, RoutedEventArgs e) => SetNow();

    void Clear(object sender, RoutedEventArgs e)
    {
        detectedMillis = true;
        Unix.Clear();
        Date.Clear();
        Unix.Focus();
    }

    void ChangeUnit(object sender, RoutedEventArgs e)
    {
        if (updating) return;
        detectedMillis = true;
        if (instant.HasValue) Display();
        else ConvertInput(fromUnix);
    }

    void ChangeZone(object sender, RoutedEventArgs e)
    {
        if (instant.HasValue) Display();
        else ConvertInput(fromUnix);
    }

    void ConvertInput(bool unix)
    {
        if (updating) return;
        fromUnix = unix;
        string text = (unix ? Unix : Date).Text.Trim();
        if (text.Length == 0)
        {
            detectedMillis = true;
            Invalid("");
            return;
        }
        try
        {
            if (AutoUnit.IsChecked == true)
                detectedMillis = !unix || text.TrimStart('-', '+').Length != 10;
            instant = unix ? TimeMath.FromUnix(text, Milliseconds) : TimeMath.Parse(text, Universal);
            Display(unix ? Unix : Date);
        }
        catch (FormatException ex) { Invalid(ex.Message); }
        catch (ArgumentException) { Invalid("时间超出范围，请检查数值和单位"); }
    }

    void Invalid(string message)
    {
        instant = null;
        updating = true;
        (fromUnix ? Date : Unix).Clear();
        updating = false;
        CopyUnix.IsEnabled = CopyDate.IsEnabled = false;
        UnitLabel.Text = "";
        Offset.Text = "";
        Feedback.Foreground = message == "" ? Brushes.SlateGray : Brushes.Firebrick;
        Feedback.Text = message == "" ? "输入时间戳或日期时间即可换算" : message;
    }

    void Display(TextBox? source = null)
    {
        if (instant is not DateTimeOffset value) return;
        updating = true;
        if (source != Unix)
            Unix.Text = (Milliseconds ? value.ToUnixTimeMilliseconds() : value.ToUnixTimeSeconds()).ToString();
        if (source != Date) Date.Text = TimeMath.Format(value, Universal);
        UnitLabel.Text = Milliseconds ? "毫秒" : "秒";
        Offset.Text = Universal ? "UTC" : "UTC" + value.ToLocalTime().ToString("zzz");
        CopyUnix.IsEnabled = CopyDate.IsEnabled = true;
        updating = false;
        Feedback.Foreground = Brushes.SlateGray;
        Feedback.Text = !Milliseconds && value.Millisecond != 0
            ? "秒值向下取整，切回毫秒可查看完整精度"
            : AutoUnit.IsChecked == true ? "自动换算 · 10 位按秒，其他位数按毫秒" : "已锁定单位 · 编辑任一输入框即可换算";
    }

    void Copy(TextBox field)
    {
        try
        {
            Clipboard.SetText(field.Text.Trim());
            Feedback.Foreground = Brushes.Teal;
            Feedback.Text = field == Unix ? "时间戳已复制" : "日期时间已复制";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Feedback.Foreground = Brushes.Firebrick;
            Feedback.Text = "剪贴板忙，请重试";
        }
    }
}


