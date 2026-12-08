namespace CedroModernDock.Core.Application;

/// <summary>
/// Port providing screen geometry, abstracting the platform-specific screen
/// enumeration (JavaFX Screen / Avalonia Screen / Win32 monitor enumeration).
/// Coordinates are in device pixels, matching the original JavaFX visual bounds.
/// </summary>
public interface IScreenBoundsProvider
{
    /// <summary>The visual bounds of the primary screen (work area, excluding taskbar).</summary>
    ScreenBounds GetPrimaryScreenBounds();
}

/// <summary>Immutable rectangle describing screen bounds in device pixels.</summary>
public readonly record struct ScreenBounds(double MinX, double MinY, double Width, double Height)
{
    public double MaxX => MinX + Width;
    public double MaxY => MinY + Height;

    public bool Contains(double x, double y) => x >= MinX && x < MaxX && y >= MinY && y < MaxY;
}

public readonly record struct DockScreen(string Id, ScreenBounds WorkArea, double Scale, bool IsPrimary);

/// <summary>Dock bar offset from a monitor's work area in device-independent pixels.</summary>
public sealed record DockMonitorPosition(string Id, double OffsetX, double OffsetY);
