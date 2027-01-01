using System.Drawing;

namespace AppBar.Core.Display;

/// <param name="Id">Stały identyfikator monitora w Windows (nazwa <c>\\.\DISPLAY1</c> zmienia się po przełączeniu kabli); pusty, gdy nieznany.</param>
public readonly record struct MonitorInfo(string DeviceName, Rectangle Bounds, Rectangle WorkArea, bool IsPrimary, bool IsVirtual, uint Dpi, string Id = "")
{
    /// <summary>Czy okno zajmujące <paramref name="window"/> jest na tym monitorze (po środku okna).</summary>
    public bool Shows(Rectangle window) =>
        Bounds.Contains(window.Left + window.Width / 2, window.Top + window.Height / 2);
}

public static class MonitorPicker
{
    /// <summary>
    /// Monitor wybrany w ustawieniach (<paramref name="preferredId"/>); gdy pusty albo odłączony: fizyczny monitor główny,
    /// gdy główny jest wirtualny – pierwszy fizyczny; gdy brak fizycznych – główny.
    /// </summary>
    public static MonitorInfo? Pick(IReadOnlyList<MonitorInfo> monitors, string preferredId = "")
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (!string.IsNullOrEmpty(preferredId))
        {
            foreach (var m in monitors)
                if (string.Equals(m.Id, preferredId, StringComparison.OrdinalIgnoreCase)) return m;
        }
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
