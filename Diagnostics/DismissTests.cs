using System;
using System.Windows.Input;
using System.Windows.Interop;

namespace FigureTools;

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
