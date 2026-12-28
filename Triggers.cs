using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace FigureTools;

enum TriggerButton { None, Middle, Back, Forward }

sealed record TriggerOptions(TriggerButton Mouse = TriggerButton.Middle,
    ModifierKeys Modifiers = ModifierKeys.None, Key Key = Key.None)
{
    internal static readonly string[] Names = { "关闭鼠标唤起", "滚轮中键", "侧键 1（后退）", "侧键 2（前进）" };
    public bool Valid => Enum.IsDefined(Mouse) && (Key == Key.None ? Modifiers == ModifierKeys.None :
        (Modifiers & ~(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows)) == 0 &&
        (Key is >= Key.F1 and <= Key.F11 ||
         ((Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0 &&
          Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9
              or Key.Space or Key.OemTilde or Key.OemPeriod or Key.OemComma or Key.Insert or Key.Home or Key.End)));
    public string Shortcut => Key == Key.None ? "" :
        ((Modifiers & ModifierKeys.Control) != 0 ? "Ctrl + " : "") +
        ((Modifiers & ModifierKeys.Alt) != 0 ? "Alt + " : "") +
        ((Modifiers & ModifierKeys.Shift) != 0 ? "Shift + " : "") +
        ((Modifiers & ModifierKeys.Windows) != 0 ? "Win + " : "") +
        (Key is >= Key.D0 and <= Key.D9 ? ((int)Key - (int)Key.D0).ToString() : Key.ToString());
    public string Summary => Mouse == TriggerButton.None ?
        (Key == Key.None ? "仅托盘" : Shortcut) : Names[(int)Mouse] + (Key == Key.None ? "" : " / " + Shortcut);
}

sealed class Triggers : IDisposable
{
    readonly HwndSource source;
    readonly Action toggle;
    MouseTrigger? mouse;
    int activeId;
    TriggerOptions current = new(TriggerButton.None);
    public Triggers(HwndSource source, Action toggle)
    {
        this.source = source;
        this.toggle = toggle;
        source.AddHook(Message);
    }

    IntPtr Message(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x312 && activeId != 0 && w == activeId)
        {
            handled = true;
            toggle();
        }
        return IntPtr.Zero;
    }

    public void Apply(TriggerOptions next, Action persist)
    {
        if (!next.Valid) throw new ArgumentException("请使用 Ctrl、Alt 或 Win 搭配字母、数字或空格，也可使用 F1 至 F11。");
        bool change = next.Key != current.Key || next.Modifiers != current.Modifiers;
        int pending = 0;
        MouseTrigger? added = null;
        try
        {
            if (change && next.Key != Key.None)
            {
                int id = activeId == 0x5130 ? 0x5131 : 0x5130;
                if (!RegisterHotKey(source.Handle, id, (uint)next.Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(next.Key)))
                    throw new InvalidOperationException(Marshal.GetLastWin32Error() == 1409 ? "快捷键已被占用，请换一个组合。" : "快捷键注册失败，" + new System.ComponentModel.Win32Exception().Message);
                pending = id;
            }
            if (mouse == null && next.Mouse != TriggerButton.None)
                added = new MouseTrigger(toggle) { Enabled = false };
            persist();
        }
        catch
        {
            added?.Dispose();
            if (pending != 0) UnregisterHotKey(source.Handle, pending);
            throw;
        }
        if (change)
        {
            if (activeId != 0) UnregisterHotKey(source.Handle, activeId);
            activeId = pending;
        }
        mouse ??= added;
        if (next.Mouse == TriggerButton.None)
        {
            mouse?.Dispose();
            mouse = null;
        }
        else if (mouse != null)
        {
            mouse.Button = next.Mouse;
            mouse.Enabled = true;
        }
        current = next;
    }

    public void Dispose()
    {
        mouse?.Dispose();
        if (!source.IsDisposed)
        {
            if (activeId != 0) UnregisterHotKey(source.Handle, activeId);
            source.RemoveHook(Message);
        }
    }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}


