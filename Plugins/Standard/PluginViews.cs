using System.Windows.Controls;
using System.Windows.Markup;

namespace FigureTools;

static class PluginViews
{
    // Read from this plugin version; pack URI assembly lookup can bind to an older version.
    public static UserControl Load(string name)
    {
        using var resource = typeof(PluginViews).Assembly.GetManifestResourceStream(name + ".xaml")
            ?? throw new System.IO.FileNotFoundException(name);
        return (UserControl)XamlReader.Load(resource);
    }
}
