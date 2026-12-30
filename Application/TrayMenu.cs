using System;
using System.Windows;

using Forms = System.Windows.Forms;

namespace FigureTools;

sealed class TrayMenu : IDisposable
{
    readonly Forms.ContextMenuStrip menu;
    readonly System.IO.Stream iconStream;
    readonly System.Drawing.Icon trayIcon;
    readonly Forms.NotifyIcon tray;
    readonly Forms.ToolStripMenuItem monitorItem;
    readonly PluginWatcher? watcher;

    public TrayMenu(Application app, Toolbox window, Catalog catalog)
    {
        menu = new Forms.ContextMenuStrip();
        iconStream = Application.GetResourceStream(new Uri("pack://application:,,,/FigureTools;component/Assets/FigureTools.ico")).Stream;
        trayIcon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize);
        tray = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Text = "指尖工具",
            ContextMenuStrip = menu,
            Visible = true
        };

        try
        {
            watcher = new PluginWatcher(catalog.PluginFolder, () =>
            {
                bool changed = catalog.ReloadPlugins();
                if (changed) window.Changed();
                if (catalog.PluginErrors.Count != 0)
                    tray.ShowBalloonTip(4000, "插件加载异常", catalog.PluginErrors[0], Forms.ToolTipIcon.Warning);
                else if (changed)
                    tray.ShowBalloonTip(2000, "插件已更新", $"工具库现有 {catalog.Items.Count} 项工具。", Forms.ToolTipIcon.Info);
            });
        }
        catch (Exception ex) { MessageBox.Show("无法自动监听插件目录，请在工具库手动刷新。"+ex.Message); }
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.Open(); };
        menu.Items.Add("打开指尖工具", null, (_, _) => window.Open());
        menu.Items.Add("工具库", null, (_, _) => window.Library());
        monitorItem = new Forms.ToolStripMenuItem("内存监控", null, (_, _) => window.ShowMemoryMonitor())
        {
            Visible = catalog.State.DeveloperMode
        };
        menu.Items.Add(monitorItem);
        menu.Items.Add("设置", null, (_, _) => window.Configure());
        menu.Items.Add("退出", null, (_, _) => app.Shutdown());
    }

    public void SetDeveloperMode(bool enabled) => monitorItem.Visible = enabled;

    public void Status(TriggerOptions options) => tray.Text = "指尖工具 · " + options.Summary;

    public void Dispose()
    {
        watcher?.Dispose();
        tray.Dispose();
        trayIcon.Dispose();
        iconStream.Dispose();
        menu.Dispose();
    }
}
