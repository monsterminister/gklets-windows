using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Gklets;

/// <summary>
/// One widget: runs its command regularly and shows the output between wallpaper and desktop icons.
///
/// The window is a bare Win32 child window. WPF lays out and draws the text into a bitmap,
/// DirectComposition shows it. A normal transparent WPF window does not work here: it relies on
/// UpdateLayeredWindow, and Windows does not display such windows inside the desktop (seen on
/// Windows 11 26H2). While peeking and in edit mode a second window in front of everything takes over.
/// </summary>
internal sealed class Gklet : IDisposable
{
    public const double Margin = 24; // distance from the edge when an anchor is chosen
    private const double MinWidth = 40, MinHeight = 20;

    private readonly ShellHost _shell;
    private readonly DispatcherTimer? _timer;
    private DesktopLayer? _layer;
    private IntPtr _hwnd;
    private CompositionSurface? _surface;
    private string _text;
    private Picture? _picture;
    private bool _running, _disposed;
    private (PixelRect Rect, int Dpi) _placed;

    private FrontWindow? _front;
    private bool _editing, _selected;
    private (Native.POINT Mouse, PixelRect Rect, bool Resize)? _drag;

    public string Name { get; }
    public int Index { get; }
    public GkletConfig Config { get; private set; }

    /// <summary>Edit mode: the Gklet was clicked.</summary>
    public Action<Gklet>? Clicked;
    /// <summary>Edit mode: the Gklet was moved or resized; the new settings have to be saved.</summary>
    public Action<Gklet, GkletConfig>? Moved;

    /// <param name="fixedText">Shown instead of running a command, for messages.</param>
    public Gklet(GkletConfig config, int index, string name, ShellHost shell, string? fixedText = null)
    {
        Config = config;
        Index = index;
        Name = name;
        _shell = shell;
        _text = fixedText ?? "…";
        Ensure("start");
        if (fixedText != null || string.IsNullOrWhiteSpace(Source)) return;

        Refresh();
        if (config.Interval <= 0) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(config.Interval, 0.5, 86400)) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    /// <summary>The command, or path or address of the picture.</summary>
    private string? Source => Config.IsImage ? Config.Path : Config.Command;

    /// <summary>The current size, in the units of the config.</summary>
    public (double Width, double Height) Size =>
        (Math.Round(_placed.Rect.Width * 96.0 / _placed.Dpi), Math.Round(_placed.Rect.Height * 96.0 / _placed.Dpi));

    /// <summary>Takes over changed position, size or alignment.</summary>
    public void Update(GkletConfig config)
    {
        Config = config;
        _placed = default;
        Place("update");
    }

    public async void Refresh()
    {
        if (_running || _disposed || Source is not { } source || string.IsNullOrWhiteSpace(source)) return; // or the last run is not finished yet
        _running = true;
        var started = Environment.TickCount64;
        var timeout = TimeSpan.FromSeconds(Math.Min(Config.Timeout, 86400));
        var (text, picture) = (_text, _picture);
        if (Config.IsImage)
        {
            try { picture = await Picture.LoadAsync(source, timeout); }
            catch (Exception e) { text = $"⚠ {Picture.Reason(e)}"; } // only visible if there is no older picture
        }
        else text = AnsiText.Clean(await Task.Run(() => _shell.RunAsync(source, timeout)));
        _running = false;
        if (_disposed) return;

        Log.Write($"{Name}: {Environment.TickCount64 - started} ms, \"{(text == _text && Config.IsImage ? picture?.Hash : text.ReplaceLineEndings("|"))}\"");
        if (text == _text && picture?.Hash == _picture?.Hash) return;
        (_text, _picture) = (text, picture);
        if (!Place("output")) Draw();
    }

    // ── On the desktop ──

