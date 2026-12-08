namespace CedroModernDock.Infrastructure.Windows.Native;

using System;
using System.Text;

/// <summary>
/// Applies dock-specific Win32 window behavior that Avalonia alone cannot provide:
/// <list type="bullet">
/// <item><b>WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW</b> — the dock never steals focus
/// and never appears in the taskbar or Alt-Tab cycle.</item>
/// <item><b>Window layer</b> — the dock either lives on the desktop icons
/// window or floats above ordinary windows as an independent topmost popup.</item>
/// <item><b>Subclass</b> — defense in depth: intercepts minimize commands
/// (SC_MINIMIZE, SIZE_MINIMIZED) in case a shell path minimizes it anyway.</item>
/// </list>
/// </summary>
public sealed class DockWindowBehavior : IDisposable
{
    private IntPtr _hwnd;
    private readonly Action<string>? _onStatus;
    private SubclassProc? _subclassProc; // kept alive to prevent GC of the native callback
    private bool _subclassed;
    private bool? _alwaysOnTop;
    private bool _changingLayer;

    public IntPtr DesktopParent { get; private set; }
    public event EventHandler? InteractiveMoveStarted;
    public event EventHandler? InteractiveMoveCompleted;

    public DockWindowBehavior(IntPtr hwnd, Action<string>? onStatus = null)
    {
        _hwnd = hwnd;
        _onStatus = onStatus;
    }

    public void Apply(bool alwaysOnTop = false)
    {
        if (_hwnd == IntPtr.Zero)
        {
            _onStatus?.Invoke("ERROR: HWND is zero — window not opened yet?");
            return;
        }

        ApplyExtendedStyles();
        SetAlwaysOnTop(alwaysOnTop);
        if (_subclassed) return;

        // Store the delegate in a field so it is not garbage-collected while
        // the native subclass is active (would cause a crash on next message).
        _subclassProc = new SubclassProc(HandleMessage);
        _subclassed = Comctl32.SetWindowSubclass(_hwnd, _subclassProc, UIntPtr.Zero, IntPtr.Zero);

        _onStatus?.Invoke($"HWND=0x{_hwnd:X} | Subclass={(_subclassed ? "OK" : "FAIL")}");
    }

    private void ApplyExtendedStyles()
    {
        IntPtr exStylePtr = User32.GetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE);
        int exStyle = exStylePtr.ToInt32();

        exStyle |= Win32Constants.WS_EX_NOACTIVATE | Win32Constants.WS_EX_TOOLWINDOW;
        exStyle &= ~Win32Constants.WS_EX_APPWINDOW; // remove taskbar entry

        User32.SetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    /// <summary>
    /// Changes the native layer without taking focus or moving the dock. A
    /// desktop parent's client origin can be on a negative-coordinate monitor.
    /// </summary>
    public void SetAlwaysOnTop(bool enabled)
    {
        if (_hwnd == IntPtr.Zero || _changingLayer || _alwaysOnTop == enabled) return;

        IntPtr desktop = enabled ? IntPtr.Zero : FindDesktopWindow();
        if (!enabled && desktop == IntPtr.Zero)
        {
            _onStatus?.Invoke("Could not find the desktop icons window");
            return;
        }

        IntPtr shell = User32.GetDesktopWindow();
        IntPtr expectedParent = enabled ? shell : desktop;
        IntPtr oldParent = User32.GetAncestor(_hwnd, Win32Constants.GA_PARENT);
        if (!User32.GetWindowRect(_hwnd, out var rect)) return;
        var origin = new POINT { X = rect.Left, Y = rect.Top };
        if (!enabled && !User32.ScreenToClient(desktop, ref origin)) return;

        const uint flags = Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOACTIVATE;
        _changingLayer = true;
        try
        {
            if (oldParent != expectedParent)
            {
                // Demote the standalone popup before putting it back among the desktop children.
                if (_alwaysOnTop == true && !User32.SetWindowPos(_hwnd, Win32Constants.HWND_NOTOPMOST,
                        0, 0, 0, 0, flags | Win32Constants.SWP_NOMOVE)) return;
                User32.SetParent(_hwnd, desktop);
                if (User32.GetAncestor(_hwnd, Win32Constants.GA_PARENT) != expectedParent)
                {
                    if (_alwaysOnTop == true)
                        User32.SetWindowPos(_hwnd, Win32Constants.HWND_TOPMOST, 0, 0, 0, 0,
                            flags | Win32Constants.SWP_NOMOVE);
                    _onStatus?.Invoke("Could not change the dock window parent");
                    return;
                }
            }

            DesktopParent = desktop;
            if (User32.SetWindowPos(_hwnd, enabled ? Win32Constants.HWND_TOPMOST : IntPtr.Zero,
                    origin.X, origin.Y, 0, 0, flags))
                _alwaysOnTop = enabled;
            else
            {
                _alwaysOnTop = null;
                _onStatus?.Invoke("Could not restore the dock position on its new layer");
            }
        }
        finally { _changingLayer = false; }
    }

