using System.Windows.Threading;

namespace Gklets;

/// <summary>
/// A window in front of everything else, used while peeking and in edit mode: either a Gklet
/// (transparent bitmap) or a veil (one color) that covers a display behind the Gklets.
/// It never takes the focus. Everything is in physical pixels.
/// </summary>
internal sealed class FrontWindow : IDisposable
{
    private static readonly Dictionary<IntPtr, FrontWindow> All = [];
    private static readonly Native.WindowProc Proc = Handle; // must not be collected

    private readonly (byte R, byte G, byte B)? _fill;
    private readonly IntPtr _hwnd;
    private CompositionSurface? _surface;
    private DispatcherTimer? _fade;
    private double _alpha;

    public PixelRect Rect { get; private set; }

    public Action? MouseDown, MouseMove, MouseUp;
    public Func<int>? Cursor;

    public FrontWindow(PixelRect rect, (byte R, byte G, byte B)? fill = null)
    {
        Rect = rect;
        _fill = fill;
        _hwnd = Native.CreateFrontWindow(Proc, rect, fill != null);
        if (_hwnd == IntPtr.Zero) { Log.Write("front: window could not be created"); return; }
        All[_hwnd] = this;
        Native.SetLayeredWindowAttributes(_hwnd, 0, 0, 2);
        Native.ShowWindow(_hwnd, Native.SW_SHOWNA);
    }

    /// <summary>False if the surface was lost and has to be drawn again.</summary>
    public bool Valid => _fill != null || _surface is { Valid: true };

    public void Move(PixelRect rect)
    {
        Rect = rect;
        Native.SetWindowPos(_hwnd, 0, rect.X, rect.Y, rect.Width, rect.Height, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER);
    }

    public void Show(byte[] pixels, int width, int height)
    {
        if (_hwnd != IntPtr.Zero) CompositionSurface.Update(ref _surface, _hwnd, pixels, width, height);
    }

    /// <summary>Changes the opacity (0 … 1) within a moment.</summary>
    public void Fade(double target, Action? then = null)
    {
        _fade?.Stop();
        const double duration = 160;
        var from = _alpha;
        var started = Environment.TickCount64;
        _fade = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        _fade.Tick += (_, _) =>
        {
            var t = Math.Min(1, (Environment.TickCount64 - started) / duration);
            _alpha = from + (target - from) * t;
            Native.SetLayeredWindowAttributes(_hwnd, 0, (byte)Math.Round(_alpha * 255), 2);
            if (t < 1) return;
            _fade?.Stop();
            then?.Invoke();
        };
        _fade.Start();
    }

    private static IntPtr Handle(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
    {
        if (!All.TryGetValue(hwnd, out var window)) return Native.DefWindowProc(hwnd, msg, wParam, lParam);
        switch (msg)
        {
            case Native.WM_ERASEBKGND when window._fill is { } color:
                Native.Fill(hwnd, wParam, color);
                return 1;
            case Native.WM_SETCURSOR:
                Native.SetCursor(window.Cursor?.Invoke() ?? Native.IDC_ARROW);
                return 1;
            case Native.WM_LBUTTONDOWN:
                Native.SetCapture(hwnd); // keeps getting the mouse while dragging outside
                window.MouseDown?.Invoke();
                return 0;
            case Native.WM_MOUSEMOVE:
                window.MouseMove?.Invoke();
                return 0;
            case Native.WM_LBUTTONUP:
                Native.ReleaseCapture(); // leads to WM_CAPTURECHANGED
                return 0;
            case Native.WM_CAPTURECHANGED:
                window.MouseUp?.Invoke();
                return 0;
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        _fade?.Stop();
        _surface?.Dispose();
        _surface = null;
        if (All.Remove(_hwnd)) Native.DestroyWindow(_hwnd);
    }
}
