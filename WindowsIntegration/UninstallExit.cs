using System;
using System.Diagnostics;
using System.Threading;
using System.Windows;

namespace FigureTools;

internal static class UninstallExit
{
    static string Signal(int pid) => $@"Local\FigureTools.Exit.{pid}";

    internal static IDisposable Listen(Application app)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, Signal(Environment.ProcessId));
        var registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
        {
            app.Dispatcher.BeginInvoke(() => app.Shutdown());
        }, null, Timeout.Infinite, true);
        return new Listener(signal, registration);
    }

    sealed class Listener(EventWaitHandle signal, RegisteredWaitHandle registration) : IDisposable
    {
        public void Dispose()
        {
            registration.Unregister(null);
            signal.Dispose();
        }
    }

    // The uninstaller runs the installed executable as a short-lived helper.
    internal static int Request()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                if (process.Id == current.Id) continue;
                try
                {
                    if (process.SessionId != current.SessionId ||
                        !string.Equals(process.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!EventWaitHandle.TryOpenExisting(Signal(process.Id), out var signal))
                        return process.WaitForExit(1000) ? 0 : 1;
                    using (signal) signal.Set();
                    if (!process.WaitForExit(10000)) return 1;
                }
                catch (InvalidOperationException) { continue; }
                catch (Exception) { return 1; }
            }
        }
        return 0;
    }
}
