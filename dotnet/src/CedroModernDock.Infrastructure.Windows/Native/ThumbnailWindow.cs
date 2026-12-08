using System;
using System.Runtime.InteropServices;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>
/// A small borderless, click-through top-level window that hosts a single
/// DWM thumbnail. DWM thumbnails composite above the host window's own content
/// and ignore window regions, so rounded corners are achieved with
/// DWMWA_WINDOW_CORNER_PREFERENCE (Win11 DWM corner rounding), which clips the
/// thumbnail at the composition level.
/// </summary>
public sealed class ThumbnailWindow : IDisposable
{
    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;
    private const string ClassName = "CedroDockThumbnailWindow";

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    private static readonly IntPtr _hInstance = Kernel32.GetModuleHandle(null);

    private static readonly WndProc WndProcImpl = (hwnd, msg, wParam, lParam) =>
    {
        if (msg == WM_NCHITTEST)
            return new IntPtr(HTTRANSPARENT);
        return User32.DefWindowProc(hwnd, msg, wParam, lParam);
    };

    private static readonly nint WndProcPtr = Marshal.GetFunctionPointerForDelegate(WndProcImpl);

    private IntPtr _hwnd;
    private IntPtr _thumb;
    private int _x, _y, _width, _height;

    public IntPtr Handle => _hwnd;

    /// <summary>Current screen rect in physical pixels (updated by ctor and Move).</summary>
    public (int X, int Y, int Width, int Height) ScreenRect => (_x, _y, _width, _height);

    /// <summary>True when the physical screen point is inside this window's rect.</summary>
    public bool ContainsPoint(int x, int y) =>
        x >= _x && x < _x + _width && y >= _y && y < _y + _height;

    static ThumbnailWindow()
    {
        var wc = new WNDCLASS
        {
            lpfnWndProc = WndProcPtr,
            hInstance = _hInstance,
            lpszClassName = ClassName,
            hbrBackground = IntPtr.Zero
        };
        User32.RegisterClass(wc);
    }

    /// <summary>
    /// Creates a click-through thumbnail window for <paramref name="sourceHwnd"/>,
    /// with no DWM border. <paramref name="rounding"/> is the desired corner radius
    /// in pixels (same value the popup rows use): DWM clips the thumbnail at the
    /// nearest supported preset (square, small ~4px or standard ~8px), so very
    /// small dock roundings yield nearly square previews instead of the fixed 8px.
    /// </summary>
    public ThumbnailWindow(IntPtr sourceHwnd, int x, int y, int width, int height, int rounding = 8,
        IntPtr owner = default, byte opacity = 255)
    {
        _x = x; _y = y; _width = width; _height = height;
        _hwnd = User32.CreateWindowEx(
            (uint)(Win32Constants.WS_EX_TOOLWINDOW | Win32Constants.WS_EX_NOACTIVATE),
            ClassName, "",
            Win32Constants.WS_POPUP,
            x, y, width, height, owner, IntPtr.Zero, _hInstance, IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException("Failed to create thumbnail window");

        int corner = rounding switch
        {
            <= 2 => DWMWCP_DONOTROUND,
            <= 5 => DWMWCP_ROUNDSMALL,
            _ => DWMWCP_ROUND
        };
        DwmThumbnailInterop.SetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, corner);

        try
        {
            if (!DwmThumbnailInterop.Register(_hwnd, sourceHwnd, out _thumb))
                throw new InvalidOperationException("Failed to register DWM thumbnail");
            if (!DwmThumbnailInterop.QuerySourceSize(_thumb, out var size) || size.Cx <= 0 || size.Cy <= 0)
                throw new InvalidOperationException("DWM thumbnail source is unavailable");
            var rect = new DwmThumbnailInterop.RECT { Right = width, Bottom = height };
            if (!DwmThumbnailInterop.Update(_thumb, rect, opacity))
                throw new InvalidOperationException("Failed to configure DWM thumbnail");
            if (!User32.SetWindowPos(_hwnd, Win32Constants.HWND_TOPMOST, x, y, width, height,
                    Win32Constants.SWP_NOACTIVATE | Win32Constants.SWP_SHOWWINDOW))
                throw new InvalidOperationException("Failed to show thumbnail window");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Move(int x, int y)
    {
        _x = x; _y = y;
        User32.SetWindowPos(_hwnd, Win32Constants.HWND_TOPMOST, x, y, 0, 0,
            Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Fades the live image without changing its destination window's redirection surface.
    /// </summary>
    public bool SetOpacity(byte alpha) => DwmThumbnailInterop.SetOpacity(_thumb, alpha);

    public void Dispose()
    {
        if (_thumb != IntPtr.Zero)
        {
            DwmThumbnailInterop.Unregister(_thumb);
            _thumb = IntPtr.Zero;
        }
        if (_hwnd != IntPtr.Zero)
        {
            User32.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
    }
}
