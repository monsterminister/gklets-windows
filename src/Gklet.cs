using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Gklets;

/// <summary>Position and size in device-independent units. Negative x/y count from the right/bottom edge.</summary>
internal readonly record struct Placement(double X, double Y, double Width, double Height);

/// <summary>
/// One transparent text window that lives between the wallpaper and the desktop icons.
///
/// It is a bare Win32 child window. WPF lays out and draws the text into a bitmap, DirectComposition
/// shows it. A normal transparent WPF window does not work here: it relies on UpdateLayeredWindow,
/// and Windows does not display such windows inside the desktop (seen on Windows 11 26H2).
/// </summary>
internal sealed class Gklet(Placement placement)
{
    private DesktopLayer? _layer;
    private IntPtr _hwnd;
    private CompositionSurface? _surface;
    private string _content = "…";
    private (int X, int Y, int W, int H, uint Dpi) _placed;

    public string Content
    {
        get => _content;
        set { if (value != _content) { _content = value; Draw(); } }
    }

    /// <summary>Checks that the window still sits where it should and repairs whatever is wrong.</summary>
    public void Ensure(string reason)
    {
        if (_layer == null || !_layer.Holds(_hwnd))
        {
            var layer = DesktopLayer.Find();
            if (layer == null) { Log.Write($"{reason}: no desktop found, will retry"); return; }
            _layer = layer;
            _placed = default;

            if (!Native.IsWindow(_hwnd) || Native.GetParent(_hwnd) != layer.Parent)
            {
                Close();
                _hwnd = Native.CreateDesktopChild(layer.Parent);
                Log.Write($"{reason}: created {_hwnd:X} in {layer}, error={Marshal.GetLastWin32Error()}");
                if (_hwnd == IntPtr.Zero) return;
            }
            else Log.Write($"{reason}: wrong z-order, repairing");
        }
        Place(reason);
    }

    public void Close()
    {
        _surface?.Dispose();
        _surface = null;
        if (Native.IsWindow(_hwnd)) Native.DestroyWindow(_hwnd);
        _hwnd = IntPtr.Zero;
    }

    private void Place(string reason)
    {
        var monitor = Native.MonitorFromPoint(default, Native.MONITOR_DEFAULTTOPRIMARY);
        var info = new Native.MONITORINFO { Size = Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref info)) return;
        Native.GetDpiForMonitor(monitor, 0, out var dpi, out _);
        var scale = dpi / 96.0;

        int w = (int)Math.Round(placement.Width * scale), h = (int)Math.Round(placement.Height * scale);
        int x = (int)(placement.X * scale) + (placement.X >= 0 ? info.Work.Left : info.Work.Right - w);
        int y = (int)(placement.Y * scale) + (placement.Y >= 0 ? info.Work.Top : info.Work.Bottom - h);
        var point = new Native.POINT { X = x, Y = y };
        Native.ScreenToClient(_layer!.Parent, ref point);

        var next = (point.X, point.Y, w, h, dpi);
        if (next == _placed) return;
        _placed = next;
        Draw();
        var ok = Native.SetWindowPos(_hwnd, _layer.InsertAfter, point.X, point.Y, w, h,
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        Log.Write($"{reason}: placed at {next}, ok={ok}, holds={_layer.Holds(_hwnd)}");
    }

    private void Draw()
    {
        if (_placed.W == 0 || !Native.IsWindow(_hwnd)) return;

        var root = new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)),
            Child = new TextBlock
            {
                Text = _content,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 15,
                Foreground = Brushes.White,
                Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.8 },
            },
        };
        var size = new Size(placement.Width, placement.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        var bitmap = new RenderTargetBitmap(_placed.W, _placed.H, _placed.Dpi, _placed.Dpi, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var pixels = new byte[_placed.W * _placed.H * 4];
        bitmap.CopyPixels(pixels, _placed.W * 4, 0);

        // The graphics device can get lost (driver update, sleep): start over once with a new one.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                _surface ??= new CompositionSurface(_hwnd);
                _surface.Update(pixels, _placed.W, _placed.H);
                return;
            }
            catch (COMException e)
            {
                Log.Write($"draw: {e.Message}");
                _surface?.Dispose();
                _surface = null;
            }
        }
    }
}
