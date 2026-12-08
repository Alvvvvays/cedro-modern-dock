namespace CedroModernDock.Infrastructure.Windows.Adapters;

using CedroModernDock.Core.Application;
using System.Runtime.InteropServices;

/// <summary>
/// Windows-specific implementation of IScreenBoundsProvider.
/// Uses the primary screen's working area (bounds excluding taskbar)
/// to replicate JavaFX Screen.getPrimary().getVisualBounds().
/// </summary>
public class WindowsScreenBoundsProvider : IScreenBoundsProvider
{
    public ScreenBounds GetPrimaryScreenBounds()
    {
        // System.Windows.Forms.Screen.PrimaryScreen.WorkingArea gives the
        // taskbar-excluded bounds, equivalent to JavaFX visual bounds.
        var workingArea = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea
            ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);

        return new ScreenBounds(
            workingArea.X, workingArea.Y,
            workingArea.Width, workingArea.Height);
    }

    public static string GetMonitorId(int x, int y)
    {
        // Use the monitor device path rather than DISPLAY1/DISPLAY2, whose
        // numbering can change as monitors are connected to other outputs.
        string source = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x, y)).DeviceName;
        var monitor = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        const int getDeviceInterfaceName = 1;
        const int active = 1;
        for (uint index = 0; EnumDisplayDevices(source, index, ref monitor, getDeviceInterfaceName); index++)
        {
            if ((monitor.StateFlags & active) != 0 && !string.IsNullOrWhiteSpace(monitor.DeviceId))
                return monitor.DeviceId;
        }

        return source;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice info, int flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
}
