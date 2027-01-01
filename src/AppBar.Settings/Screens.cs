using System.Runtime.InteropServices;

namespace AppBar.Settings;

/// <summary>Monitor do wyboru w ustawieniach. <paramref name="Id"/> to ta sama ścieżka interfejsu, po której szuka go pasek.</summary>
internal sealed record Screen(string Id, int Number, int Width, int Height, bool IsPrimary);

/// <summary>Podłączone monitory (Windows, EnumDisplayDevices) w kolejności numerów.</summary>
internal static partial class Screens
{
    private const uint AttachedToDesktop = 1, PrimaryDevice = 4, GetDeviceInterfaceName = 1;
    private const int CurrentSettings = -1;

    public static IReadOnlyList<Screen> All()
    {
        var list = new List<Screen>();
        for (uint i = 0; ; i++)
        {
            var adapter = DisplayDevice.New();
            if (!EnumDisplayDevicesW(null, i, ref adapter, 0)) break;
            if ((adapter.StateFlags & AttachedToDesktop) == 0) continue;
            var monitor = DisplayDevice.New();
            if (!EnumDisplayDevicesW(adapter.DeviceName, 0, ref monitor, GetDeviceInterfaceName) || monitor.DeviceID.Length == 0) continue;
            var mode = new DevMode { Size = (ushort)Marshal.SizeOf<DevMode>() };
            if (!EnumDisplaySettingsW(adapter.DeviceName, CurrentSettings, ref mode)) continue;
            list.Add(new Screen(monitor.DeviceID, NumberOf(adapter.DeviceName, list.Count + 1), (int)mode.PelsWidth, (int)mode.PelsHeight,
                (adapter.StateFlags & PrimaryDevice) != 0));
        }
        return [.. list.OrderBy(s => s.Number)];
    }

    /// <summary>Obszar bez paska zadań (px) na monitorze, na którym jest okno.</summary>
    public static (int Top, int Bottom)? WorkAreaOf(nint window)
    {
        var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfoW(MonitorFromWindow(window, 2), ref info) ? (info.Work.Top, info.Work.Bottom) : null; // 2 = najbliższy
    }

    /// <summary><c>\\.\DISPLAY2</c> → 2.</summary>
    private static int NumberOf(string device, int fallback) =>
        int.TryParse(device.AsSpan(device.AsSpan().TrimEnd("0123456789").Length), System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : fallback;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;

        public static DisplayDevice New() => new()
        {
            Size = (uint)Marshal.SizeOf<DisplayDevice>(), DeviceName = "", DeviceString = "", DeviceID = "", DeviceKey = "",
        };
    }

    /// <summary>DEVMODEW (220 bajtów); potrzebne są tylko wymiary.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DevMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(172)] public uint PelsWidth;
        [FieldOffset(176)] public uint PelsHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public Edges Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayDevicesW(string? device, uint index, ref DisplayDevice result, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplaySettingsW(string device, int mode, ref DevMode result);
}
