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

public interface IToolSettings
{
    FrameworkElement CreateSettingsView();
}

// A module may export related tools together. Local IDs remain stable across updates.
public sealed record PluginTool(string Id, string Name, string Category, string Icon, string Keys, object Tool);
public interface IToolPack
{
    System.Collections.Generic.IEnumerable<PluginTool> CreateTools(PluginPreferences preferences);
}

public sealed record PluginPreferences(
    System.Func<string, string?> Read,
    System.Action<string, string> Write,
    string DataDirectory = "");

public interface IInsertTextTool
{
    string GenerateText();
    string OptionsLabel { get; }
    string WindowTitle { get; }
    void ShowFallback(string value);
}

public interface IToolWindowSize
{
    double Width { get; }
    double Height { get; }
    double MinWidth => 480;
}
