using System.Drawing;

namespace AppBar.Core.Layout;

/// <summary>Przestawienie listy przy zmianie kolejności przeciąganiem.</summary>
public static class Reorder
{
    /// <summary>
    /// Przenosi pozycję <paramref name="from"/> na miejsce <paramref name="insertAt"/> w liście bez niej (0..n-1).
    /// </summary>
    public static List<T> Move<T>(IReadOnlyList<T> items, int from, int insertAt)
    {
        ArgumentNullException.ThrowIfNull(items);
        var list = items.ToList();
        if (from < 0 || from >= list.Count) return list;
        var moved = list[from];
        list.RemoveAt(from);
        list.Insert(Math.Clamp(insertAt, 0, list.Count), moved);
        return list;
    }
}

/// <summary>Układ paska w trakcie przesuwania: pozostałe pozycje i luka tam, gdzie wyląduje przeciągana.</summary>
public static class ReorderLayout
{
    /// <summary>
    /// Środki spoczynkowe (skala 1) wszystkich miejsc. <paramref name="gapAt"/> null – układ zwykły (przeciągana na swoim
    /// miejscu); k – luka o szerokości przeciąganej przed k-tą z pozostałych. <c>centersOut[dragIndex]</c> = środek luki.
    /// Zwraca szerokość paska (niezależną od luki).
    /// </summary>
    public static float Centers(ReadOnlySpan<SlotKind> kinds, int dragIndex, int? gapAt, in LayoutMetrics m, Span<float> centersOut)
    {
        int n = kinds.Length;
        if (centersOut.Length < n) throw new ArgumentException("centersOut musi mieć co najmniej tyle elementów co kinds.");
        if (dragIndex < 0 || dragIndex >= n) throw new ArgumentOutOfRangeException(nameof(dragIndex));
        int gap = gapAt is int g ? Math.Clamp(g, 0, n - 1) : dragIndex;

        // kolejność wyświetlania: pozostałe z luką (przeciąganą) wstawioną na miejsce gap
        float x = m.PadX;
        int shown = 0, other = 0;
        for (int slot = 0; slot < n; slot++)
        {
            int i;
            if (slot == gap) i = dragIndex;
            else
            {
                if (other == dragIndex) other++;
                i = other++;
            }
            if (shown++ > 0) x += m.Gap;
            float w = m.SlotWidth(kinds[i], 1);
            centersOut[i] = x + w / 2;
            x += w;
        }
        return x + m.PadX;
    }

    /// <summary>
    /// Miejsce luki (0..n-1): ile pozostałych pozycji ma środek na lewo od <paramref name="x"/> w układzie spoczynkowym
    /// z przeciąganą na swoim miejscu. <paramref name="x"/> w DIP od lewej krawędzi paska.
    /// </summary>
    public static int TargetIndex(ReadOnlySpan<SlotKind> kinds, int dragIndex, in LayoutMetrics m, float x)
    {
        int n = kinds.Length;
        Span<float> c = n <= 64 ? stackalloc float[n] : new float[n];
        Centers(kinds, dragIndex, null, m, c);
        int count = 0;
        for (int i = 0; i < n; i++)
            if (i != dragIndex && c[i] < x) count++;
        return Math.Clamp(count, 0, Math.Max(0, n - 1));
    }

    /// <summary>
    /// Środki spoczynkowe przy przeciąganiu z zewnątrz: luka o szerokości nowej pozycji przed <paramref name="gapAt"/>-tą
    /// (0..n; null – bez luki). Zwraca szerokość paska razem z luką.
    /// </summary>
    public static float CentersWithInsert(ReadOnlySpan<SlotKind> kinds, int? gapAt, SlotKind newKind, in LayoutMetrics m, Span<float> centersOut)
    {
        int n = kinds.Length;
        if (centersOut.Length < n) throw new ArgumentException("centersOut musi mieć co najmniej tyle elementów co kinds.");
        int gap = gapAt is int g ? Math.Clamp(g, 0, n) : -1;
        float x = m.PadX;
        bool first = true;
        for (int i = 0; i <= n; i++)
        {
            if (i == gap)
            {
                if (!first) x += m.Gap;
                x += m.SlotWidth(newKind, 1);
                first = false;
            }
            if (i == n) break;
            if (!first) x += m.Gap;
            float w = m.SlotWidth(kinds[i], 1);
            centersOut[i] = x + w / 2;
            x += w;
            first = false;
        }
        return x + m.PadX;
    }

    /// <summary>Kursor nad paskiem: liczy się tylko wysokość – za lewym/prawym skrajem to pierwsze/ostatnie miejsce.</summary>
    public static bool IsOverBar(RectangleF barScreen, PointF cursor, float marginPx) =>
        cursor.Y <= barScreen.Bottom + marginPx;
}
