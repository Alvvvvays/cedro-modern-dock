using System.Text;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Tests;

public class ThumbnailWindowTests
{
    [Fact]
    public void SourceClosingBeforeRegistrationLeavesNoOrphanHost()
    {
        var source = CreateSource();
        Assert.True(User32.DestroyWindow(source));
        var before = TestProcessThumbnailHosts();
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                new ThumbnailWindow(source, -30000, -30000, 100, 80));
            Assert.Empty(TestProcessThumbnailHosts().Except(before));
        }
        finally
        {
            foreach (var orphan in TestProcessThumbnailHosts().Except(before))
                User32.DestroyWindow(orphan);
        }
    }

    [Fact]
    public void FadeDoesNotChangeTheDestinationWindowSurface()
    {
        var source = CreateSource();
        try
        {
            using var thumbnail = new ThumbnailWindow(source, -30000, -30000, 100, 80);
            var initialStyle = User32.GetWindowLongPtr(thumbnail.Handle, Win32Constants.GWL_EXSTYLE);
            Assert.True(thumbnail.SetOpacity(0));
            Assert.True(thumbnail.SetOpacity(128));
            Assert.True(thumbnail.SetOpacity(255));
            Assert.Equal(initialStyle, User32.GetWindowLongPtr(thumbnail.Handle, Win32Constants.GWL_EXSTYLE));
        }
        finally
        {
            User32.DestroyWindow(source);
        }
    }

    [Fact]
    public void NativeImageAndCloseButtonStayOwnedByTheCurrentPopup()
    {
        var popup = CreateSource();
        var source = CreateSource();
        try
        {
            using var thumbnail = new ThumbnailWindow(source, -30000, -30000, 100, 80, owner: popup);
            using var close = new PreviewCloseButtonWindow(-30000, -30000, owner: popup);
            Assert.Equal(popup, User32.GetWindow(thumbnail.Handle, Win32Constants.GW_OWNER));
            Assert.Equal(popup, User32.GetWindow(close.Handle, Win32Constants.GW_OWNER));

            var handle = thumbnail.Handle;
            thumbnail.Dispose();
            Assert.False(User32.IsWindow(handle));
            Assert.False(thumbnail.SetOpacity(255));
        }
        finally
        {
            User32.DestroyWindow(source);
            User32.DestroyWindow(popup);
        }
    }

    private static IntPtr CreateSource()
    {
        var source = User32.CreateWindowEx(0, "STATIC", "", Win32Constants.WS_POPUP,
            -30000, -30000, 160, 90, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, source);
        return source;
    }

    private static HashSet<IntPtr> TestProcessThumbnailHosts()
    {
        var result = new HashSet<IntPtr>();
        User32.EnumWindows((window, _) =>
        {
            User32.GetWindowThreadProcessId(window, out uint processId);
            if (processId == Environment.ProcessId)
            {
                var name = new StringBuilder(80);
                User32.GetClassName(window, name, name.Capacity);
                if (name.ToString() == "CedroDockThumbnailWindow") result.Add(window);
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
