using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace FigureTools;

public partial class CalculatorView : UserControl
{
    readonly UserControl layout = PluginViews.Load("CalculatorView");
    internal RadioButton Diff => (RadioButton)layout.FindName("Diff");
    internal RadioButton Add => (RadioButton)layout.FindName("Add");
    internal StackPanel First => (StackPanel)layout.FindName("First");
    internal StackPanel Second => (StackPanel)layout.FindName("Second");
    internal StackPanel Offsets => (StackPanel)layout.FindName("Offsets");
    internal RadioButton Plus => (RadioButton)layout.FindName("Plus");
    internal RadioButton Minus => (RadioButton)layout.FindName("Minus");
    internal UniformGrid Units => (UniformGrid)layout.FindName("Units");
    internal UniformGrid Presets => (UniformGrid)layout.FindName("Presets");
    internal StackPanel Results => (StackPanel)layout.FindName("Results");
    internal Button ResetButton => (Button)layout.FindName("ResetButton");
    internal Button ClearButton => (Button)layout.FindName("ClearButton");
    internal TextBlock Status => (TextBlock)layout.FindName("Status");

    readonly TextBlock firstLabel = new();
    internal readonly TextBox Start = DateBox();
    internal readonly TextBox End = DateBox();
    internal readonly TextBox[] Parts = new TextBox[7];
    readonly TextBlock[] values = new TextBlock[3];
    readonly TextBlock[] captions = new TextBlock[3];
    readonly Button[] copies = new Button[3];
    readonly Action<bool> remember;
    bool busy;

    internal CalculatorView(bool addition, Action<bool> remember)
    {
        Content = layout;
        Resources = layout.Resources;
        ResetButton.Click += Reset;
        ClearButton.Click += Clear;
        this.remember = remember;
        BuildDate(First,firstLabel,Start);
        BuildDate(Second,new TextBlock {Text="结束时间"},End);
        BuildOffsets();
        BuildResults();
        Add.IsChecked = addition;
        Diff.IsChecked = !addition;
        Add.Checked += ModeChanged;
        Diff.Checked += ModeChanged;
        Plus.Checked += (_,_) => Calculate();
        Minus.Checked += (_,_) => Calculate();
        ResetValues(false);
    }

    static TextBox DateBox() => new() {FontFamily=new FontFamily("Consolas"),FontSize=16,Height=37,
        ToolTip="本地日期时间或 10 / 13 位 Unix 时间戳"};

    Button Small(string text,Action action)
    {
        var b=new Button {Content=text,Style=(Style)Resources["Small"]};
        b.Click+=(_,_)=>action();
        return b;
    }

    void BuildDate(StackPanel host,TextBlock label,TextBox field)
    {
        var bar=new DockPanel {Margin=new Thickness(0,0,0,5)};
        var shortcuts=new StackPanel {Orientation=Orientation.Horizontal};
        DockPanel.SetDock(shortcuts,Dock.Right);
        foreach(string name in new[]{"昨天","现在","明天","本月末"})
        {
            shortcuts.Children.Add(Small(name,()=>{
                var now=DateTime.Now;
                var time=name switch{
                    "昨天"=>now.AddDays(-1),"明天"=>now.AddDays(1),
                    "本月末"=>now.AddDays(DateTime.DaysInMonth(now.Year,now.Month)-now.Day),
                    _=>now
                };
                field.Text=time.ToString(TimeMath.Pattern,CultureInfo.InvariantCulture);
            }));
        }
        bar.Children.Add(shortcuts);
        label.FontWeight=FontWeights.SemiBold;
        label.VerticalAlignment=VerticalAlignment.Center;
        bar.Children.Add(label);
        host.Children.Add(bar);
        var row=new DockPanel();
        var calendar=Small("日历",()=>PickDate(field));
        DockPanel.SetDock(calendar,Dock.Right);
        row.Children.Add(calendar);
        if(field==End)
        {
            var swap=Small("⇅ 交换",Swap);
            DockPanel.SetDock(swap,Dock.Right);
            row.Children.Add(swap);
        }
        row.Children.Add(field);
        host.Children.Add(row);
        field.TextChanged+=(_,_)=>Calculate();
    }

    internal void Swap()=>Update(()=> (Start.Text,End.Text)=(End.Text,Start.Text));

    void PickDate(TextBox field)
    {
        var calendar=BuildCalendar(field);
        var popup=new Popup {PlacementTarget=field,Placement=PlacementMode.Bottom,StaysOpen=false,
            AllowsTransparency=true,Child=calendar};
        calendar.SelectedDatesChanged+=(_,_)=>{
            if(calendar.SelectedDate==null)return;
            popup.IsOpen=false;
            field.Focus();
        };
        calendar.PreviewKeyDown+=(_,e)=>{
            if(e.Key==System.Windows.Input.Key.Escape){popup.IsOpen=false;e.Handled=true;field.Focus();}
        };
        popup.IsOpen=true;
        calendar.Focus();
    }

