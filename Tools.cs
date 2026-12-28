using System;
using System.Windows;



namespace FigureTools;

public interface ISelectedTextTool
{
    void SetSelectedText(string text);
}

public interface ITool
{
    string Name { get; }
    FrameworkElement CreateView();
}

sealed class TimestampTool : ITool, ISelectedTextTool
{
    public string Name => "时间戳";
    readonly Lazy<TimestampView> view = new(() => new TimestampView());
    public FrameworkElement CreateView() => view.Value;
    public void SetSelectedText(string text) => view.Value.FillSelection(text);
}

sealed class CalculatorTool(bool addition, Action<bool> remember) : ITool, ISelectedTextTool
{
    public string Name => "日期计算器";
    readonly Lazy<CalculatorView> view = new(() => new CalculatorView(addition, remember));
    public FrameworkElement CreateView() => view.Value;
    public void SetSelectedText(string text) => view.Value.FillSelection(text);
}