    /// <summary>Checks that the window still sits where it should and repairs whatever is wrong.</summary>
    public void Ensure(string reason)
    {
        if (_layer == null || !_layer.Holds(_hwnd))
        {
            var layer = DesktopLayer.Find();
            if (layer == null) { Log.Write($"{Name}: {reason}: no desktop found, will retry"); return; }
            _layer = layer;
            _placed = default;

            if (!Native.IsWindow(_hwnd) || Native.GetParent(_hwnd) != layer.Parent)
            {
                CloseWindow();
                _hwnd = Native.CreateDesktopChild(layer.Parent);
                var error = Marshal.GetLastWin32Error();
                Log.Write($"{Name}: {reason}: created {_hwnd:X}, {layer.Kind} desktop, error={error}");
                if (_hwnd == IntPtr.Zero) return;
            }
            else Log.Write($"{Name}: {reason}: wrong z-order, repairing");
        }
        Place(reason);
    }

    private static Display? DisplayOf(GkletConfig config)
    {
        var displays = Native.Displays();
        if (displays.Count == 0) return null;
        return displays[config.Screen >= 0 && config.Screen < displays.Count ? config.Screen : 0]; // not connected: main display
    }

    /// <summary>Returns true if position or size changed; then the Gklet has been drawn, too.</summary>
    private bool Place(string reason)
    {
        if (_drag != null || _layer == null || DisplayOf(Config) is not { } display) return false;
        AnchorPoint.TryParse(Config.Anchor, out var anchor);
        var scale = display.Dpi / 96.0;
        var (width, height) = (Config.Width, Config.Height);
        if (Config.FitsOutput)
        {
            var needed = TextRenderer.Measure(Config, _text);
            (width, height) = (Math.Ceiling(needed.Width * scale) / scale, Math.Ceiling(needed.Height * scale) / scale); // whole pixels
        }
        var rect = anchor.Place(Config.X, Config.Y, width, height, scale, display.Work);
        if ((rect, display.Dpi) == _placed) return false;

        _placed = (rect, display.Dpi);
        _front?.Move(rect);
        Draw();
        var point = new Native.POINT { X = rect.X, Y = rect.Y };
        Native.ScreenToClient(_layer.Parent, ref point);
        var ok = Native.SetWindowPos(_hwnd, _layer.InsertAfter, point.X, point.Y, rect.Width, rect.Height,
            Native.SWP_NOACTIVATE | (_front == null ? Native.SWP_SHOWWINDOW : 0));
        Log.Write($"{Name}: {reason}: placed at {rect.X},{rect.Y} {rect.Width}x{rect.Height}, dpi={display.Dpi}, ok={ok}, holds={_layer.Holds(_hwnd)}");
        return true;
    }

    private void Draw()
    {
        var (rect, dpi) = _placed;
        if (rect.Width == 0) return;
        if (Native.IsWindow(_hwnd))
            CompositionSurface.Update(ref _surface, _hwnd, TextRenderer.Draw(Config, _text, _picture, rect.Width, rect.Height, dpi), rect.Width, rect.Height);
        DrawFront();
    }

    private void DrawFront()
    {
        if (_front is not { } front) return;
        var r = front.Rect;
        front.Show(TextRenderer.Draw(Config, _text, _picture, r.Width, r.Height, _placed.Dpi, _editing ? Name : null, _selected), r.Width, r.Height);
    }

    /// <summary>After the graphics device was replaced, everything has to be drawn again.</summary>
    public void RedrawIfLost()
    {
        if (_surface is not { Valid: true } || _front is { Valid: false }) Draw();
    }

    // ── In front of everything ──

    public void ShowFront(bool editing, Action? click = null)
    {
        _editing = editing;
        if (_placed.Rect.Width == 0) return;
        _front?.Dispose();
        _front = new FrontWindow(_placed.Rect);
        if (editing)
        {
            _front.MouseDown = BeginDrag;
            _front.MouseMove = Drag;
            _front.MouseUp = EndDrag;
            _front.Cursor = () => OnGrip() ? Native.IDC_SIZENWSE : Native.IDC_SIZEALL;
        }
        else _front.MouseDown = click;
        DrawFront();
        _front.Fade(1, () => Native.ShowWindow(_hwnd, Native.SW_HIDE)); // otherwise it would shine through
    }

