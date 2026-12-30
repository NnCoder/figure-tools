using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace FigureTools;

public partial class Toolbox
{
    internal static int CheckPlugins(Application app, string sample, string? replacement)
    {
        var folder = Directory.CreateTempSubdirectory("FigureTools-test-");
        var path = Path.Combine(folder.FullName, "Sample.dll");
        var catalog = new Catalog(Path.Combine(folder.FullName, "test.json"), folder.FullName);
        var ui = new Toolbox(catalog);
        int scans = 0;
        var watcher = new PluginWatcher(folder.FullName, () =>
        {
            scans++;
            if (catalog.ReloadPlugins()) ui.Refresh();
        });
        static void Require(bool ok, string check)
        {
            if (!ok) throw new Exception(check);
        }
        async Task Until(Func<bool> condition, string check)
        {
            for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
            Require(condition(), check);
        }
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                await Until(() => scans > 0, "initial scan");
                var baseline = catalog.Items.Count;
                Require(baseline == 0, "empty plugin directory has no tools");
                File.Copy(sample,path);
                await Until(() => catalog.Items.Count > baseline, "automatic discovery");
                var plugin = catalog.Items.Values.Where(e => e.File == path).OrderByDescending(e => e.Tool is ITool).First();
                var id = plugin.Id;
                var original = plugin.Tool;
                var count = catalog.Items.Count;
                catalog.Pin(id, 3);
                catalog.State.Names[id] = "测试别名";
                var view = original is ITool visual ? ui.CreateToolWindow(id, visual) : null;
                if (view != null) ui.windows.Add(id, view);
                Require(!catalog.ReloadPlugins(), "unchanged plugin");
                File.WriteAllBytes(path, [0,1,2]);
                await Until(() => catalog.PluginErrors.Count > 0, "broken update report");
                Require(catalog.Items[id].Tool == original && (view == null || ui.windows.ContainsKey(id)), "keep last good version");
                File.Copy(sample,path,true);
                await Until(() => catalog.PluginErrors.Count == 0, "recovered");
                if (replacement != null)
                {
                    File.Copy(replacement, path, true);
                    await Until(() => catalog.Items[id].Tool != original, "automatic version update");
                    Require(catalog.Items[id].Tool.GetType().Assembly.GetName().Version != original.GetType().Assembly.GetName().Version,
                        "updated assembly version");
                    Require(ui.windows.Count == 0 && view?.Content == null, "automatic update released view");
                    original = catalog.Items[id].Tool;
                }
                catalog.InstallPlugin(path);
                Require(catalog.Items.Count == count && catalog.Items[id].Tool != original, "same-name reinstall");
                Require(!ui.windows.ContainsKey(id) && view?.Content == null, "window cleanup");
                Require(catalog.State.Pins[3] == id && catalog.Name(id) == "测试别名", "layout preserved");
                File.Delete(path);
                await Until(() => catalog.Items.Count == baseline, "automatic removal");
                Require(catalog.State.Pins[3] == null && !catalog.State.Order.Contains(id), "stale entries");
                catalog.InstallPlugin(sample);
                var installed = catalog.Items[id].File!;
                catalog.DisablePlugin(installed);
                Require(catalog.Items.Count == baseline && File.Exists(installed+".disabled"), "disable");
                var package = Path.Combine(folder.FullName, ".sample");
                Directory.CreateDirectory(package);
                File.Copy(sample, Path.Combine(package, "Example.dll"));
                var active = Path.Combine(folder.FullName, "Example");
                Directory.Move(package, active);
                await Until(() => catalog.Items.Count == count, "folder detection");
                catalog.DisablePlugin(catalog.Items[id].File!);
                Require(catalog.Items.Count == baseline, "folder disable");
                Require(catalog.InstallFolder(Path.GetDirectoryName(Path.GetFullPath(sample))!) == count - baseline, "folder installation");
                catalog.DisablePlugin(catalog.Items[id].File!);
                Console.WriteLine($"Plugin tests passed: {count-baseline} tools, {scans} scans");
                app.Shutdown(0);
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        });
        int result = app.Run();
        watcher.Dispose();
        folder.Delete(true);
        return result;
    }
}