    /// <summary>
    /// Locates the desktop window that hosts the desktop icons: the WorkerW
    /// containing a SHELLDLL_DefView child (created on demand by Progman).
    /// Falls back to Progman itself when no such WorkerW exists.
    /// </summary>
    private static IntPtr FindDesktopWindow()
    {
        IntPtr progman = User32.FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
            return IntPtr.Zero;

        // Ask Progman to create the icons WorkerW if it does not exist yet.
        User32.SendMessageTimeout(progman, Win32Constants.WM_PROGMAN_CREATE_DESKTOP,
            IntPtr.Zero, IntPtr.Zero, Win32Constants.SMTO_ABORTIFHUNG, 1000, out _);

        IntPtr workerW = FindWorkerWWithIcons();
        return workerW != IntPtr.Zero ? workerW : progman;
    }

    private static IntPtr FindWorkerWWithIcons()
    {
        IntPtr found = IntPtr.Zero;
        User32.EnumWindows((hWnd, _) =>
        {
            var className = new StringBuilder(256);
            User32.GetClassName(hWnd, className, className.Capacity);
            if (className.ToString() == "WorkerW" &&
                User32.FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private IntPtr HandleMessage(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
        UIntPtr uIdSubclass, IntPtr dwRefData)
    {
        if (uMsg == Win32Constants.WM_ENTERSIZEMOVE)
            InteractiveMoveStarted?.Invoke(this, EventArgs.Empty);
        else if (uMsg == Win32Constants.WM_EXITSIZEMOVE)
            InteractiveMoveCompleted?.Invoke(this, EventArgs.Empty);

        // 1. Block explicit minimize (SC_MINIMIZE) — covers normal "Minimize"
        //    clicks and Win+D "Show Desktop" (which sends SC_MINIMIZE).
        if (uMsg == Win32Constants.WM_SYSCOMMAND)
        {
            int command = wParam.ToInt32() & 0xFFF0;
            if (command == Win32Constants.SC_MINIMIZE)
            {
                _onStatus?.Invoke("Blocked SC_MINIMIZE");
                return IntPtr.Zero; // swallow the message; do not minimize
            }
        }

        // 2. Win+D may also minimize windows through other paths. If we receive
        //    WM_SIZE with SIZE_MINIMIZED, undo it so the dock stays on the desktop.
        if (uMsg == Win32Constants.WM_SIZE && wParam.ToInt32() == Win32Constants.SIZE_MINIMIZED)
        {
            User32.ShowWindow(_hwnd, Win32Constants.SW_SHOWNOACTIVATE);
            _onStatus?.Invoke("Restored from SIZE_MINIMIZED (Win+D defense)");
        }

        return Comctl32.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_subclassed && _subclassProc != null && _hwnd != IntPtr.Zero)
        {
            Comctl32.RemoveWindowSubclass(_hwnd, _subclassProc, UIntPtr.Zero);
            _subclassed = false;
        }

        _subclassProc = null;
        _hwnd = IntPtr.Zero;
    }
}
