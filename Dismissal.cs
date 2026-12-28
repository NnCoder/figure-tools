using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace FigureTools;

public partial class Toolbox
{
    // A panel opened by a background trigger may never become active.
    // Observe button-down as well as deactivation, only while visible.
    Action<System.Drawing.Point> WatchOutside(Window window, Func<bool> enabled, Action dismiss)
    {
        MouseTrigger? observer = null;
        int session = 0;
        IntPtr owner = 0;

        bool CanDismiss() => window.IsVisible && enabled() && !editingName && IsWindowEnabled(owner);

        void Stop()
        {
            session++;
            observer?.Dispose();
            observer = null;
        }

        void OnPress(System.Drawing.Point point)
        {
            if (!CanDismiss() || !IsOutside(owner, point)) return;
            int seen = session;
            // Return to Windows immediately. A queued click from a previous
            // appearance must not close a freshly reopened panel.
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (seen == session && CanDismiss()) dismiss();
            });
        }

        window.Deactivated += (_, _) =>
        {
            int seen = session;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (seen != session || !window.IsVisible || window.IsActive || editingName) return;
                if (window == this) { target = null; SetSelection(null); }
                if (CanDismiss()) dismiss();
            });
        };
        window.IsVisibleChanged += (_, _) =>
        {
            Stop();
            if (!window.IsVisible) return;
            owner = new WindowInteropHelper(window).EnsureHandle();
            try { observer = new MouseTrigger(OnPress); }
            catch (Win32Exception ex)
            {
                // Deactivation remains available if the desktop denies a hook.
                System.Diagnostics.Trace.WriteLine(ex);
            }
        };
        window.Closed += (_, _) => Stop();
        return OnPress;
    }

    static bool IsOutside(IntPtr owner, System.Drawing.Point point)
    {
        var hit = WindowFromPoint(point);
        if (hit == 0) return false;
        var root = GetAncestor(hit, 2); // GA_ROOT
        if (root == owner || GetAncestor(hit, 3) == owner) return false;
        // WPF dropdowns and context menus may have their own unowned HWND.
        if (HwndSource.FromHwnd(root) is { } source && source.CheckAccess() &&
            source.RootVisual is not Window) return false;
        return true;
    }

    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flag);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
}


