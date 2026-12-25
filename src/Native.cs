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

    public const uint SWP_NOZORDER = 0x0004;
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

    // ── Windows in front of everything (peek and edit mode) ──

    public const int WS_POPUP = unchecked((int)0x80000000);
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WM_ERASEBKGND = 0x0014;
    public const int WM_SETCURSOR = 0x0020;
    public const int WM_MOUSEMOVE = 0x0200;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_CAPTURECHANGED = 0x0215;
    public const int SW_HIDE = 0;
    public const int SW_SHOWNA = 8;
    public const int IDC_ARROW = 32512, IDC_SIZENWSE = 32642, IDC_SIZEALL = 32646;

    public delegate IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr DefWindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int colorKey, byte alpha, int flags);

    [DllImport("user32.dll")]
    public static extern IntPtr SetCapture(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCursor(IntPtr cursor);

    public static void SetCursor(int id) => SetCursor(LoadCursor(0, id));

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr dc, ref RECT rect, IntPtr brush);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(int color);

    [DllImport("gdi32.dll")]
    public static extern bool DeleteObject(IntPtr handle);

    public static void Fill(IntPtr hwnd, IntPtr dc, (byte R, byte G, byte B) color)
    {
        var brush = CreateSolidBrush(color.R | color.G << 8 | color.B << 16);
        GetClientRect(hwnd, out var rect);
        FillRect(dc, ref rect, brush);
        DeleteObject(brush);
    }

    private static bool _frontRegistered;

    /// <summary>Creates an invisible window without frame that stays in front and never takes the focus.</summary>
    public static IntPtr CreateFrontWindow(WindowProc proc, PixelRect rect, bool ownSurface)
    {
        if (!_frontRegistered)
        {
            var windowClass = new WNDCLASS { WndProc = Marshal.GetFunctionPointerForDelegate(proc), ClassName = "GkletFront" };
            _frontRegistered = RegisterClass(ref windowClass) != 0;
        }
        return CreateWindowEx(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | (ownSurface ? 0 : WS_EX_NOREDIRECTIONBITMAP),
            "GkletFront", "Gklets", WS_POPUP, rect.X, rect.Y, rect.Width, rect.Height, 0, 0, 0, 0);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(int flags, int what, string extension, string? verb, IntPtr result, ref int length);

    public static void Message(string title, string text) => MessageBox(0, text, title, 0x50040); // OK, information, in front of everything
    public static bool Ask(string title, string text) => MessageBox(0, text, title, 0x50044) == 6; // Yes, No

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string text, string title, int flags);

    [DllImport("user32.dll")] public static extern bool EndMenu();

    public static bool HasAppFor(string extension)
    {
        const int ignoreUnknown = 0x400, executable = 2;
        var length = 0;
        return AssocQueryString(ignoreUnknown, executable, extension, null, 0, ref length) >= 0; // S_FALSE: only the length was asked for
    }

    // ── Keyboard shortcut ──

    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    public static bool IsKeyDown(uint key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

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
        var found = new List<(bool Main, Display Display)>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            if (GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0) dpi = 96;
            found.Add(((info.Flags & 1) != 0, new Display(ToRect(info.Monitor), ToRect(info.Work), (int)dpi)));
            return true;
        }, 0);
        return found.OrderByDescending(d => d.Main).ThenBy(d => d.Display.Bounds.X).ThenBy(d => d.Display.Bounds.Y)
            .Select(d => d.Display).ToList();

        static PixelRect ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }
}

/// <summary>A display: its whole area, the area without the taskbar, and its DPI (96 = 100 %).</summary>
internal readonly record struct Display(PixelRect Bounds, PixelRect Work, int Dpi);
