using System.Windows.Input;
using System.Windows.Interop;
using System;
namespace FigureTools;

static class SelfTest
{
    public static int CheckStartup()
    {
        try
        {
            var folder = System.IO.Directory.CreateTempSubdirectory("FigureTools-");
            var startup = new LoginStartup(folder.FullName);
            startup.Apply(true, () => { });
            if (!startup.Enabled) throw new Exception("Shortcut missing");
            try { startup.Apply(false, () => throw new System.IO.IOException("test")); }
            catch (System.IO.IOException) { }
            if (!startup.Enabled) throw new Exception("Rollback failed");
            startup.Apply(false, () => { });
            if (startup.Enabled) throw new Exception("Shortcut still present");
            folder.Delete();
            Console.WriteLine("Temporary login shortcut create, rollback and removal passed");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    public static void CheckHotkeys()
    {
        using var first = new HwndSource(new HwndSourceParameters("FigureTools.Check1") { ParentWindow = new IntPtr(-3) });
        using var second = new HwndSource(new HwndSourceParameters("FigureTools.Check2") { ParentWindow = new IntPtr(-3) });
        using var a = new Triggers(first, () => { });
        using var b = new Triggers(second, () => { });
        var key = new TriggerOptions(TriggerButton.None, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F9);
        var other = key with { Key = Key.F10 };
        a.Apply(key, () => { });
        b.Apply(other, () => { });
        void ExpectConflict(Triggers target, TriggerOptions value)
        {
            try { target.Apply(value, () => { }); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected registration conflict");
        }
        ExpectConflict(a, other);
        ExpectConflict(b, key);
        b.Apply(new(TriggerButton.None), () => { });
        try { a.Apply(other, () => throw new System.IO.IOException()); }
        catch (System.IO.IOException) { }
        b.Apply(other, () => { });
        ExpectConflict(b, key);
        a.Apply(new(TriggerButton.None), () => { });
        b.Apply(key, () => { });
    }

    public static int Run()
    {
        try
        {
            void Check(bool ok) { if (!ok) throw new Exception("Check failed"); }
            var start = TimeMath.Parse("1970-01-01", true);
            Check(start.ToUnixTimeMilliseconds() == 0);
            Check(TimeMath.Format(TimeMath.FromUnix("-1", true), true) == "1969-12-31 23:59:59.999");
            Check(TimeMath.FromUnix("1700000000", false) == TimeMath.FromUnix("1700000000000", true));
            Check(TimeMath.Shift(start, new[]{"0","0","0","1.5","0","0","0"},true) == start.AddMinutes(-90));
            Check(TimeMath.Difference(start, start.AddMilliseconds(-1))[2] == "-0.001");
            Check(TimeMath.Shift(TimeMath.Parse("2024-02-28", true),new[]{"0","0","1","0","0","0","0"},false).Day == 29);
            try { TimeMath.Parse("2025-02-29"); return 2; } catch (FormatException) { }
            try { TimeMath.FromUnix("abc", false); return 3; } catch (FormatException) { }
            var view = new TimestampView();
            view.Utc.IsChecked = true;
            view.Unix.Text = "1700000000";
            Check(view.UnitLabel.Text == "秒" && view.Date.Text == "2023-11-14 22:13:20.000");
            view.Unix.Text = "1700000000123";
            Check(view.UnitLabel.Text == "毫秒" && view.Date.Text.EndsWith(".123"));
            view.Seconds.IsChecked = true;
            Check(view.Unix.Text == "1700000000");
            view.Local.IsChecked = true;
            view.Utc.IsChecked = true;
            view.Millis.IsChecked = true;
            Check(view.Unix.Text == "1700000000123");
            view.Unix.Text = "1700000000";
            Check(view.Date.Text == "1970-01-20 16:13:20.000");
            view.Date.Text = "1970-01-01";
            Check(view.Unix.Text == "0");
            view.Date.Text = "2025-02-29";
            Check(view.Unix.Text == "" && !view.CopyUnix.IsEnabled);
            view.Unix.Text = "-1";
            Check(view.Date.Text == "1969-12-31 23:59:59.999");
            view.Unix.Clear();
            Check(view.Date.Text == "" && !view.CopyDate.IsEnabled);
            var count = Toolbox.CheckViews();
            Console.WriteLine($"Time and UI tests passed, {count} tools");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}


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
            string Run(string id, string value, int mode = 0) => ((DeveloperTool)catalog.Items[id].Tool).Run(value, mode);
            Check(Run("json", Run("json", "[1,2]"), 1) == "[1,2]", "json");
            foreach (var id in new[] { "url", "base64" })
                Check(Run(id, Run(id, "中文 + %/😊"), 1) == "中文 + %/😊", id);
            Check(Guid.TryParse(Run("uuid", "1"), out _), "uuid");
            Check(Run("hash", "abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "hash");
            Check(Run("radix", "FF", 1).Contains("DEC   255"), "hex");
            System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new Layout
            {
                Groups = new() { "时间", "开发", "个人" },
                Current = "时间",
                Locations = new() { ["copy-s"] = "时间", ["calc"] = "个人" }
            }));
            var migrated = new Catalog(path);
            Check(migrated.State.Groups[0] == "开发" && !migrated.State.Groups.Contains("时间") &&
                migrated.Group("copy-s") == "开发" && migrated.Group("calc") == "个人", "migration");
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
            var arithmetic=new CalculatorTool(true,_=>{});
            var arithmeticView=(CalculatorView)arithmetic.CreateView();
            arithmeticView.FillSelection("2024-01-31 12:30:00.123");
            arithmeticView.Preset(0);
            Check(arithmeticView.Result(0)=="2024-02-29 12:30:00.123","leap month");
            Preview(ui.CreateToolWindow("calc",arithmetic),"addition");
            foreach (var entry in catalog.Items.Values)
            {
                if (entry.Tool is not ITool tool) continue;
                var w = ui.CreateToolWindow(entry.Id, tool);
                Preview(w, entry.Id);
                if (tool is DeveloperTool developer && entry.Id != "uuid")
                {
                    developer.SetSelectedText("  选中 + abc  ");
                    Check(developer.SelectionInput?.Text == "  选中 + abc  ", "developer selection");
                }
                if (tool is CalculatorTool calculator)
                {
                    var calc = (CalculatorView)calculator.CreateView();
                    calculator.SetSelectedText("2026-12-16 09:00:00 至 2026-12-16 18:30:00");
                    Check(calc.Diff.IsChecked == true && calc.Result(0) == "9 小时 30 分钟" &&
                        calc.Result(1) == "570" && calc.Result(2) == "34200", "date range");
                    calc.Swap();
                    Check(calc.Result(2) == "-34200", "swap");
                    calculator.SetSelectedText("1700000000\n1700000000123");
                    Check(calc.Result(2) == "0.123", "mixed timestamp precision");
                    calculator.SetSelectedText("2024-02-29 12:30:00.125");
                    Check(calc.Add.IsChecked == true, "single date mode");
                    calc.Parts[0].Text = "1";
                    calc.Parts[2].Text = "0";
                    Check(calc.Result(0) == "2025-02-28 12:30:00.125", "year rounding");
                    calc.Preset(7);
                    calc.Minus.IsChecked = true;
                    calc.Parts[3].Text = "1.5";
                    Check(calc.Result(0) == "2024-02-22 11:00:00.125","compound duration");
                    var picker = CalculatorView.BuildCalendar(calc.Start);
                    picker.SelectedDate = new DateTime(2024, 3, 1);
                    Check(calc.Start.Text == "2024-03-01 12:30:00.125","calendar preserves time");
                    calc.Parts[1].Text = "0.5";
                    Check(calc.Result(0) == "—","invalid month");
                    calc.Preset(1);
                    calc.Start.Text = "2025-02-29";
                    Check(calc.Result(2) == "—","invalid date clears results");
                    var saved = new Catalog(path);
                    Check(((CalculatorView)((CalculatorTool)saved.Items["calc"].Tool).CreateView()).Add.IsChecked == true,
                        "remember calculator mode");
                }
                if (tool is TimestampTool stamp)
                {
                    var view = (TimestampView)stamp.CreateView();
                    stamp.SetSelectedText(" 1700000000 ");
                    Check(view.Unix.Text == "1700000000" && view.CopyDate.IsEnabled, "selected timestamp");
                    stamp.SetSelectedText("2026-01-01");
                    Check(view.Date.Text == "2026-01-01" && view.CopyUnix.IsEnabled, "selected date");
                }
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







public partial class Toolbox
{
    internal static int CheckInsert(System.Windows.Application app)
    {
        var input = new System.Windows.Controls.TextBox { FontSize = 18, Margin = new System.Windows.Thickness(16) };
        var host = new System.Windows.Window { Topmost = true, WindowStartupLocation = System.Windows.WindowStartupLocation.CenterScreen, Title = "指尖工具 · UUID 输入测试", Width = 560, Height = 120, Content = input };
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".json");
        host.ContentRendered += async (_, _) =>
        {
            try
            {
                var ui = new Toolbox(new Catalog(path));
                var hwnd = new WindowInteropHelper(host).Handle;
                await System.Threading.Tasks.Task.Delay(900);
                host.Activate();
                Console.WriteLine(InputTarget.Diagnostic(hwnd));
                foreach (bool enabled in new[] { true, false })
                {
                    ui.State.CloseLibraryOutside = enabled;
                    ui.State.HidePanelOutside = enabled;
                    ui.Open();
                    await System.Threading.Tasks.Task.Delay(130);
                    if (!ui.IsActive) throw new Exception("Panel activation failed");
                    host.Activate();
                    await System.Threading.Tasks.Task.Delay(160);
                    if (ui.IsVisible == enabled) throw new Exception("Panel dismissal failed");
                    ui.Library();
                    await System.Threading.Tasks.Task.Delay(130);
                    if (ui.library?.IsActive != true) throw new Exception("Library activation failed");
                    host.Activate();
                    await System.Threading.Tasks.Task.Delay(160);
                    if ((ui.library != null) == enabled) throw new Exception("Library dismissal failed");
                    ui.library?.Close();
                }
                Console.WriteLine("Panel and library auto-dismiss on/off passed");

                foreach (bool replace in new[] { false, true })
                {
                    host.Activate();
                    input.Focus();
                    input.Text = replace ? "[old]" : "[]";
                    input.Select(1, replace ? 3 : 0);
                    for (int i = 0; i < 50 && (!input.IsKeyboardFocused || InputTarget.Capture()?.Window != hwnd); i++) await System.Threading.Tasks.Task.Delay(100);
                    await System.Threading.Tasks.Task.Delay(100);
                    if (!input.IsKeyboardFocused || InputTarget.Capture()?.Window != hwnd) throw new Exception($"Test field not active. Keyboard={input.IsKeyboardFocused}, active={host.IsActive}, hwnd match={InputTarget.Capture()?.Window == hwnd} {InputTarget.Diagnostic(hwnd)}");
                    ui.Open();
                    await System.Threading.Tasks.Task.Delay(160);
                    if (ui.target?.Window != hwnd || !ui.IsActive) throw new Exception($"Capture failed target={ui.target?.Window==hwnd} active={ui.IsActive} visible={ui.IsVisible}");
                    ui.Launch("uuid");
                    for (int i = 0; i < 30 && input.Text.Length < 38; i++) await System.Threading.Tasks.Task.Delay(60);
                    if (input.Text.Length != 38 || input.Text[0] != '[' || input.Text[^1] != ']' ||
                        !Guid.TryParseExact(input.Text[1..^1], "D", out _)) throw new Exception("Insertion failed");
                }
                input.IsReadOnly = true;
                var target = InputTarget.Capture();
                if (target?.Window != hwnd || await target.InsertUuid(Guid.NewGuid())) throw new Exception("Read-only protection failed");
                Console.WriteLine("UUID caret, selection and read-only tests passed");
                app.Shutdown(0);
            }
            catch (Exception e) { Console.Error.WriteLine(e); app.Shutdown(1); }
            finally { System.IO.File.Delete(path); }
        };
        return app.Run(host);
    }
}






public partial class Toolbox
{
    internal static int CheckDismiss(System.Windows.Application app)
    {
        var host = new System.Windows.Window { Title = "外部点击测试", Width = 220, Height = 120,
            Topmost = true, Left = 40, Top = 60 };
        var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        timeout.Tick += (_,_) => { Console.Error.WriteLine("Desktop test timed out"); app.Shutdown(2); };
        timeout.Start();
        host.Loaded += async (_, _) =>
        {
            try
            {
                Console.WriteLine("Testing inactive panel");
                await System.Threading.Tasks.Task.Delay(100);
                var ui = new Toolbox(new Catalog(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid()+".json")));
                var probe = new System.Windows.Window { Title = "不激活的面板", Width = 220, Height = 120,
                    Left = 300, Top = 60, Topmost = true, ShowActivated = false };
                bool enabled = true;
                var press = ui.WatchOutside(probe, () => enabled, probe.Hide);
                static System.Drawing.Point Inside(System.Windows.Window w)
                {
                    var p = w.PointToScreen(new System.Windows.Point(40, 40));
                    return new System.Drawing.Point((int)p.X, (int)p.Y);
                }
                async System.Threading.Tasks.Task Check(bool visible, string name)
                {
                    await System.Threading.Tasks.Task.Delay(90);
                    if (probe.IsVisible != visible) throw new Exception(name);
                }
                await System.Threading.Tasks.Task.Delay(500);
                probe.Show();
                await Check(true,"show");
                if (probe.IsActive) throw new Exception("Expected an inactive panel");
                var inside = Inside(probe);
                var outside = Inside(host);
                press(inside);
                await Check(true,"inside");
                enabled = false;
                press(outside);
                await Check(true,"disabled");
                enabled = true;
                press(outside);
                await Check(false,"outside without deactivation");
                probe.Show();
                press(outside);
                probe.Hide();
                probe.Show();
                await Check(true,"stale event");
                Console.WriteLine("Inactive panel passed");
                probe.Close();
                foreach (bool on in new[]{ true, false })
                {
                    ui.State.CloseLibraryOutside = on;
                    ui.State.HidePanelOutside = on;
                    ui.Open();
                    await System.Threading.Tasks.Task.Delay(180);
                    if (!ui.IsActive) throw new Exception("Panel activation failed");
                    host.Activate();
                    await System.Threading.Tasks.Task.Delay(180);
                    if (ui.IsVisible == on) throw new Exception("Panel dismissal failed");
                    ui.Library();
                    await System.Threading.Tasks.Task.Delay(180);
                    if (ui.library?.IsActive != true) throw new Exception("Library activation failed");
                    host.Activate();
                    await System.Threading.Tasks.Task.Delay(180);
                    if ((ui.library != null) == on) throw new Exception("Library dismissal failed");
                    ui.library?.Close();
                }
                Console.WriteLine("Inactive panel: inside, outside, disabled, reopen passed. Panel and library deactivation on/off passed.");
                app.Shutdown(0);
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(1); }
        };
        return app.Run(host);
    }
}




public partial class Toolbox
{
    internal static int CheckSelection(System.Windows.Application app)
    {
        var field=new System.Windows.Controls.TextBox {Text="前面[选中文本 + abc]后面"};
        var host=new System.Windows.Window {Title="指尖工具 · 选区测试",Width=370,Height=100,Topmost=true,Content=field};
        var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid()+".json");
        var timeout=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(15)};
        timeout.Tick+=(_,_)=>app.Shutdown(2);
        timeout.Start();
        host.Loaded+=async (_,_)=>{
            try
            {
                await System.Threading.Tasks.Task.Delay(700);
                var ui=new Toolbox(new Catalog(path));
                async System.Threading.Tasks.Task Select(int count)
                {
                    host.Activate();
                    field.Focus();
                    field.Select(3,count);
                    await System.Threading.Tasks.Task.Delay(140);
                    if(!field.IsKeyboardFocused || InputTarget.Capture()?.Window!=new WindowInteropHelper(host).Handle)
                        throw new Exception("Test window not focused");
                    await ui.OpenFromTrigger();
                }
                const string sample="选中文本 + abc";
                await Select(sample.Length);
                if(ui.selection!=sample)throw new Exception("Selection not captured");
                ui.Launch("json");
                var tool=(DeveloperTool)ui.catalog.Items["json"].Tool;
                if(tool.SelectionInput?.Text!=sample || ui.selection!=null)throw new Exception("Selection not applied");
                ui.windows["json"].Hide();
                await Select(0);
                if(ui.selection!=null)throw new Exception("Empty selection");
                ui.Launch("json");
                if(tool.SelectionInput.Text!=sample)throw new Exception("Existing input overwritten");
                ui.windows["json"].Hide();
                ui.State.UseSelection=false;
                await Select(3);
                if(ui.selection!=null)throw new Exception("Disabled selection");
                Console.WriteLine("Selected text, field transfer, empty selection and disabled mode passed");
                app.Shutdown(0);
            }
            catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
            finally{System.IO.File.Delete(path);}
        };
        return app.Run(host);
    }
}



