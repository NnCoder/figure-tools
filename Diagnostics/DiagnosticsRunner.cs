using System;
using System.Linq;
using System.Windows;

namespace FigureTools;

static class DiagnosticsRunner
{
    public static int? Run(Application app, string[] args)
    {
        if (Array.Exists(args, x => x == "--check-hook"))
        {
            try
            {
                using var probe = new MouseTrigger(() => { }) { Enabled = false };
                SelfTest.CheckHotkeys();
                Console.WriteLine("Mouse hook and keyboard registration, conflict and rollback passed");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        if (Array.Exists(args, x => x == "--check-startup")) return SelfTest.CheckStartup();
        if (Array.Exists(args, x => x == "--check-selection")) return Toolbox.CheckSelection(app);
        if (Array.Exists(args, x => x == "--check-dismiss")) return Toolbox.CheckDismiss(app);
        if (Array.Exists(args, x => x == "--check-insert")) return Toolbox.CheckInsert(app);
        if (args.Length is 2 or 3 && args[0] == "--check-plugins") return Toolbox.CheckPlugins(app, args[1], args.ElementAtOrDefault(2));
        if (Array.Exists(args, x => x == "--self-test")) return SelfTest.Run();
        return null;
    }
}
