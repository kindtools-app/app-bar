using System.Drawing;

namespace AppBar.Core.Display;

/// <summary>
/// Hak myszy (WH_MOUSE_LL) podaje surową pozycję, zanim system przytnie kursor do pulpitu – przy dociskaniu do
/// górnej krawędzi przychodzi np. y = -9. Przycinamy tak jak system: do najbliższego monitora.
/// </summary>
public static class DesktopClamp
{
    public static Point Clamp(Point p, IReadOnlyList<Rectangle> monitors)
    {
        if (monitors.Count == 0) return p;
        foreach (var m in monitors)
            if (m.Contains(p)) return p;

        Point best = p;
        long bestDist = long.MaxValue;
        foreach (var m in monitors)
        {
            var c = new Point(Math.Clamp(p.X, m.Left, m.Right - 1), Math.Clamp(p.Y, m.Top, m.Bottom - 1));
            long dx = c.X - p.X, dy = c.Y - p.Y, d = dx * dx + dy * dy;
            if (d < bestDist) { bestDist = d; best = c; }
        }
        return best;
    }
}
