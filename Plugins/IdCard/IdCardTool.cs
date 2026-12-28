using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FigureTools.Plugins.IdCard;

public sealed class IdCardTool : ITool, IToolInfo
{
    public string Name => "身份证号生成";
    public string Group => "开发";
    public string Keywords => "身份证 身份证号 idcard sfz shenfenzheng 测试数据";
    public string Icon => "证";

    static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x59, 0x69, 0x7E));
    static readonly Brush FieldBackground = new SolidColorBrush(Color.FromRgb(0xF6, 0xF8, 0xFC));
    static readonly Brush FieldBorder = new SolidColorBrush(Color.FromRgb(0xDC, 0xE4, 0xF0));

    readonly Lazy<FrameworkElement> view;
    public IdCardTool() => view = new Lazy<FrameworkElement>(() => BuildView());
    public FrameworkElement CreateView() => view.Value;

    FrameworkElement BuildView()
    {
        var panel = new StackPanel();
        const string idle = "输入条件后点击“生成”，或按 Enter";

        TextBox Field(string text, double width) => new()
        {
            Text = text,
            Width = width,
            Height = 34,
            FontSize = 14,
            Padding = new Thickness(8, 0, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
            Background = FieldBackground,
            BorderBrush = FieldBorder
        };

        Button Action(string title, Action fn)
        {
            var button = new Button { Content = title, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 6, 10, 6) };
            button.Click += (_, _) => fn();
            return button;
        }

        void Header(string label, Button button)
        {
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
            header.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(header);
        }

        StackPanel Group(string label, FrameworkElement control) => new()
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 14, 6),
            Children =
            {
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) },
                control
            }
        };

        var count = Field("1", 60);
        count.ToolTip = $"生成数量，1 至 {IdCardNumber.MaxCount}";
        var sex = new ComboBox
        {
            Width = 84,
            Height = 34,
            FontSize = 14,
            VerticalContentAlignment = VerticalAlignment.Center,
            ItemsSource = new[] { "随机", "男", "女" },
            SelectedIndex = 0
        };
        sex.ToolTip = "第 17 位顺序码的奇偶决定性别";
        var region = Field("", 100);
        region.ToolTip = "6 位行政区划代码，例如 110101。留空时从全国常用地区中随机选择。";
        var start = Field("1960-01-01", 140);
        var end = Field(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), 140);
        start.ToolTip = end.ToolTip = "支持 yyyy-MM-dd、yyyy/MM/dd 或 yyyyMMdd";

        var row1 = new WrapPanel();
        row1.Children.Add(Group("数量", count));
        row1.Children.Add(Group("性别", sex));
        row1.Children.Add(Group("区划代码", region));
        panel.Children.Add(row1);

        var row2 = new WrapPanel();
        row2.Children.Add(Group("出生日期", start));
        var to = new TextBlock { Text = "至", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 6) };
        row2.Children.Add(to);
        row2.Children.Add(Group("", end));
        panel.Children.Add(row2);

        panel.Children.Add(new TextBlock
        {
            Text = "区划代码留空时随机选择；出生日期范围含起止当天，格式 yyyy-MM-dd。",
            FontSize = 12,
            Foreground = Muted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });

        var output = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            Height = 124,
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
            FontSize = 15,
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.NoWrap,
            Padding = new Thickness(8, 6, 8, 6),
            Background = FieldBackground,
            BorderBrush = FieldBorder
        };
        var status = new TextBlock { Foreground = Muted, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, FontSize = 12, Text = idle };
        var copy = Action("复制结果", () =>
        {
            try
            {
                Clipboard.SetText(output.Text);
                status.Foreground = Brushes.Teal;
                status.Text = "结果已复制";
            }
            catch (ExternalException)
            {
                status.Foreground = Brushes.Firebrick;
                status.Text = "剪贴板忙，请重试";
            }
        });
        copy.IsEnabled = false;
        var generate = Action("生成", () => Generate());

        void ResetState()
        {
            if (output.Text.Length > 0) output.Clear();
            status.Foreground = Muted;
            status.Text = idle;
        }

        void Generate()
        {
            status.Foreground = Muted;
            try
            {
                var numbers = IdCardNumber.Generate(region.Text, start.Text, end.Text,
                    (IdCardSex)sex.SelectedIndex, count.Text, DateOnly.FromDateTime(DateTime.Today));
                output.Text = string.Join(Environment.NewLine, numbers);
                status.Foreground = Brushes.Teal;
                status.Text = $"已生成 {numbers.Count} 个号码 · 仅用于测试数据";
            }
            catch (FormatException ex)
            {
                output.Clear();
                status.Foreground = Brushes.Firebrick;
                status.Text = ex.Message;
            }
        }

        Header("生成条件", Action("清空", () =>
        {
            output.Clear();
            status.Foreground = Muted;
            status.Text = idle;
            count.Focus();
        }));
        var actions = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
        actions.Children.Add(generate);
        panel.Children.Add(actions);
        Header("结果", copy);
        panel.Children.Add(output);
        output.TextChanged += (_, _) => copy.IsEnabled = output.Text.Length > 0;
        panel.Children.Add(status);
        panel.Children.Add(new TextBlock
        {
            Text = "号码按 GB 11643 校验位算法随机生成，仅用于测试数据。",
            FontSize = 12,
            Foreground = Muted,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        foreach (var field in new[] { count, region, start, end })
            field.TextChanged += (_, _) => ResetState();
        sex.SelectionChanged += (_, _) => ResetState();
        count.Loaded += (_, _) => { count.Focus(); count.SelectAll(); };

        Generate();
        return panel;
    }
}
