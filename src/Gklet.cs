using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Gklets;

/// <summary>
/// One widget: runs its command regularly and shows the output between wallpaper and desktop icons.
///
/// The window is a bare Win32 child window. WPF lays out and draws the text into a bitmap,
/// DirectComposition shows it. A normal transparent WPF window does not work here: it relies on
/// UpdateLayeredWindow, and Windows does not display such windows inside the desktop (seen on
/// Windows 11 26H2).
/// </summary>
internal sealed class Gklet : IDisposable
{
    private readonly GkletConfig _config;
    private readonly ShellHost _shell;
    private readonly DispatcherTimer? _timer;
    private DesktopLayer? _layer;
    private IntPtr _hwnd;
    private CompositionSurface? _surface;
    private string _text;
    private bool _running, _disposed;
    private (PixelRect Rect, int Dpi) _placed;

    public string Name { get; }

    /// <param name="fixedText">Shown instead of running a command, for messages.</param>
    public Gklet(GkletConfig config, string name, ShellHost shell, string? fixedText = null)
    {
        _config = config;
        _shell = shell;
        _text = fixedText ?? "…";
        Name = name;
        Ensure("start");
        if (fixedText != null || string.IsNullOrWhiteSpace(config.Command)) return;

        Refresh();
        if (config.Interval <= 0) return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(config.Interval, 0.5, 86400)) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    private async void Refresh()
    {
        if (_running) return; // the last run is not finished yet
        _running = true;
        var started = Environment.TickCount64;
        var timeout = TimeSpan.FromSeconds(Math.Min(_config.Timeout, 86400));
        var output = await Task.Run(() => _shell.RunAsync(_config.Command!, timeout));
        _running = false;
        if (_disposed) return;

        var text = TextRenderer.Clean(output);
        Log.Write($"{Name}: {Environment.TickCount64 - started} ms, \"{text.ReplaceLineEndings("|")}\"");
        if (text == _text) return;
        _text = text;
        Draw();
    }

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

    private void Place(string reason)
    {
        var displays = Native.Displays();
        if (displays.Count == 0) return;
        // a display that is not connected: use the main display
        var display = displays[_config.Screen >= 0 && _config.Screen < displays.Count ? _config.Screen : 0];
        AnchorPoint.TryParse(_config.Anchor, out var anchor);
        var rect = anchor.Place(_config.X, _config.Y, _config.Width, _config.Height, display.Dpi / 96.0, display.Work);
        if ((rect, display.Dpi) == _placed) return;

        _placed = (rect, display.Dpi);
        Draw();
        var point = new Native.POINT { X = rect.X, Y = rect.Y };
        Native.ScreenToClient(_layer!.Parent, ref point);
        var ok = Native.SetWindowPos(_hwnd, _layer.InsertAfter, point.X, point.Y, rect.Width, rect.Height,
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        Log.Write($"{Name}: {reason}: placed at {rect}, dpi={display.Dpi}, ok={ok}, holds={_layer.Holds(_hwnd)}");
    }

    private void Draw()
    {
        var (rect, dpi) = _placed;
        if (rect.Width == 0 || !Native.IsWindow(_hwnd)) return;
        var pixels = TextRenderer.Draw(_config, _text, rect.Width, rect.Height, dpi);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (_surface is { Valid: false }) { _surface.Dispose(); _surface = null; }
                _surface ??= new CompositionSurface(_hwnd);
                _surface.Update(pixels, rect.Width, rect.Height);
                return;
            }
            catch (COMException e)
            {
                Log.Write($"{Name}: draw: {e.Message}");
                _surface?.Dispose();
                _surface = null;
                CompositionDevice.Reset();
            }
        }
    }

    /// <summary>After the graphics device was replaced, everything has to be drawn again.</summary>
    public void RedrawIfLost()
    {
        if (_surface is not { Valid: true }) Draw();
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
        CloseWindow();
    }
}
