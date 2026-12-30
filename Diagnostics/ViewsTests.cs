using System;
using System.Windows.Input;
using System.Windows.Interop;

namespace FigureTools;

public partial class Toolbox
{
    sealed class Sample : IQuickAction
    {
        public string Name => "示例";
        public void Execute() { }
    }

    internal static int CheckViews()
    {
        static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var catalog = new Catalog(path);
            Check(catalog.Errors.Count == 0, string.Join(", ", catalog.Errors));
            Check(catalog.State.Current == "开发" && catalog.Find("").Count >= 10, "development group");
            var diagnostics = catalog.Items["stamp"].Tool.GetType().Assembly.GetType("FigureTools.StandardChecks", true)!;
            void CheckPlugin(string method, params object[] args) => diagnostics.GetMethod(method)!.Invoke(null, args);
            CheckPlugin("CheckTools", (Func<string,object>)(id => catalog.Items[id].Tool));
            System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new Layout
            {
                Groups = new() { "时间", "开发", "个人" },
                Current = "时间",
                Locations = new() { ["copy-s"] = "时间", ["calc"] = "个人" }
            }));
            var migrated = new Catalog(path);
            Check(migrated.State.Groups[0] == "开发" && !migrated.State.Groups.Contains("时间") &&
                migrated.Group("copy-s") == "开发" && migrated.Group("calc") == "个人", "migration");
            var manualOrder = migrated.Find("");
            var now = DateTimeOffset.UtcNow;
            migrated.RecordUse("url", now.AddDays(-8));
            migrated.RecordUse("url", now.AddDays(-8));
            migrated.RecordUse("json", now);
            migrated.RefreshUsageScores(now);
            Check(migrated.Find("")[0] == "json", "recent use outweighs older uses");
            migrated.RecordUse("url", now);
            Check(migrated.Find("")[0] == "json", "ranking stable until next open");
            migrated.Save();
            var reopened = new Catalog(path);
            reopened.RefreshUsageScores(now);
            Check(reopened.Find("")[0] == "url", "frequency survives restart");
            reopened.RefreshUsageScores(now.AddDays(31));
            Check(System.Linq.Enumerable.SequenceEqual(reopened.Find(""), manualOrder), "expired history restores manual order");
            var ui = new Toolbox(catalog);
            ui.Measure(new System.Windows.Size(ui.Width, ui.Height));
            ui.Arrange(new System.Windows.Rect(0, 0, ui.Width, ui.Height));
            Check(ui.Tiles.Children.Count == 8 && ui.Pins.Children.Count == 4, "default panel");
            static void Preview(System.Windows.Window w, string id)
            {
                if (Environment.GetEnvironmentVariable("FIGURE_PREVIEW") is string pathToPreview && id is "stamp" or "calc" or "addition" or "json" or "settings" or "behavior")
                {
                    var root = (System.Windows.FrameworkElement)w.Content;
                    w.Content = null;
                    var frame = new System.Windows.Controls.Border { Background = System.Windows.Media.Brushes.White, Child = root, Resources = w.Resources };
                    frame.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, w.FontFamily);
                    frame.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, w.FontSize);
                    var size = new System.Windows.Size(w.Width - 16, double.PositiveInfinity);
                    frame.Measure(size);
                    size.Height = Math.Ceiling(frame.DesiredSize.Height);
                    frame.Arrange(new System.Windows.Rect(size));
                    frame.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(frame);
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using var file = System.IO.File.Create(pathToPreview + "." + id + ".png");
                    encoder.Save(file);
                }
            }
            var options = new TriggerOptions(TriggerButton.Back, ModifierKeys.Control | ModifierKeys.Alt, Key.T);
            Check(options.Valid && !new TriggerOptions(TriggerButton.Middle, ModifierKeys.None, Key.A).Valid, "key validation");
            var dialog = new SettingsWindow(new AppSettings(options), _ => { });
            Check(dialog.Selection == new AppSettings(options), "settings defaults");
            dialog.PanelTab.IsChecked = true;
            dialog.ShowRecent.IsChecked = false;
            dialog.WheelPaging.IsChecked = false;
            dialog.ShowOnStartup.IsChecked = false;
            dialog.HotkeysTab.IsChecked = true;
            Check(dialog.Selection == new AppSettings(options,true,true,false,false,false), "settings tab retention");
            var panelDialog = new SettingsWindow(dialog.Selection, _ => { });
            panelDialog.PanelTab.IsChecked = true;
            panelDialog.StartAtLogin.IsChecked = true;
            Check(panelDialog.Selection.StartAtLogin, "startup setting");
            panelDialog.UseSelection.IsChecked = false;
            Check(!panelDialog.Selection.UseSelection && dialog.Selection.UseSelection, "selection preference");
            panelDialog.UseSelection.IsChecked = true;
            Preview(panelDialog,"behavior");
            Preview(dialog, "settings");
            CheckPlugin("CheckArithmetic", (Action<ITool>)(tool => Preview(ui.CreateToolWindow("calc",tool),"addition")));
            foreach (var entry in catalog.Items.Values)
            {
                if (entry.Tool is not ITool tool) continue;
                var w = ui.CreateToolWindow(entry.Id, tool);
                Preview(w, entry.Id);
                CheckPlugin("CheckView", entry.Id, tool, (Func<object>)(() => new Catalog(path).Items["calc"].Tool));
                w.Measure(new System.Windows.Size(w.Width, w.Height));
                w.Arrange(new System.Windows.Rect(0, 0, w.Width, w.Height));
            }
            if (Environment.GetEnvironmentVariable("FIGURE_PREVIEW") is string image)
            {
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(404, (int)ui.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                var surface = (System.Windows.FrameworkElement)ui.Content;
                surface.Resources = ui.Resources;
                ui.Content = null;
                surface.Measure(new System.Windows.Size(404, (int)ui.Height));
                surface.Arrange(new System.Windows.Rect(0, 0, 404, (int)ui.Height));
                surface.UpdateLayout();
                bmp.Render(surface);
                ui.Content = surface;
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var output = System.IO.File.Create(image);
                png.Save(output);
            }
            int count = catalog.Items.Count;
            for (int i = 0; i < 19; i++) catalog.Add(new Entry("test" + i, "文本工具" + i, "文本", "T", "", new Sample()));
            ui.SelectGroup("文本");
            ui.Turn(1); Check(ui.cursor == 8 && ui.Tiles.Children.Count == 8, "page 2");
            ui.Turn(1); Check(ui.cursor == 16 && ui.Tiles.Children.Count == 3, "page 3");
            ui.Turn(1); Check(ui.State.Current == "开发", "next group");
            ui.Turn(-1); Check(ui.State.Current == "文本" && ui.cursor == 16, "previous group");
            ui.Search.Text = "sjc"; Check(ui.matches.Contains("stamp"), "alias");
            ui.Search.Text = "wbgj"; Check(ui.matches.Count == 19, "initials");
            catalog.Move("calc", "自定义");
            catalog.State.Groups.Add("自定义");
            catalog.Pin("stamp", 3);
            catalog.State.Hidden.Add("calc");
            Check(catalog.Find("sjjsq").Count == 0 && catalog.Find("sjjsq", true).Count == 1, "hidden");
            catalog.State.HidePanelOutside = false;
            catalog.State.CloseLibraryOutside = true;
            catalog.State.Settings = dialog.Selection with { HidePanelOutside = false };
            catalog.Save();
            var loaded = new Catalog(path);
            Check(!loaded.State.HidePanelOutside && loaded.State.CloseLibraryOutside, "outside behavior");
            Check(loaded.State.Settings == catalog.State.Settings, "settings persistence");
            Check(loaded.State.Triggers == options, "saved triggers");
            Check(loaded.Group("calc") == "自定义" && loaded.State.Pins[0] == null && loaded.State.Pins[3] == "stamp", "saved layout");
            return count;
        }
        finally { System.IO.File.Delete(path); }
    }
}
