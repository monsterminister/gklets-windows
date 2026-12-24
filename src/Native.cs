using System.Runtime.InteropServices;

namespace Gklets;

/// <summary>The few Win32 calls Gklets needs.</summary>
internal static class Native
{
    public const int WS_CHILD = 0x40000000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;

    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public const uint GW_HWNDNEXT = 2;

    public const int WM_SETTINGCHANGE = 0x001A;
    public const int WM_DISPLAYCHANGE = 0x007E;
    public const int WM_DPICHANGED = 0x02E0;

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string? className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeoutMs, out IntPtr result);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style,
        int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    public static extern bool DestroyWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASS
    {
        public uint Style;
        public IntPtr WndProc;
        public int ClassExtra, WindowExtra;
        public IntPtr Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string ClassName;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClass(ref WNDCLASS windowClass);

    private static bool _registered;

    /// <summary>
    /// Creates an empty, click-through window inside a desktop window. Being a child window, it never
    /// shows up in the taskbar or in Alt+Tab. It has no surface of its own (NOREDIRECTIONBITMAP):
    /// everything visible comes from DirectComposition.
    /// </summary>
    public static IntPtr CreateDesktopChild(IntPtr parent)
    {
        if (!_registered)
        {
            var user32 = NativeLibrary.Load("user32.dll");
            var windowClass = new WNDCLASS { WndProc = NativeLibrary.GetExport(user32, "DefWindowProcW"), ClassName = "Gklet" };
            _registered = RegisterClass(ref windowClass) != 0;
        }
        return CreateWindowEx(WS_EX_NOREDIRECTIONBITMAP | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE, "Gklet", "Gklet",
            WS_CHILD, 0, 0, 1, 1, parent, 0, 0, 0);
    }

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern IntPtr GetTopWindow(IntPtr parent);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    [DllImport("user32.dll")]
    public static extern bool ScreenToClient(IntPtr hwnd, ref POINT point);

    private delegate bool EnumMonitorsProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumMonitorsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    /// <summary>All displays: the main display first, the others from left to right.</summary>
    public static List<Display> Displays()
    {
        var found = new List<(bool Main, RECT Bounds, Display Display)>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            if (GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0) dpi = 96;
            var w = info.Work;
            found.Add(((info.Flags & 1) != 0, info.Monitor,
                new Display(new PixelRect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top), (int)dpi)));
            return true;
        }, 0);
        return found.OrderByDescending(d => d.Main).ThenBy(d => d.Bounds.Left).ThenBy(d => d.Bounds.Top)
            .Select(d => d.Display).ToList();
    }
}

/// <summary>A display: its area without the taskbar, and its DPI (96 = 100 %).</summary>
internal readonly record struct Display(PixelRect Work, int Dpi);
