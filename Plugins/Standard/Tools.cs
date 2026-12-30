using System;
using System.Windows;

namespace FigureTools;

sealed record CopyTimestamp(bool Milliseconds) : IQuickAction
{
    public string Name => Milliseconds ? "复制毫秒戳" : "复制秒戳";
    public void Execute()
    {
        var now = DateTimeOffset.Now;
        System.Windows.Clipboard.SetText((Milliseconds ? now.ToUnixTimeMilliseconds() : now.ToUnixTimeSeconds()).ToString());
    }
}

sealed class TimestampTool : ITool, ISelectedTextTool, IToolWindowSize
{
    public double Width => 504;
    public double Height => 426;
    public string Name => "时间戳";
    readonly Lazy<TimestampView> view = new(() => new TimestampView());
    public FrameworkElement CreateView() => view.Value;
    public void SetSelectedText(string text) => view.Value.FillSelection(text);
}

sealed class CalculatorTool(bool addition, Action<bool> remember) : ITool, ISelectedTextTool, IToolWindowSize
{
    public double Width => 550;
    public double Height => 570;
    public double MinWidth => 530;
    public string Name => "日期计算器";
    readonly Lazy<CalculatorView> view = new(() => new CalculatorView(addition, remember));
    public FrameworkElement CreateView() => view.Value;
    public void SetSelectedText(string text) => view.Value.FillSelection(text);
}
