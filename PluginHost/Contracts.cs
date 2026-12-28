using System.Windows;

namespace FigureTools;

public interface IToolInfo
{
    string Group => "插件";
    string Keywords => "";
    string Icon => "◇";
}

public interface IQuickAction
{
    string Name { get; }
    void Execute();
}

public interface ISelectedTextTool
{
    void SetSelectedText(string text);
}

public interface ITool
{
    string Name { get; }
    FrameworkElement CreateView();
}
