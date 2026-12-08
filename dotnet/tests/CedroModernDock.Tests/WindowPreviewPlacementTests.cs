using Avalonia;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class WindowPreviewPlacementTests
{
    [Theory]
    [InlineData(800, 860, 864)]    // Both sides fit; prefer the right.
    [InlineData(1688, 1748, 1752)] // The preview fits exactly before the right inset.
    [InlineData(1689, 1749, 1521)] // One pixel short: use the left.
    [InlineData(1856, 1916, 1688)] // Dock at the far right.
    public void PrefersRightAndFallsBackToLeft(int dockLeft, int dockRight, int expectedX)
    {
        var result = WindowPreviewPlacement.BesideVerticalDock(
            new PixelRect(0, 0, 1920, 1040), dockLeft, dockRight, 500, new PixelSize(164, 240), 4);

        Assert.Equal(new PixelPoint(expectedX, 380), result);
    }

    [Theory]
    [InlineData(-140, -96)] // Exclude the area reserved above this monitor's work area.
    [InlineData(755, 616)]  // Keep the last row inside its lower edge.
    public void ClampsToTheHoveredMonitorsWorkArea(int centerY, int expectedY)
    {
        var result = WindowPreviewPlacement.BesideVerticalDock(
            new PixelRect(-1600, -100, 1600, 960), -80, -20, centerY, new PixelSize(164, 240), 4);

        Assert.Equal(new PixelPoint(-248, expectedY), result);
    }

    [Fact]
    public void UsesTheLargerSideAndClampsWhenNeitherSideFits()
    {
        var result = WindowPreviewPlacement.BesideVerticalDock(
            new PixelRect(-800, 40, 280, 180), -655, -615, 100, new PixelSize(200, 240), 6);

        Assert.Equal(new PixelPoint(-794, 46), result);
    }
}
