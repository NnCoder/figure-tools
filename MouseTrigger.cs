using System;
using System.Runtime.InteropServices;

namespace FigureTools;

sealed class MouseTrigger : IDisposable
{
    delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
    readonly Hook callback;
    readonly Action? toggle;
    readonly Action<System.Drawing.Point>? onPress;
    IntPtr handle;
    TriggerButton captured;
    public TriggerButton Button { get; set; } = TriggerButton.Middle;
    public bool Enabled { get; set; } = true;

    public MouseTrigger(Action toggle) : this() => this.toggle = toggle;

    public MouseTrigger(Action<System.Drawing.Point> onPress) : this() => this.onPress = onPress;

    MouseTrigger()
    {
        callback = Process;
        handle = SetWindowsHookExW(14, callback, GetModuleHandleW(null), 0);
        if (handle == 0) throw new System.ComponentModel.Win32Exception();
    }

    IntPtr Process(int code, IntPtr message, IntPtr data)
    {
        // Observe only the original down point. Never consume left or right clicks.
        if (code >= 0 && onPress != null && (int)message is 0x201 or 0x204)
            onPress(new System.Drawing.Point(Marshal.ReadInt32(data), Marshal.ReadInt32(data, 4)));

        if (code >= 0 && toggle != null && (int)message is 0x207 or 0x208 or 0x20B or 0x20C)
        {
            // MSLLHOOKSTRUCT.mouseData 的高位字标识 XBUTTON1/2。
            var button = (int)message is 0x207 or 0x208 ? TriggerButton.Middle :
                Marshal.ReadInt16(data, 10) switch
                {
                    1 => TriggerButton.Back,
                    2 => TriggerButton.Forward,
                    _ => TriggerButton.None
                };
            if ((int)message is 0x207 or 0x20B)
            {
                if (Enabled && button == Button && button != TriggerButton.None && GetAsyncKeyState(0x10) >= 0)
                {
                    captured = button;
                    return 1;
                }
            }
            else if (captured != TriggerButton.None && captured == button)
            {
                captured = TriggerButton.None;
                if (Enabled && button == Button) toggle();
                return 1;
            }
        }
        return CallNextHookEx(handle, code, message, data);
    }

    public void Dispose()
    {
        if (handle != 0) UnhookWindowsHookEx(handle);
        handle = 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookExW(int type, Hook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandleW(string? name);
}


