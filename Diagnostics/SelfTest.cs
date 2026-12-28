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
