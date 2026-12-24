using System.Runtime.InteropServices;

namespace Gklets;

/// <summary>
/// Shows a bitmap with per-pixel transparency in a window, using DirectComposition.
/// The COM interfaces are called through their vtables, which keeps this free of dependencies.
/// </summary>
internal sealed unsafe class CompositionSurface : IDisposable
{
    private static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IidCompositionDevice = new("c37ea93a-e7aa-450d-b16f-9746cb0407f3");
    private static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private const int DriverHardware = 1, DriverWarp = 5;
    private const uint BgraSupport = 0x20;
    private const int FormatBgra8 = 87, AlphaPremultiplied = 1;

    private void* _d3d, _context, _dxgi, _device, _target, _visual, _surface;
    private int _width, _height;

    [StructLayout(LayoutKind.Sequential)]
    private struct Box { public uint Left, Top, Front, Right, Bottom, Back; }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(void* adapter, int driver, IntPtr software, uint flags,
        void* levels, uint levelCount, uint sdk, void** device, int* level, void** context);

    [DllImport("dcomp.dll")]
    private static extern int DCompositionCreateDevice(void* dxgi, Guid* iid, void** device);

    public CompositionSurface(IntPtr hwnd)
    {
        try
        {
            void* p;
            fixed (void** d3d = &_d3d, context = &_context)
            {
                var hr = D3D11CreateDevice(null, DriverHardware, 0, BgraSupport, null, 0, 7, d3d, null, context);
                if (hr < 0) Check(D3D11CreateDevice(null, DriverWarp, 0, BgraSupport, null, 0, 7, d3d, null, context), "D3D11CreateDevice");
            }
            var iid = IidDxgiDevice;
            Check(((delegate* unmanaged<void*, Guid*, void**, int>)Method(_d3d, 0))(_d3d, &iid, &p), "IDXGIDevice");
            _dxgi = p;
            iid = IidCompositionDevice;
            Check(DCompositionCreateDevice(_dxgi, &iid, &p), "DCompositionCreateDevice");
            _device = p;
            Check(((delegate* unmanaged<void*, IntPtr, int, void**, int>)Method(_device, 6))(_device, hwnd, 1, &p), "CreateTargetForHwnd");
            _target = p;
            Check(((delegate* unmanaged<void*, void**, int>)Method(_device, 7))(_device, &p), "CreateVisual");
            _visual = p;
            Check(((delegate* unmanaged<void*, void*, int>)Method(_target, 3))(_target, _visual), "SetRoot");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Shows premultiplied BGRA pixels (WPF: PixelFormats.Pbgra32). Throws when the graphics device is lost.</summary>
    public void Update(byte[] pixels, int width, int height)
    {
        void* p;
        if (_surface == null || width != _width || height != _height)
        {
            Release(ref _surface);
            Check(((delegate* unmanaged<void*, uint, uint, int, int, void**, int>)Method(_device, 8))
                (_device, (uint)width, (uint)height, FormatBgra8, AlphaPremultiplied, &p), "CreateSurface");
            _surface = p;
            (_width, _height) = (width, height);
            Check(((delegate* unmanaged<void*, void*, int>)Method(_visual, 15))(_visual, _surface), "SetContent");
        }

        Native.POINT offset;
        var iid = IidTexture2D;
        Check(((delegate* unmanaged<void*, void*, Guid*, void**, Native.POINT*, int>)Method(_surface, 3))
            (_surface, null, &iid, &p, &offset), "BeginDraw");
        var box = new Box
        {
            Left = (uint)offset.X, Top = (uint)offset.Y, Front = 0,
            Right = (uint)(offset.X + width), Bottom = (uint)(offset.Y + height), Back = 1,
        };
        fixed (byte* data = pixels)
            ((delegate* unmanaged<void*, void*, uint, Box*, void*, uint, uint, void>)Method(_context, 48))
                (_context, p, 0, &box, data, (uint)width * 4, 0);
        Marshal.Release((IntPtr)p);
        Check(((delegate* unmanaged<void*, int>)Method(_surface, 4))(_surface), "EndDraw");
        Check(((delegate* unmanaged<void*, int>)Method(_device, 3))(_device), "Commit");
    }

    public void Dispose()
    {
        Release(ref _surface);
        Release(ref _visual);
        Release(ref _target);
        Release(ref _device);
        Release(ref _dxgi);
        Release(ref _context);
        Release(ref _d3d);
    }

    private static void* Method(void* instance, int index) => (*(void***)instance)[index];

    private static void Release(ref void* instance)
    {
        if (instance != null) Marshal.Release((IntPtr)instance);
        instance = null;
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException($"{what} failed: 0x{hr:X8}", hr);
    }
}
