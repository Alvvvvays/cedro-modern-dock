using System;
using Avalonia;

namespace CedroModernDock.Views;

public static class WindowPreviewPlacement
{
    /// <summary>Places the preview beside a vertical dock in physical screen pixels.</summary>
    public static PixelPoint BesideVerticalDock(PixelRect? workArea, int dockLeft, int dockRight,
        int iconCenterY, PixelSize popup, int gap)
    {
        int x = dockRight + gap;
        int y = iconCenterY - popup.Height / 2;
        if (workArea is not { } work)
            return new PixelPoint(x, y);

        int leftSpace = dockLeft - gap - (work.X + gap);
        int rightSpace = work.Right - gap - x;
        // If neither side fits, use the side that covers less of the dock.
        if (rightSpace < popup.Width && leftSpace > rightSpace)
            x = dockLeft - gap - popup.Width;

        int minX = work.X + gap;
        int minY = work.Y + gap;
        return new PixelPoint(
            Math.Clamp(x, minX, Math.Max(minX, work.Right - popup.Width - gap)),
            Math.Clamp(y, minY, Math.Max(minY, work.Bottom - popup.Height - gap)));
    }
}
