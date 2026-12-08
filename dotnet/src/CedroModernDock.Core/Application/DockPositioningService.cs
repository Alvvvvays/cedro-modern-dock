namespace CedroModernDock.Core.Application;

using CedroModernDock.Core.Models;

/// <summary>
/// Direct port of DockPositioningService, with the JavaFX Screen dependency
/// abstracted behind IScreenBoundsProvider so the Core stays platform-agnostic.
/// </summary>
public class DockPositioningService
{
    private readonly DockService _dockService;
    private readonly IScreenBoundsProvider? _screenBoundsProvider;

    public DockPositioningService(DockService dockService, IScreenBoundsProvider? screenBoundsProvider = null)
    {
        _dockService = dockService;
        _screenBoundsProvider = screenBoundsProvider;
    }

    public DockPositioningMode GetPositioningMode() => _dockService.GetDock().PositioningMode;

    public void SetPositioningMode(DockPositioningMode positioningMode)
    {
        _dockService.GetDock().PositioningMode = positioningMode;
        _dockService.SaveChanges();
    }

    public DockVerticalAnchor GetVerticalAnchor() => _dockService.GetDock().VerticalAnchor;

    public void SetVerticalAnchor(DockVerticalAnchor verticalAnchor)
    {
        _dockService.GetDock().VerticalAnchor = verticalAnchor;
        _dockService.SaveChanges();
    }

    public DockHorizontalAnchor GetHorizontalAnchor() => _dockService.GetDock().HorizontalAnchor;

    public void SetHorizontalAnchor(DockHorizontalAnchor horizontalAnchor)
    {
        _dockService.GetDock().HorizontalAnchor = horizontalAnchor;
        _dockService.SaveChanges();
    }

    public int GetScreenEdgeSpacing() => _dockService.GetDock().TopSpacing;

    public void SetScreenEdgeSpacing(int spacing)
    {
        SetTopSpacing(spacing);
        SetLeftSpacing(spacing);
        SetRightSpacing(spacing);
        SetBottomSpacing(spacing);
    }

    public int GetTopSpacing() => _dockService.GetDock().TopSpacing;

    public void SetTopSpacing(int spacing)
    {
        _dockService.GetDock().TopSpacing = Math.Max(0, spacing);
        _dockService.SaveChanges();
    }

    public int GetLeftSpacing() => _dockService.GetDock().LeftSpacing;

    public void SetLeftSpacing(int spacing)
    {
        _dockService.GetDock().LeftSpacing = Math.Max(0, spacing);
        _dockService.SaveChanges();
    }

    public int GetRightSpacing() => _dockService.GetDock().RightSpacing;

    public void SetRightSpacing(int spacing)
    {
        _dockService.GetDock().RightSpacing = Math.Max(0, spacing);
        _dockService.SaveChanges();
    }

    public int GetBottomSpacing() => _dockService.GetDock().BottomSpacing;

    public void SetBottomSpacing(int spacing)
    {
        _dockService.GetDock().BottomSpacing = Math.Max(0, spacing);
        _dockService.SaveChanges();
    }

    public bool IsDynamicPositioning() => GetPositioningMode() == DockPositioningMode.DYNAMIC;

    public DockScreen? SelectScreen(IReadOnlyList<DockScreen> screens)
    {
        DockModel dock = _dockService.GetDock();
        if (dock.PositioningMode == DockPositioningMode.DYNAMIC)
        {
            foreach (DockScreen screen in screens)
            {
                if (dock.MonitorPosition is { } saved
                    ? string.Equals(saved.Id, screen.Id, StringComparison.OrdinalIgnoreCase)
                    : screen.WorkArea.Contains(dock.DockPositionX, dock.DockPositionY))
                    return screen;
            }
        }

        foreach (DockScreen screen in screens)
            if (screen.IsPrimary) return screen;
        return screens.Count == 0 ? null : screens[0];
    }

    public void RememberLegacyScreen(DockScreen screen)
    {
        DockModel dock = _dockService.GetDock();
        if (dock.PositioningMode != DockPositioningMode.DYNAMIC || dock.MonitorPosition is not null
            || !screen.WorkArea.Contains(dock.DockPositionX, dock.DockPositionY))
            return;

        _dockService.SetDockPosition(dock.DockPositionX, dock.DockPositionY,
            new DockMonitorPosition(screen.Id, (dock.DockPositionX - screen.WorkArea.MinX) / screen.Scale,
                (dock.DockPositionY - screen.WorkArea.MinY) / screen.Scale));
    }

    /// <summary>
    /// Computes the dock's screen position based on the current positioning mode.
    /// Returns (x, y) in device pixels.
    /// </summary>
    public (double X, double Y) ResolvePosition(double windowWidth, double windowHeight, DockScreen? screen = null)
    {
        DockModel dock = _dockService.GetDock();

        var bounds = screen?.WorkArea ?? _screenBoundsProvider?.GetPrimaryScreenBounds();
        if (bounds is not { } area)
        {
            return dock.PositioningMode == DockPositioningMode.DYNAMIC
                ? (SnapToPixel(dock.DockPositionX), SnapToPixel(dock.DockPositionY))
                : (0, 0);
        }

        var x = ResolveHorizontalPosition(area, windowWidth, dock);
        var y = ResolveVerticalPosition(area, windowHeight, dock);
        if (dock.PositioningMode == DockPositioningMode.DYNAMIC)
        {
            if (dock.MonitorPosition is { } saved && screen is { } target
                && string.Equals(saved.Id, target.Id, StringComparison.OrdinalIgnoreCase)
                && double.IsFinite(saved.OffsetX) && double.IsFinite(saved.OffsetY))
            {
                x = area.MinX + saved.OffsetX * target.Scale;
                y = area.MinY + saved.OffsetY * target.Scale;
            }
            else if (dock.MonitorPosition is null && area.Contains(dock.DockPositionX, dock.DockPositionY))
            {
                x = dock.DockPositionX;
                y = dock.DockPositionY;
            }
        }

        return (SnapToPixel(Math.Clamp(x, area.MinX, Math.Max(area.MinX, area.MaxX - windowWidth))),
                SnapToPixel(Math.Clamp(y, area.MinY, Math.Max(area.MinY, area.MaxY - windowHeight))));
    }

    public static double SnapToPixel(double value) => Math.Round(value, MidpointRounding.AwayFromZero);

    private static double ResolveHorizontalPosition(
        ScreenBounds bounds, double windowWidth, DockModel dock)
    {
        return dock.HorizontalAnchor switch
        {
            DockHorizontalAnchor.LEFT => bounds.MinX + dock.LeftSpacing,
            DockHorizontalAnchor.MIDDLE => bounds.MinX + ((bounds.Width - windowWidth) / 2),
            DockHorizontalAnchor.RIGHT => bounds.MaxX - windowWidth - dock.RightSpacing,
            _ => bounds.MinX
        };
    }

    private static double ResolveVerticalPosition(
        ScreenBounds bounds, double windowHeight, DockModel dock)
    {
        return dock.VerticalAnchor switch
        {
            DockVerticalAnchor.TOP => bounds.MinY + dock.TopSpacing,
            DockVerticalAnchor.MIDDLE => bounds.MinY + ((bounds.Height - windowHeight) / 2),
            DockVerticalAnchor.DOWN => bounds.MaxY - windowHeight - dock.BottomSpacing,
            _ => bounds.MinY
        };
    }
}
