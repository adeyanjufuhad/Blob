using System.Runtime.InteropServices;

namespace BlobApp;

internal static partial class Native
{
    public const int WM_INPUT = 0x00FF, WM_HOTKEY = 0x0312;
    public const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    public const uint SWP_NOACTIVATE = 0x10, SWP_NOZORDER = 0x4;
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;
    private const int DWMWA_CLOAK = 13, DWMWA_TRANSITIONS_FORCEDISABLED = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, WParam; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWMOUSE { public ushort Flags; private readonly ushort _pad; public ushort ButtonFlags, ButtonData; public uint RawButtons; public int LastX, LastY; public uint Extra; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUT { public RAWINPUTHEADER Header; public RAWMOUSE Mouse; }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr raw, uint command, out RAWINPUT data, ref uint size, uint headerSize);

    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool DeleteObject(IntPtr obj);

    /// <summary>Ask Windows for mouse input even when another window has focus. No hook, so it can't slow the pointer.</summary>
    public static bool ListenToMouse(IntPtr hwnd)
    {
        const uint RIDEV_INPUTSINK = 0x100;
        RAWINPUTDEVICE[] mouse = [new() { UsagePage = 1, Usage = 2, Flags = RIDEV_INPUTSINK, Target = hwnd }];
        return RegisterRawInputDevices(mouse, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    public static bool TryReadMouse(IntPtr raw, out RAWMOUSE mouse)
    {
        const uint RID_INPUT = 0x10000003;
        var size = (uint)Marshal.SizeOf<RAWINPUT>();
        var read = GetRawInputData(raw, RID_INPUT, out var data, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>());
        mouse = data.Mouse;
        return read != uint.MaxValue && read != 0 && data.Header.Type == 0;
    }

    /// <summary>A cloaked window is invisible but keeps rendering, so the first frame is ready before it is shown.</summary>
    public static void Cloak(IntPtr hwnd, bool on)
    {
        var v = on ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref v, sizeof(int));
    }

    public static void DisableTransitions(IntPtr hwnd)
    {
        var v = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref v, sizeof(int));
    }

    public static double ScaleAt(Point p) =>
        GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;

    /// <summary>True during full-screen games and presentations, when popping up would be rude.</summary>
    public static bool ShouldStayQuiet() => SHQueryUserNotificationState(out var s) == 0 && s is 3 or 4;

    public static bool AnyButtonDown() =>
        GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;
}
