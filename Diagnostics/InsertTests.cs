using System;
using System.Windows.Input;
using System.Windows.Interop;

namespace FigureTools;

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
                if (target?.Window != hwnd || await target.InsertText(Guid.NewGuid().ToString("D"))) throw new Exception("Read-only protection failed");
                Console.WriteLine("UUID caret, selection and read-only tests passed");
                app.Shutdown(0);
            }
            catch (Exception e) { Console.Error.WriteLine(e); app.Shutdown(1); }
            finally { System.IO.File.Delete(path); }
        };
        return app.Run(host);
    }
}