    public void HideFront()
    {
        if (_front is not { } front) return;
        EndDrag();
        _front = null;
        _editing = _selected = false;
        front.MouseDown = front.MouseMove = front.MouseUp = null;
        Native.ShowWindow(_hwnd, Native.SW_SHOWNA);
        front.Fade(0, front.Dispose);
    }

    public bool InFront => _front != null;

    public bool Selected
    {
        set { if (_selected != value) { _selected = value; DrawFront(); } }
    }

    private bool OnGrip()
    {
        if (Config.FitsOutput) return false;
        if (_drag is { } drag) return drag.Resize;
        Native.GetCursorPos(out var mouse);
        var grip = TextRenderer.Grip * _placed.Dpi / 96;
        return _front is { } f && mouse.X >= f.Rect.Right - grip && mouse.Y >= f.Rect.Bottom - grip;
    }

    private void BeginDrag()
    {
        var resize = OnGrip();
        Native.GetCursorPos(out var mouse);
        Clicked?.Invoke(this);
        if (_front != null) _drag = (mouse, _front.Rect, resize);
    }

    private void Drag()
    {
        if (_drag is not { } drag || _front == null) return;
        Native.GetCursorPos(out var mouse);
        int dx = mouse.X - drag.Mouse.X, dy = mouse.Y - drag.Mouse.Y;
        var scale = _placed.Dpi / 96.0;
        var rect = drag.Resize
            ? drag.Rect with
            {
                Width = Math.Max((int)(MinWidth * scale), drag.Rect.Width + dx),
                Height = Math.Max((int)(MinHeight * scale), drag.Rect.Height + dy),
            }
            : drag.Rect with { X = drag.Rect.X + dx, Y = drag.Rect.Y + dy };
        if (rect == _front.Rect) return;
        _front.Move(rect);
        if (drag.Resize) DrawFront();
    }

    private void EndDrag()
    {
        if (_drag is not { } drag || _front == null) return;
        _drag = null;
        var rect = _front.Rect;
        if (rect == drag.Rect) { Place("clicked"); return; } // the output may have changed in the meantime

        // the display that contains the center, and the nearest anchor on it
        var displays = Native.Displays();
        int cx = rect.X + rect.Width / 2, cy = rect.Y + rect.Height / 2;
        var screen = displays.FindIndex(d => d.Bounds.Contains(cx, cy));
        if (screen < 0) screen = Config.Screen >= 0 && Config.Screen < displays.Count ? Config.Screen : 0;
        if (displays.Count == 0) return;
        var display = displays[screen];

        var config = Config;
        var oldScale = _placed.Dpi / 96.0;
        if (drag.Resize) config = config with { Width = Math.Round(rect.Width / oldScale), Height = Math.Round(rect.Height / oldScale) };
        var scale = display.Dpi / 96.0; // the same size on a display with another scaling
        var (width, height) = config.FitsOutput ? (rect.Width / oldScale, rect.Height / oldScale) : (config.Width, config.Height);
        rect = rect with { Width = (int)Math.Round(width * scale), Height = (int)Math.Round(height * scale) };
        var anchor = AnchorPoint.Nearest(rect, display.Work);
        var (x, y) = anchor.Offsets(rect, scale, display.Work);
        rect = anchor.Place(x, y, width, height, scale, display.Work); // keeps it on the display
        (x, y) = anchor.Offsets(rect, scale, display.Work);
        Moved?.Invoke(this, config with { Anchor = anchor.Name, X = x, Y = y, Screen = screen });
    }

    private void CloseWindow()
    {
        _surface?.Dispose();
        _surface = null;
        if (Native.IsWindow(_hwnd)) Native.DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer?.Stop();
        _drag = null;
        _front?.Dispose();
        _front = null;
        CloseWindow();
    }
}
