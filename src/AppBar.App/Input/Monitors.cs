using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AppBar.Core.Display;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace AppBar.App.Input;

internal static unsafe class Monitors
{
    private const uint MonitorInfoFPrimary = 1;

    [ThreadStatic] private static List<MonitorInfo>? collecting;

    /// <summary>Wszystkie monitory z DPI i oznaczeniem „wirtualny” (adapter z „Virtual” w nazwie, np. SudoMaker do streamingu).</summary>
    public static IReadOnlyList<MonitorInfo> Enumerate()
    {
        var list = new List<MonitorInfo>();
        collecting = list;
        try
        {
            PInvoke.EnumDisplayMonitors(HDC.Null, (RECT*)null, &OnMonitor, default);
        }
        finally
        {
            collecting = null;
        }
        return list;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static BOOL OnMonitor(HMONITOR h, HDC hdc, RECT* rc, LPARAM l)
    {
        var mi = new MONITORINFOEXW();
        mi.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(h, (MONITORINFO*)&mi)) return true;
        uint dx = 96, dy = 96;
        PInvoke.GetDpiForMonitor(h, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, &dx, &dy);
        string device = mi.szDevice.ToString();
        var b = mi.monitorInfo.rcMonitor;
        var w = mi.monitorInfo.rcWork;
        collecting?.Add(new MonitorInfo(
            device,
            Rectangle.FromLTRB(b.left, b.top, b.right, b.bottom),
            Rectangle.FromLTRB(w.left, w.top, w.right, w.bottom),
            (mi.monitorInfo.dwFlags & MonitorInfoFPrimary) != 0,
            IsVirtualAdapter(device),
            dx,
            IdOf(device)));
        return true;
    }

    /// <summary>Ścieżka interfejsu monitora – ta sama, którą zapisuje okno ustawień.</summary>
    private static string IdOf(string device)
    {
        const uint getDeviceInterfaceName = 1; // EDD_GET_DEVICE_INTERFACE_NAME
        var dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        fixed (char* p = device)
            return PInvoke.EnumDisplayDevices(p, 0, &dd, getDeviceInterfaceName) ? dd.DeviceID.ToString() : "";
    }

    private static bool IsVirtualAdapter(string device)
    {
        for (uint i = 0; ; i++)
        {
            var dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
            if (!PInvoke.EnumDisplayDevices((PCWSTR)null, i, &dd, 0)) return false;
            if (string.Equals(dd.DeviceName.ToString(), device, StringComparison.OrdinalIgnoreCase))
                return dd.DeviceString.ToString().Contains("Virtual", StringComparison.OrdinalIgnoreCase);
        }
    }
}
