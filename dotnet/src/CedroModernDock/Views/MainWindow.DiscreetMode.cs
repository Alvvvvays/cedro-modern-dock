using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private readonly DispatcherTimer _discreetPollTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DiscreetModeState _discreetState = new();
    private readonly Stopwatch _discreetClock = Stopwatch.StartNew();
    private readonly ScaleTransform _discreetScale = new(1, 1)
    {
        Transitions = new Transitions
        {
            new DoubleTransition { Property = ScaleTransform.ScaleXProperty, Duration = TimeSpan.FromMilliseconds(350), Easing = new BackEaseOut() },
            new DoubleTransition { Property = ScaleTransform.ScaleYProperty, Duration = TimeSpan.FromMilliseconds(350), Easing = new BackEaseOut() }
        }
    };
    private bool _isDiscreetIdle;
    private Action? _deferredHoverPreview;

    private void ConfigureDiscreetMode()
    {
        bool enabled = _appServices?.AppearanceService.GetDiscreetMode() == true;
        if (enabled)
        {
            if (!_discreetPollTimer.IsEnabled) _discreetPollTimer.Start();
        }
        else
        {
            _discreetPollTimer.Stop();
            WakeDiscreetMode();
        }
    }

    public void WakeDiscreetMode()
    {
        _discreetState.Reset();
        SetDiscreetIdle(false);
    }

    private void OnDiscreetPollTick(object? sender, EventArgs e)
    {
        if (_appServices == null) return;
        // A failed cursor query must not fade a dock that might be in use.
        if (!User32.GetCursorPos(out var cursor)) return;
        bool overBar = IsPointerOnDock(new PixelPoint(cursor.X, cursor.Y));
        SetDiscreetIdle(_discreetState.Update(_appServices.AppearanceService.GetDiscreetMode(), IsDiscreetInteractionActive(),
            _appServices.AppearanceService.GetDiscreetModeDelay(), _discreetClock.Elapsed, overBar));
        if (!_isDiscreetIdle && overBar && _deferredHoverPreview is { } showPreview)
        {
            _deferredHoverPreview = null;
            showPreview();
        }
    }

    private bool IsDiscreetInteractionActive()
        => IsPointerOverPreview()
            || SettingsWindow.IsAnyOpen || _dockContextMenu?.IsOpen == true
            || _isDragging || _movingDock || OwnedWindows.Any(w => w.IsActive && w.IsVisible);

    private bool IsPointerOnDock(PixelPoint cursor)
    {
        // Convert physical screen pixels through the current DPI and animated bar transform.
        // Its local bounds exclude the transparent window margin and the theme shadow.
        var size = DockBar.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return false;
        double radius = Math.Clamp((double)(DockVm?.BorderRounding ?? 0), 0, Math.Min(size.Width, size.Height) / 2);
        return new RoundedRect(new Rect(size), radius).ContainsExclusive(DockBar.PointToClient(cursor));
    }

    private void SetDiscreetIdle(bool idle)
    {
        if (_isDiscreetIdle == idle) return;
        _isDiscreetIdle = idle;
        if (idle) HidePreview();
        DockBar.Opacity = idle ? (_appServices?.AppearanceService.GetDiscreetModeOpacity() ?? 15) / 100.0 : 1;
        _discreetScale.ScaleX = idle ? 0.96 : 1;
        _discreetScale.ScaleY = idle ? 0.96 : 1;
    }
}
