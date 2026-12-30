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
            var count = Toolbox.CheckViews();
            Console.WriteLine($"Time and UI tests passed, {count} tools");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
