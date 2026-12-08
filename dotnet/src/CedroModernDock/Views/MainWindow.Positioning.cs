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
    private void StartDockPositioning()
    {
        if (_dockBehavior is not null)
            _dockBehavior.InteractiveMoveCompleted += OnDockMoveCompleted;
        Screens.Changed += OnDockScreensChanged;
        SizeChanged += OnDockSizeChanged;
        ApplyDockPosition(force: true);
        // Auto-sized content can reach its final size after the initial Opened event.
        Dispatcher.UIThread.Post(() =>
        {
            if (_dockBehavior is not null)
                ApplyDockPosition(force: true);
        }, DispatcherPriority.Loaded);
    }

    private void StopDockPositioning()
    {
        Screens.Changed -= OnDockScreensChanged;
        SizeChanged -= OnDockSizeChanged;
        if (_dockBehavior is not null)
            _dockBehavior.InteractiveMoveCompleted -= OnDockMoveCompleted;
    }

    private void OnDockScreensChanged(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_dockBehavior is not null)
            {
                HidePreview();
                ApplyDockPosition(force: true);
            }
        }, DispatcherPriority.Loaded);
    }

    private void OnDockSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (_appServices?.PositioningService.IsDynamicPositioning() == false)
            ApplyDockPosition();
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
        var (x, y) = positioning.ResolvePosition(
            Math.Max(0, ClientSize.Width - 2 * headroom) * scale,
            Math.Max(0, ClientSize.Height - 2 * headroom) * scale, screen);
        var offset = (int)Math.Round(headroom * scale);
        MoveDockToScreen(new PixelPoint((int)x - offset, (int)y - offset));
    }

    private void MoveDockToScreen(PixelPoint position)
    {
        var hwnd = this.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd == IntPtr.Zero) return;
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

    private void OnDockMoveCompleted(object? sender, EventArgs e)
    {
        if (_appServices?.PositioningService.IsDynamicPositioning() == true)
        {
            SaveDockPosition();
            ApplyDockPosition(force: true);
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
