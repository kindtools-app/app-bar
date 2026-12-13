using System.Drawing;

namespace AppBar.Core.Display;

public readonly record struct MonitorInfo(string DeviceName, Rectangle Bounds, Rectangle WorkArea, bool IsPrimary, bool IsVirtual, uint Dpi);

public static class MonitorPicker
{
    /// <summary>Fizyczny monitor główny; gdy główny jest wirtualny – pierwszy fizyczny; gdy brak fizycznych – główny.</summary>
    public static MonitorInfo? Pick(IReadOnlyList<MonitorInfo> monitors)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        MonitorInfo? primary = null, firstPhysical = null;
        foreach (var m in monitors)
        {
            if (m.IsPrimary && !m.IsVirtual) return m;
            if (m.IsPrimary) primary ??= m;
            if (!m.IsVirtual) firstPhysical ??= m;
        }
        return firstPhysical ?? primary ?? (monitors.Count > 0 ? monitors[0] : null);
    }
}
