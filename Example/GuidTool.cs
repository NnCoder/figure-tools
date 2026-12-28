using System;
using System.Windows;
using System.Windows.Controls;
using FigureTools;

public sealed class GuidTool : ITool, IToolInfo
{
    public string Group => "开发";
    public string Keywords => "uuid 随机标识";
    public string Icon => "#";
    public string Name => "生成 GUID";
    public FrameworkElement CreateView()
    {
        var panel = new StackPanel();
        var output = new TextBox { IsReadOnly = true, Text = Guid.NewGuid().ToString() };
        var button = new Button { Content = "重新生成", Margin = new Thickness(0,12,0,0) };
        button.Click += (_,_) => output.Text = Guid.NewGuid().ToString();
        panel.Children.Add(output);
        panel.Children.Add(button);
        return panel;
    }
}


public sealed class CopyGuid : IQuickAction, IToolInfo
{
    public string Name => "复制 GUID";
    public string Group => "开发";
    public string Icon => "#";
    public void Execute() => Clipboard.SetText(Guid.NewGuid().ToString());
}
