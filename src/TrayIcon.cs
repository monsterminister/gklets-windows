using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Gklets;

/// <summary>The icon in the notification area with its menu, made directly with the Windows API.</summary>
internal sealed class TrayIcon : IDisposable
{
    public const int Message = 0x8000 + 1; // WM_APP + 1, sent to the owner window

    private const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    private const int NIN_SELECT = 0x400, NIN_KEYSELECT = 0x401, NIN_BALLOONUSERCLICK = 0x405, WM_CONTEXTMENU = 0x7B;

    private readonly IntPtr _owner;
    private IntPtr _icon;
    private bool _filled;
    private (bool Light, bool Filled, int Size)? _drawn;
    private string _tip = "Gklets";
    private Action? _notificationClicked;

    /// <summary>Left click, or Enter on the icon.</summary>
    public Action? Clicked;
    /// <summary>Right click; the position is where the menu belongs.</summary>
    public Action<int, int>? MenuRequested;

    public TrayIcon(IntPtr owner)
    {
        _owner = owner;
        Add();
    }

    /// <summary>Also needed after Explorer was restarted.</summary>
    public void Add()
    {
        _drawn = null;
        UpdateIcon();
        var data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        var ok = Shell_NotifyIcon(NIM_ADD, ref data);
        data.Version = 4;
        Shell_NotifyIcon(NIM_SETVERSION, ref data);
        Log.Write($"tray: added, ok={ok}");
    }

    public string Tip { set { _tip = value; Modify(NIF_TIP | NIF_SHOWTIP); } }

    /// <summary>The icon is filled while the Gklets are in front.</summary>
    public bool Filled { set { _filled = value; Refresh(); } }

    /// <summary>Redraws the icon if the color or size of the taskbar changed.</summary>
    public void Refresh()
    {
        if (UpdateIcon()) Modify(NIF_ICON);
    }

    /// <summary>Shows a notification: a warning, or good news if there is something to do on a click.</summary>
    public void Notify(string title, string text, Action? clicked = null)
    {
        _notificationClicked = clicked;
        Log.Write($"notify: {title}: {text.ReplaceLineEndings("|")}");
        var data = Data(NIF_INFO);
        data.InfoTitle = Cut(title, 63);
        data.Info = Cut(text, 255);
        data.InfoFlags = clicked == null ? 2 : 1; // warning, information
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    public void OnMessage(IntPtr wParam, IntPtr lParam)
    {
        switch ((int)(lParam & 0xFFFF))
        {
            case NIN_SELECT or NIN_KEYSELECT: Clicked?.Invoke(); break;
            case NIN_BALLOONUSERCLICK: _notificationClicked?.Invoke(); break;
            case WM_CONTEXTMENU: MenuRequested?.Invoke((short)(wParam & 0xFFFF), (short)(wParam >> 16 & 0xFFFF)); break;
        }
    }

    /// <summary>One line of the menu: a separator if the text is null.</summary>
    public readonly record struct Item(string? Text, Action? Action = null, bool Checked = false);

    public void ShowMenu(int x, int y, IReadOnlyList<Item> items)
    {
        var menu = CreatePopupMenu();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var flags = item.Text == null ? 0x800 : (item.Checked ? 8 : 0) | (item.Action == null ? 1 : 0); // separator, checked, grayed
            AppendMenu(menu, flags, i + 1, item.Text?.Replace("&", "&&"));
        }
        SetForegroundWindow(_owner); // otherwise the menu does not close when clicking elsewhere
        var chosen = TrackPopupMenuEx(menu, 0x100 | 0x80 | 2, x, y, _owner, 0); // returns the number, both buttons
        PostMessage(_owner, 0, 0, 0);
        DestroyMenu(menu);
        if (chosen > 0) items[chosen - 1].Action?.Invoke();
    }

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    private void Modify(int flags)
    {
        var data = Data(flags);
        Shell_NotifyIcon(NIM_MODIFY, ref data);
    }

    private NOTIFYICONDATA Data(int flags) => new()
    {
        Size = Marshal.SizeOf<NOTIFYICONDATA>(), Window = _owner, Id = 1, Flags = flags,
        CallbackMessage = Message, Icon = _icon, Tip = Cut(_tip, 127), Info = "", InfoTitle = "",
    };

    // ── Drawing ──

    private bool UpdateIcon()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var wanted = (Light: key?.GetValue("SystemUsesLightTheme") is 1, Filled: _filled,
            Size: GetSystemMetricsForDpi(49, GetDpiForSystem())); // SM_CXSMICON
        if (wanted == _drawn) return false;
        _drawn = wanted;
        var old = _icon;
        _icon = Draw(wanted.Size, wanted.Light ? Colors.Black : Colors.White, wanted.Filled);
        if (old != IntPtr.Zero) DestroyIcon(old);
        return true;
    }

    /// <summary>A little window with a prompt and bars, the same symbol as on the Mac.</summary>
    private static IntPtr Draw(int size, Color color, bool filled)
    {
        var brush = new SolidColorBrush(color);
        var symbols = new GeometryGroup { FillRule = FillRule.Nonzero };
        var round = new Pen(brush, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        symbols.Children.Add(Geometry.Parse("M4.3,6.8 L6.9,9 L4.3,11.2 M7.9,11.6 L9.6,11.6").GetWidenedPathGeometry(round));
        foreach (var (x, h) in new[] { (11.0, 3.0), (12.7, 6.0), (14.4, 4.5) })
            symbols.Children.Add(new RectangleGeometry(new Rect(x - 0.4, 12.4 - h, 1.1, h), 0.5, 0.5));
        var frame = new RectangleGeometry(new Rect(1, 2, 16, 14), 3.5, 3.5);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 18.0, size / 18.0));
            if (filled) dc.DrawGeometry(brush, null, new CombinedGeometry(GeometryCombineMode.Exclude, frame, symbols));
            else
            {
                dc.DrawGeometry(null, new Pen(brush, 1.4), frame);
                dc.DrawGeometry(brush, null, symbols);
            }
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[size * size * 4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);

        var info = new ICONINFO
        {
            IsIcon = true,
            Mask = CreateBitmap(size, size, 1, 1, new byte[(size + 15) / 16 * 2 * size]),
            Color = CreateBitmap(size, size, 1, 32, pixels),
        };
        var icon = CreateIconIndirect(ref info);
        Native.DeleteObject(info.Mask);
        Native.DeleteObject(info.Color);
        return icon;
    }

    public void Dispose()
    {
        var data = Data(0);
        Shell_NotifyIcon(NIM_DELETE, ref data);
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        _icon = IntPtr.Zero;
    }

    // ── Windows API ──

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int Size;
        public IntPtr Window;
        public int Id, Flags, CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public int InfoFlags;
        public Guid Guid;
        public IntPtr BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)] public bool IsIcon;
        public int HotspotX, HotspotY;
        public IntPtr Mask, Color;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(int message, ref NOTIFYICONDATA data);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, byte[] data);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, int flags, IntPtr id, string? text);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(IntPtr menu, int flags, int x, int y, IntPtr owner, IntPtr area);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}
