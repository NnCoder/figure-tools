using System;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace FigureTools;

static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--exit-for-uninstall"]) return UninstallExit.Request();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (DiagnosticsRunner.Run(app, args) is int result) return result;
        using var mutex = new Mutex(true, "FigureTools.Desktop", out bool first);
        if (!first) { MessageBox.Show("指尖工具已运行，请使用唤起键或托盘图标。"); return 0; }
        using var exitListener = UninstallExit.Listen(app);
        var catalog = new Catalog();
        var window = new Toolbox(catalog);
        window.ReportStartupIssues();
        using var tray = new TrayMenu(app, window, catalog);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
        using var triggers = new Triggers(source, () => app.Dispatcher.BeginInvoke(window.Toggle));
        var settings = new SettingsService(catalog, triggers);
        window.ApplySettings = next =>
        {
            settings.Apply(next);
            tray.Status(next.Triggers);
            tray.SetDeveloperMode(next.DeveloperMode);
            window.SettingsChanged();
        };
        tray.Status(settings.Register());
        tray.SetDeveloperMode(catalog.State.DeveloperMode);
        if (catalog.State.ShowOnStartup) window.Open();
        return app.Run();
    }
}
