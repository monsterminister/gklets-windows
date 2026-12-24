using System.Runtime.InteropServices;

namespace Gklets;

/// <summary>
/// The graphics device behind all Gklets, using DirectComposition. The COM interfaces are called
/// through their vtables, which keeps this free of dependencies.
/// </summary>
internal sealed unsafe class CompositionDevice : IDisposable
{
    private static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IidCompositionDevice = new("c37ea93a-e7aa-450d-b16f-9746cb0407f3");

    private const int DriverHardware = 1, DriverWarp = 5;
    private const uint BgraSupport = 0x20;

    private static CompositionDevice? _shared;

    /// <summary>Created on first use. UI thread only.</summary>
    public static CompositionDevice Shared => _shared ??= new CompositionDevice();

    /// <summary>Call when the device got lost (driver update, sleep): the next use creates a new one.</summary>
    public static void Reset()
    {
        _shared?.Dispose();
        _shared = null;
    }

    private void* _d3d, _context, _dxgi, _device;

    public void* Context => _context;
    public void* Device => _device;

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(void* adapter, int driver, IntPtr software, uint flags,
        void* levels, uint levelCount, uint sdk, void** device, int* level, void** context);

    [DllImport("dcomp.dll")]
    private static extern int DCompositionCreateDevice(void* dxgi, Guid* iid, void** device);

    private CompositionDevice()
    {
        try
        {
            void* p;
            fixed (void** d3d = &_d3d, context = &_context)
            {
                var hr = D3D11CreateDevice(null, DriverHardware, 0, BgraSupport, null, 0, 7, d3d, null, context);
                if (hr < 0) Com.Check(D3D11CreateDevice(null, DriverWarp, 0, BgraSupport, null, 0, 7, d3d, null, context), "D3D11CreateDevice");
            }
            var iid = IidDxgiDevice;
            Com.Check(((delegate* unmanaged<void*, Guid*, void**, int>)Com.Method(_d3d, 0))(_d3d, &iid, &p), "IDXGIDevice");
            _dxgi = p;
            iid = IidCompositionDevice;
            Com.Check(DCompositionCreateDevice(_dxgi, &iid, &p), "DCompositionCreateDevice");
            _device = p;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        Com.Release(ref _device);
        Com.Release(ref _dxgi);
        Com.Release(ref _context);
        Com.Release(ref _d3d);
    }
}

/// <summary>Shows a bitmap with per-pixel transparency in one window.</summary>
internal sealed unsafe class CompositionSurface : IDisposable
{
    private static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    private const int FormatBgra8 = 87, AlphaPremultiplied = 1;

    private readonly CompositionDevice _owner = CompositionDevice.Shared;
    private void* _target, _visual, _surface;
    private int _width, _height;

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }

    public CompositionSurface(IntPtr hwnd)
    {
        try
        {
            void* p;
            var device = _owner.Device;
            Com.Check(((delegate* unmanaged<void*, IntPtr, int, void**, int>)Com.Method(device, 6))(device, hwnd, 1, &p), "CreateTargetForHwnd");
            _target = p;
            Com.Check(((delegate* unmanaged<void*, void**, int>)Com.Method(device, 7))(device, &p), "CreateVisual");
            _visual = p;
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Method(_target, 3))(_target, _visual), "SetRoot");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>False once the shared device was replaced; then a new surface is needed.</summary>
    public bool Valid => ReferenceEquals(_owner, CompositionDevice.Shared);

    /// <summary>
    /// Shows pixels in a window; creates the surface if there is none yet and starts over once if the
    /// graphics device got lost.
    /// </summary>
    public static void Update(ref CompositionSurface? surface, IntPtr hwnd, byte[] pixels, int width, int height)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (surface is { Valid: false }) { surface.Dispose(); surface = null; }
                surface ??= new CompositionSurface(hwnd);
                surface.Update(pixels, width, height);
                return;
            }
            catch (COMException e)
            {
                Log.Write($"draw: {e.Message}");
                surface?.Dispose();
                surface = null;
                CompositionDevice.Reset();
            }
        }
    }

    /// <summary>Shows premultiplied BGRA pixels (WPF: PixelFormats.Pbgra32). Throws when the graphics device is lost.</summary>
    private void Update(byte[] pixels, int width, int height)
    {
        void* p;
        if (_surface == null || width != _width || height != _height)
        {
            Com.Release(ref _surface);
            Com.Check(((delegate* unmanaged<void*, uint, uint, int, int, void**, int>)Com.Method(_owner.Device, 8))
                (_owner.Device, (uint)width, (uint)height, FormatBgra8, AlphaPremultiplied, &p), "CreateSurface");
            _surface = p;
            (_width, _height) = (width, height);
            Com.Check(((delegate* unmanaged<void*, void*, int>)Com.Method(_visual, 15))(_visual, _surface), "SetContent");
        }

        Native.POINT offset;
        var iid = IidTexture2D;
        Com.Check(((delegate* unmanaged<void*, void*, Guid*, void**, Native.POINT*, int>)Com.Method(_surface, 3))
            (_surface, null, &iid, &p, &offset), "BeginDraw");
        var box = new Box
        {
            Left = (uint)offset.X, Top = (uint)offset.Y, Front = 0,
            Right = (uint)(offset.X + width), Bottom = (uint)(offset.Y + height), Back = 1,
        };
        fixed (byte* data = pixels)
            ((delegate* unmanaged<void*, void*, uint, Box*, void*, uint, uint, void>)Com.Method(_owner.Context, 48))
                (_owner.Context, p, 0, &box, data, (uint)width * 4, 0);
        Marshal.Release((IntPtr)p);
        Com.Check(((delegate* unmanaged<void*, int>)Com.Method(_surface, 4))(_surface), "EndDraw");
        Com.Check(((delegate* unmanaged<void*, int>)Com.Method(_owner.Device, 3))(_owner.Device), "Commit");
    }

    public void Dispose()
    {
        Com.Release(ref _surface);
        Com.Release(ref _visual);
        Com.Release(ref _target);
    }
}

internal static unsafe class Com
{
    public static void* Method(void* instance, int index) => (*(void***)instance)[index];

    public static void Release(ref void* instance)
    {
        if (instance != null) Marshal.Release((IntPtr)instance);
        instance = null;
    }

    public static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException($"{what} failed: 0x{hr:X8}", hr);
    }
}
