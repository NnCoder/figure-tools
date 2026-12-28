using System;
using System.IO;
using System.Windows.Threading;

namespace FigureTools;

sealed class PluginWatcher : IDisposable
{
    readonly FileSystemWatcher watcher;
    readonly DispatcherTimer timer;
    readonly Dispatcher dispatcher;
    bool disposed;

    public PluginWatcher(string folder, Action reload)
    {
        Directory.CreateDirectory(folder);
        dispatcher = Dispatcher.CurrentDispatcher;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!disposed) reload();
        };
        watcher = new FileSystemWatcher(folder, "*")
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        watcher.Created += Queue;
        watcher.Changed += Queue;
        watcher.Deleted += Queue;
        watcher.Renamed += Queue;
        watcher.Error += Queue;
        watcher.EnableRaisingEvents = true;
        Queue(this, EventArgs.Empty);
    }

    void Queue(object sender, EventArgs args)
    {
        if (dispatcher.HasShutdownStarted) return;
        dispatcher.BeginInvoke(() =>
        {
            if (disposed) return;
            timer.Stop();
            timer.Start();
        });
    }

    public void Dispose()
    {
        disposed = true;
        watcher.Dispose();
        timer.Stop();
    }
}

