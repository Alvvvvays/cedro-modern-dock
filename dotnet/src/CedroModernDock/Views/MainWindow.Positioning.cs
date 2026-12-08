using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private bool _movingDock;
    private bool _placementQueued;

    private void StartDockPositioning()
    {
        if (_dockBehavior is not null)
        {
            _dockBehavior.InteractiveMoveStarted += OnDockMoveStarted;
            _dockBehavior.InteractiveMoveCompleted += OnDockMoveCompleted;
        }
        Screens.Changed += OnDockScreensChanged;
        SizeChanged += OnDockSizeChanged;
        ScalingChanged += OnDockScaleChanged;
        QueueDockPlacement();
    }

    private void StopDockPositioning()
    {
        Screens.Changed -= OnDockScreensChanged;
        SizeChanged -= OnDockSizeChanged;
        ScalingChanged -= OnDockScaleChanged;
        if (_dockBehavior is not null)
        {
            _dockBehavior.InteractiveMoveStarted -= OnDockMoveStarted;
            _dockBehavior.InteractiveMoveCompleted -= OnDockMoveCompleted;
        }
    }

    private void OnDockScreensChanged(object? sender, EventArgs e)
    {
        HidePreview();
        QueueDockPlacement();
    }

    private void OnDockSizeChanged(object? sender, SizeChangedEventArgs e) => QueueDockPlacement();

    private void OnDockScaleChanged(object? sender, EventArgs e) => QueueDockPlacement();

    private void QueueDockPlacement()
    {
        if (_placementQueued || _movingDock) return;
        _placementQueued = true;
        // SizeToContent and WM_DPICHANGED can change the geometry after a move.
        // Reconcile against the selected monitor once the arrangement settles.
        Dispatcher.UIThread.Post(() =>
        {
            _placementQueued = false;
            if (_dockBehavior is not null && !_movingDock)
                ApplyDockPosition(force: true);
        }, DispatcherPriority.Loaded);
    }

    private void ApplyDockPosition(bool force = false)
    {
        if (_appServices == null) return;
        ConfigureDiscreetMode();
        var positioning = _appServices.PositioningService;
        if (!force && positioning.IsDynamicPositioning()) return;

        DockScreen? screen = positioning.SelectScreen(Screens.All.Select(ToDockScreen).ToArray());
        double scale = screen?.Scale ?? RenderScaling;
        double headroom = DockBar.Margin.Left;
        var bar = DockBar.Bounds.Size;
        if (bar.Width <= 0 || bar.Height <= 0) return;
        if (screen is { } monitor)
            positioning.RememberLegacyScreen(monitor);
        var (x, y) = positioning.ResolvePosition(bar.Width * scale, bar.Height * scale, screen);
        var offset = (int)Math.Round(headroom * scale);
        MoveDockToScreen(new PixelPoint((int)x - offset, (int)y - offset));
    }

    private void MoveDockToScreen(PixelPoint position)
    {
        var hwnd = this.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) return;
        if (User32.GetWindowRect(hwnd, out var rect) && rect.Left == position.X && rect.Top == position.Y)
            return;
        var point = new POINT { X = position.X, Y = position.Y };
        // Explorer's desktop host may start at a negative virtual-screen
        // origin. SetWindowPos expects parent-client coordinates for this host.
        var parent = _dockBehavior?.DesktopParent ?? IntPtr.Zero;
        if (parent != IntPtr.Zero && !User32.ScreenToClient(parent, ref point))
            return;
        User32.SetWindowPos(hwnd, IntPtr.Zero, point.X, point.Y, 0, 0,
            Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOZORDER | Win32Constants.SWP_NOACTIVATE);
    }

    private static DockScreen ToDockScreen(Screen screen)
    {
        var area = screen.WorkingArea;
        var monitorId = WindowsScreenBoundsProvider.GetMonitorId(area.X + area.Width / 2, area.Y + area.Height / 2);
        return new DockScreen(monitorId, new ScreenBounds(area.X, area.Y, area.Width, area.Height),
            screen.Scaling, screen.IsPrimary);
    }

    private void OnDockMoveStarted(object? sender, EventArgs e) => _movingDock = true;

    private void OnDockMoveCompleted(object? sender, EventArgs e)
    {
        _movingDock = false;
        if (_appServices?.PositioningService.IsDynamicPositioning() == true)
        {
            SaveDockPosition();
            QueueDockPlacement();
        }
    }

    private void SaveDockPosition()
    {
        var hwnd = this.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (_appServices is null || hwnd == IntPtr.Zero || !User32.GetWindowRect(hwnd, out var rect))
            return;
        var center = new PixelPoint((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
        var screen = Screens.ScreenFromPoint(center) ?? Screens.Primary;
        var offset = (int)Math.Round(DockBar.Margin.Left * RenderScaling);
        var x = rect.Left + offset;
        var y = rect.Top + offset;
        DockMonitorPosition? placement = null;
        if (screen is not null)
        {
            var monitor = ToDockScreen(screen);
            placement = new DockMonitorPosition(monitor.Id, (x - monitor.WorkArea.MinX) / monitor.Scale,
                (y - monitor.WorkArea.MinY) / monitor.Scale);
        }
        _appServices.DockService.SetDockPosition(x, y, placement);
    }

    internal void HandlePositioningModeChange(DockPositioningMode mode)
    {
        if (_appServices is null) return;
        if (!_appServices.PositioningService.IsDynamicPositioning() && mode == DockPositioningMode.DYNAMIC)
            SaveDockPosition();
        _appServices.PositioningService.SetPositioningMode(mode);
    }
}
