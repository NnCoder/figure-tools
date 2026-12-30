using System;
using System.Windows.Input;
using System.Windows.Interop;

namespace FigureTools;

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
                var fieldElement = System.Windows.Automation.AutomationElement.FromHandle(new WindowInteropHelper(ui.windows["json"]).Handle)
                    .FindFirst(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(
                        System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Edit));
                var input = (System.Windows.Automation.ValuePattern)fieldElement.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern);
                if(input.Current.Value!=sample || ui.selection!=null)throw new Exception("Selection not applied");
                ui.windows["json"].Hide();
                await Select(0);
                if(ui.selection!=null)throw new Exception("Empty selection");
                ui.Launch("json");
                if(input.Current.Value!=sample)throw new Exception("Existing input overwritten");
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