    internal static System.Windows.Controls.Calendar BuildCalendar(TextBox field)
    {
        var original=DateTime.Today;
        try {original=TimeMath.ReadDate(field.Text).LocalDateTime;}
        catch(Exception ex) when(ex is FormatException or ArgumentException) {}
        var calendar=new System.Windows.Controls.Calendar {SelectedDate=original.Date,DisplayDate=original.Date,
            FirstDayOfWeek=DayOfWeek.Monday,Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN")};
        calendar.SelectedDatesChanged+=(_,_)=>{
            if(calendar.SelectedDate is DateTime selected)
                field.Text=selected.Add(original.TimeOfDay).ToString(TimeMath.Pattern,CultureInfo.InvariantCulture);
        };
        return calendar;
    }

    void BuildOffsets()
    {
        string[] names={"年","月","天","小时","分钟","秒","毫秒"};
        for(int i=0;i<names.Length;i++)
        {
            var column=new StackPanel {Margin=new Thickness(2,0,2,0)};
            column.Children.Add(new TextBlock {Text=names[i],FontSize=12,Foreground=Brushes.SlateGray,
                HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,4)});
            var part=new TextBox {TextAlignment=TextAlignment.Center,Height=34,Padding=new Thickness(2)};
            System.Windows.Automation.AutomationProperties.SetName(part,names[i]);
            part.TextChanged+=(_,_)=>Calculate();
            part.GotKeyboardFocus+=(_,_)=>part.SelectAll();
            column.Children.Add(part);
            Parts[i]=part;
            Units.Children.Add(column);
        }
        foreach(int days in new[]{1,7,15,30,0})
            Presets.Children.Add(Small(days==0?"1 个月":days+" 天",()=>Update(()=>Preset(days))));
    }

    internal void Preset(int days)
    {
        foreach(var part in Parts) part.Text="0";
        Parts[days==0?1:2].Text=days==0?"1":days.ToString();
    }

    void BuildResults()
    {
        for(int i=0;i<3;i++)
        {
            int index=i;
            var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
            var button=Small("复制",()=>Copy(index));
            button.Background=Brushes.White;
            DockPanel.SetDock(button,Dock.Right);
            row.Children.Add(button);
            var label=new TextBlock {Width=68,FontSize=12,Foreground=Brushes.SlateGray,VerticalAlignment=VerticalAlignment.Center};
            var result=new TextBlock {FontWeight=i==0?FontWeights.SemiBold:FontWeights.Normal,
                FontSize=i==0?16:14,Foreground=i==0?Brushes.RoyalBlue:Foreground,
                TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(label);
            row.Children.Add(result);
            Results.Children.Add(row);
            values[i]=result;captions[i]=label;copies[i]=button;
        }
    }

    void ModeChanged(object sender,RoutedEventArgs e)
    {
        Calculate();
        try {remember(Add.IsChecked==true);}
        catch(Exception ex){Error("无法保存模式："+ex.Message);}
    }

    void Update(Action action)
    {
        busy=true;
        try {action();}
        finally {busy=false;Calculate();}
    }

    internal void FillSelection(string text)
    {
        var lines=text.Split(new[]{'\r','\n'},3,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        if(lines.Length==0)return;
        if(lines.Length==1)
        {
            var pair=System.Text.RegularExpressions.Regex.Split(lines[0],@"\s*(?:至|到|～|~|→|,|，|\t|\s+-\s+)\s*", System.Text.RegularExpressions.RegexOptions.NonBacktracking);
            if(pair.Length==2 && pair.All(item => !string.IsNullOrWhiteSpace(item))) lines=pair;
        }
        Update(()=>{
            Start.Text=lines[0];
            if(lines.Length>1){End.Text=lines[1];Diff.IsChecked=true;}
            else Add.IsChecked=true;
        });
    }

    void ResetValues(bool empty)=>Update(()=>{
        var now=DateTimeOffset.Now;
        Start.Text=empty?"":TimeMath.Format(now);
        End.Text=empty?"":TimeMath.Format(now.AddHours(1));
        Plus.IsChecked=true;
        if(empty)foreach(var field in Parts) field.Clear();
        else Preset(1);
    });

    void Reset(object sender,RoutedEventArgs e)=>ResetValues(false);
    void Clear(object sender,RoutedEventArgs e){ResetValues(true);Start.Focus();}

    void Error(string text){Status.Text=text;Status.Foreground=Brushes.Firebrick;}

    void Copy(int i)
    {
        try {Clipboard.SetText(values[i].Text);Status.Foreground=Brushes.Teal;Status.Text=captions[i].Text+"已复制";}
        catch(System.Runtime.InteropServices.ExternalException){Error("剪贴板忙，请重试");}
    }

    internal string Result(int i)=>values[i].Text;
    void Calculate()
    {
        if(busy)return;
        bool add=Add.IsChecked==true;
        ApplyMode(add);
        string[] labels=add?new[]{"结果时间","星期","毫秒戳"}:new[]{"相差","总分钟","总秒数"};
        for(int i=0;i<3;i++){captions[i].Text=labels[i];values[i].Text="—";copies[i].IsEnabled=false;}
        Status.Foreground=Brushes.SlateGray;
        Status.Text="本地时间 · 支持日期和 10 / 13 位时间戳";
        if(string.IsNullOrWhiteSpace(Start.Text)||(!add && string.IsNullOrWhiteSpace(End.Text)))return;
        try
        {
            var start=TimeMath.ReadDate(Start.Text);
            string[] output;
            if(add)
            {
                var result=TimeMath.Shift(start,Parts.Select(p=>p.Text).ToArray(),Minus.IsChecked==true);
                output=new[]{TimeMath.Format(result),result.LocalDateTime.ToString("dddd",CultureInfo.GetCultureInfo("zh-CN")),
                    result.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)};
            }
            else output=TimeMath.Difference(start,TimeMath.ReadDate(End.Text));
            for(int i=0;i<3;i++){values[i].Text=output[i];copies[i].IsEnabled=true;}
        }
        catch(FormatException ex){Error(ex.Message);}
        catch(Exception ex) when(ex is ArgumentException or OverflowException){Error("超出日期或时长范围");}
    }

    void ApplyMode(bool add)
    {
        firstLabel.Text=add?"基准时间":"开始时间";
        Second.Visibility=add?Visibility.Collapsed:Visibility.Visible;
        Offsets.Visibility=add?Visibility.Visible:Visibility.Collapsed;
    }
}


