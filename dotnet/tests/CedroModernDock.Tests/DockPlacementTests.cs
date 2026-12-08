using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;

namespace CedroModernDock.Tests;

public class DockPlacementTests
{
    private static readonly DockScreen Primary = new("primary", new(0, 40, 2560, 1400), 1.25, true);
    private static readonly DockScreen Left = new("left", new(-1920, 202, 1920, 1080), 1, false);
    private static readonly DockScreen Lower = new("lower", new(-763, 1440, 3840, 2400), 2.5, false);

    [Fact]
    public void OldPositionInGapFallsBackToPrimary()
    {
        var (dock, placement) = Create();
        dock.GetDock().SetDockPosition(-851, 60);

        var screen = placement.SelectScreen([Primary, Left, Lower]);

        Assert.Equal(Primary, screen);
        Assert.Equal((1180d, 60d), placement.ResolvePosition(200, 300, screen));
        placement.RememberLegacyScreen(Primary);
        Assert.Null(dock.GetDock().MonitorPosition);
    }

    [Fact]
    public void OldPositionOnVisibleSecondaryScreenStaysThere()
    {
        var (dock, placement) = Create();
        dock.GetDock().SetDockPosition(-1450, 500);

        var screen = placement.SelectScreen([Primary, Left, Lower]);

        Assert.Equal(Left, screen);
        Assert.Equal((-1450d, 500d), placement.ResolvePosition(200, 300, screen));
        placement.RememberLegacyScreen(Left);
        Assert.Equal(new DockMonitorPosition(Left.Id, 470, 298), dock.GetDock().MonitorPosition);
    }

    [Fact]
    public void SavedMonitorSurvivesRearrangementAndScaleChange()
    {
        var (dock, placement) = Create();
        dock.SetDockPosition(-1450, 500, new DockMonitorPosition(Left.Id, 120, 80));
        var moved = Left with { WorkArea = new(2560, 0, 1920, 1080), Scale = 1.5 };

        var screen = placement.SelectScreen([Primary, moved, Lower]);

        Assert.Equal(moved, screen);
        Assert.Equal((2740d, 120d), placement.ResolvePosition(300, 450, screen));
    }

    [Fact]
    public void DisconnectedMonitorReturnsToItsSavedPositionWhenReconnected()
    {
        var (dock, placement) = Create();
        var saved = new DockMonitorPosition(Lower.Id, 100, 50);
        dock.SetDockPosition(-513, 1565, saved);

        Assert.Equal(Primary, placement.SelectScreen([Primary, Left]));
        Assert.Equal((1180d, 60d), placement.ResolvePosition(200, 300, Primary));
        Assert.Equal(saved, dock.GetDock().MonitorPosition);
        Assert.Equal(Lower, placement.SelectScreen([Primary, Left, Lower]));
        Assert.Equal((-513d, 1565d), placement.ResolvePosition(200, 300, Lower));
    }

    [Fact]
    public void ClampsWholeVisibleBarWhenWorkAreaShrinks()
    {
        var (dock, placement) = Create();
        dock.SetDockPosition(0, 0, new DockMonitorPosition(Left.Id, 1800, 1000));

        Assert.Equal((-200d, 982d), placement.ResolvePosition(200, 300, Left));
        Assert.Equal((-1920d, 202d), placement.ResolvePosition(3000, 1500, Left));
    }

    private static (DockService Dock, DockPositioningService Placement) Create()
    {
        var dock = new DockService(new MemoryRepository());
        return (dock, new DockPositioningService(dock));
    }

    private sealed class MemoryRepository : IDockRepository
    {
        public DockModel Load() => new() { PositioningMode = DockPositioningMode.DYNAMIC };
        public void Save(DockModel model) { }
    }
}
