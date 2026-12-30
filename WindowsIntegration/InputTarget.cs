using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace FigureTools;

// Keep only the source identity. Selection is requested separately on user invocation.
internal sealed record InputTarget(IntPtr Window, IntPtr Focus, uint Thread, uint Process, bool HasCaret)
{
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, Menu, Move, Caret;
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    // INPUT's union must also accommodate MOUSEINPUT on both x86 and x64.
    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct Payload
    {
        [FieldOffset(0)] public KeyboardInput Key;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public Payload Data;
    }

    internal static string Diagnostic(IntPtr host)
    {
        var hwnd=GetForegroundWindow();
        var thread=GetWindowThreadProcessId(host,out _);
        var info=new GuiInfo {Size=Marshal.SizeOf<GuiInfo>()};
        bool ok=GetGUIThreadInfo(thread,ref info);
        return $"foreground={hwnd==host} empty={hwnd==0} GUI={ok} active={info.Active==host} focus={info.Focus==host}";
    }

    public static InputTarget? Capture()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == 0) return null;
        uint thread = GetWindowThreadProcessId(hwnd, out uint process);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.Active != hwnd || info.Focus == 0) return null;
        return new(hwnd, info.Focus, thread, process, info.Caret != 0);
    }

    internal bool Matches() => Capture() is { } now && now.Window == Window && now.Focus == Focus &&
        now.Thread == Thread && now.Process == Process;

    // UI Automation providers can be slow or unresponsive. A late result
    // must never overwrite the next invocation or a user edit.
    static readonly System.Threading.SemaphoreSlim selectionGate = new(1,1);
    public async Task<string?> ReadSelectionAsync()
    {
        if (!selectionGate.Wait(0)) return null;
        var read = Task.Run(() =>
        {
            try
            {
                if (!Matches()) return null;
                var element = AutomationElement.FocusedElement;
                if (element == null || element.Current.IsPassword || !Matches()) return null;
                // Some editors expose the selection on their document parent.
                for (int depth = 0; element != null && depth < 5; depth++)
                {
                    if (element.Current.IsPassword || element.Current.ControlType == ControlType.Window) break;
                    if (element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                    {
                        var ranges = ((TextPattern)pattern).GetSelection();
                        if (ranges == null || ranges.Length != 1) return null;
                        var text = ranges[0].GetText(500001);
                        return text is { Length: > 0 and <= 500000 } && Matches() ? text : null;
                    }
                    if ((int)Window.ToInt64() == element.Current.NativeWindowHandle) break;
                    element = TreeWalker.ControlViewWalker.GetParent(element);
                }
                return null;
            }
            catch (Exception) { return null; }
            finally { selectionGate.Release(); }
        });
        return await Task.WhenAny(read, Task.Delay(100)) == read ? await read : null;
    }

    internal async Task<string?> ReadSelectionByCopyAsync()
    {
        if (GetForegroundWindow() != Window && !SetForegroundWindow(Window)) return null;
        for (int i = 0; i < 10 && !Matches(); i++) await Task.Delay(10);
        if (!Matches()) return null;

        for (int i = 0; i < 8; i++)
        {
            if (!Matches()) return null;
            bool modDown = false;
            foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
                if (GetAsyncKeyState(key) < 0) { modDown = true; break; }
            if (!modDown) break;
            await Task.Delay(10);
        }
        if (!Matches()) return null;

        uint before = GetClipboardSequenceNumber();
        var events = new Input[4];
        events[0].Type = 1; events[0].Data.Key.VirtualKey = 0x11; // Ctrl down
        events[1].Type = 1; events[1].Data.Key.VirtualKey = 0x43; // C down
        events[2].Type = 1; events[2].Data.Key.VirtualKey = 0x43; events[2].Data.Key.Flags = 2u; // C up
        events[3].Type = 1; events[3].Data.Key.VirtualKey = 0x11; events[3].Data.Key.Flags = 2u; // Ctrl up
        if (SendInput(4, events, Marshal.SizeOf<Input>()) != 4) return null;

        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(10);
            if (GetClipboardSequenceNumber() == before) continue;
            try
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    var text = System.Windows.Clipboard.GetText();
                    return text is { Length: > 0 and <= 500000 } ? text : null;
                }
            }
            catch (ExternalException) { }
            return null;
        }
        return null;
    }
    bool Editable()
    {
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element == null || !element.Current.IsEnabled || element.Current.IsPassword) return false;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern))
                return !((ValuePattern)pattern).Current.IsReadOnly &&
                       (element.Current.ControlType == ControlType.Edit || element.Current.ControlType == ControlType.Document);
            return HasCaret || element.Current.ControlType == ControlType.Edit ||
                (element.Current.ControlType == ControlType.Document &&
                 element.TryGetCurrentPattern(TextPattern.Pattern, out var text) &&
                 ((TextPattern)text).DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false);
        }
        catch (Exception) { return HasCaret; }
    }

    public async Task<bool> InsertText(string text)
    {
        if (GetWindowThreadProcessId(Window, out uint process) != Thread || process != Process) return false;
        if (GetForegroundWindow() != Window && !SetForegroundWindow(Window)) return false;
        for (int i = 0; i < 10 && !Matches(); i++) await Task.Delay(20);
        if (!Matches()) return false;
        var editable = Task.Run(Editable);
        if (await Task.WhenAny(editable, Task.Delay(700)) != editable || !await editable) return false;

        var events = new Input[text.Length * 2];
        for (int i = 0; i < events.Length; i++)
        {
            events[i].Type = 1;
            events[i].Data.Key.Scan = text[i / 2];
            events[i].Data.Key.Flags = 4u | (i % 2 == 1 ? 2u : 0u);
        }
        foreach (int key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
            if (GetAsyncKeyState(key) < 0) return false;
        return Matches() && SendInput((uint)events.Length, events, Marshal.SizeOf<Input>()) == events.Length;
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] events, int size);
}


