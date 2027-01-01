namespace AppBar.Core.Layout;

/// <summary>Miejsce w dwóch rzędach: rząd (0 = górny) i numer wśród pozostałych pozycji tego rzędu.</summary>
public readonly record struct RowSlot(int Row, int Index);

/// <summary>
/// Pasek z dwoma rzędami. Pola ikon stoją w miejscu: fala działa tylko w rzędzie pod kursorem, ikony rosną od siebie
/// (górne w górę, dolne w dół) i rozsuwają się na boki od kursora, więc ikona pod kursorem nie ucieka, a drugi rząd się
/// nie rusza. Położenia X są liczone od środka paska – ten nie zmienia się razem z szerokością.
/// </summary>
public static class TwoRows
{
    /// <summary>Największe powiększenie: tyle mieści się nad górnym rzędem do krawędzi ekranu.</summary>
    public const float MaxScale = 1.5f;

    public static float Height(in LayoutMetrics m) => 2 * m.PadY + 2 * m.BaseSize + m.Gap;

    /// <summary>Rząd na wysokości <paramref name="y"/> (od górnej krawędzi szkła); granica w połowie odstępu.</summary>
    public static int RowAt(float y, in LayoutMetrics m) => y < m.PadY + m.BaseSize + m.Gap / 2 ? 0 : 1;

    /// <summary>Górna krawędź ikony od górnej krawędzi szkła. Do sąsiedniego rzędu ikona wchodzi najwyżej na odstęp.</summary>
    public static float TileTop(int row, float scale, in LayoutMetrics m)
    {
        float grow = m.BaseSize * (scale - 1), inner = Math.Min(grow / 2, m.Gap - 1);
        return row == 0 ? m.PadY - (grow - inner) : m.PadY + m.BaseSize + m.Gap - inner;
    }

    /// <summary>
    /// Środki przy skali 1. <paramref name="moved"/> – przeciągana pozycja (-1: brak), która stoi w <paramref name="gap"/>
    /// (null: na swoim miejscu). Bez przeciąganej <paramref name="gap"/> to luka na nową ikonę. Zwraca szerokość paska.
    /// </summary>
    public static float Rest(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<int> rows, in LayoutMetrics m, Span<float> centers, int moved = -1, RowSlot? gap = null)
    {
        float width = 2 * m.PadX;
        for (int row = 0; row < 2; row++) width = Math.Max(width, Row(kinds, rows, row, m, centers, moved, gap));
        return width;
    }

    private static float Row(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<int> rows, int row, in LayoutMetrics m, Span<float> centers, int moved, RowSlot? gap)
    {
        // jak stoją pozycje rzędu: numery z listy, -1 = luka na nową ikonę
        var order = new List<int>(kinds.Length + 1);
        for (int i = 0; i < kinds.Length; i++)
            if (rows[i] == row && (i != moved || gap is null)) order.Add(i);
        if (gap is { } g && g.Row == row) order.Insert(Math.Clamp(g.Index, 0, order.Count), moved);

        float x = 0;
        foreach (int i in order) x += Width(kinds, i, 1, m) + m.Gap;
        float inner = Math.Max(0, x - m.Gap);
        x = -inner / 2;
        foreach (int i in order)
        {
            float w = Width(kinds, i, 1, m);
            if (i >= 0) centers[i] = x + w / 2;
            x += w + m.Gap;
        }
        return inner + 2 * m.PadX;
    }

    private static float Width(ReadOnlySpan<SlotKind> kinds, int i, float scale, in LayoutMetrics m) =>
        i < 0 ? m.BaseSize : m.SlotWidth(kinds[i], scale);

    /// <summary>
    /// Środki przy podanych skalach: ikony odsuwają się od kursora (<paramref name="anchorTop"/>, <paramref name="anchorBottom"/>
    /// – ostatnie położenie kursora w rzędzie), a punkt pod kursorem zostaje na swoim miejscu ikony. Zwraca krawędzie szkła.
    /// </summary>
    public static (float Left, float Right) Wave(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<int> rows, ReadOnlySpan<float> scales,
        float anchorTop, float anchorBottom, in LayoutMetrics m, Span<float> centers)
    {
        float half = Rest(kinds, rows, m, centers) / 2, left = -half, right = half;
        for (int row = 0; row < 2; row++)
        {
            float anchor = row == 0 ? anchorTop : anchorBottom;
            // przesunięcie całego rzędu, przy którym punkt pod kursorem się nie rusza
            float grown = 0, shift = 0, restEnd = 0;
            bool any = false, found = false;
            for (int i = 0; i < kinds.Length; i++)
            {
                if (rows[i] != row) continue;
                float w = m.SlotWidth(kinds[i], 1) + m.Gap, extra = m.SlotWidth(kinds[i], scales[i]) + m.Gap - w;
                float start = centers[i] - w / 2;
                if (!any && anchor < start) found = true; // kursor przed pierwszą ikoną: rząd rośnie w prawo
                any = true;
                restEnd = start + w;
                if (!found && anchor < restEnd)
                {
                    shift = grown + extra * (anchor - start) / w;
                    found = true;
                }
                centers[i] += grown + extra / 2;
                grown += extra;
            }
            if (!any) continue;
            if (!found) shift = grown; // kursor za ostatnią: rząd rośnie w lewo
            float first = float.MaxValue, last = float.MinValue;
            for (int i = 0; i < kinds.Length; i++)
            {
                if (rows[i] != row) continue;
                centers[i] -= shift;
                float w = m.SlotWidth(kinds[i], scales[i]) / 2;
                first = Math.Min(first, centers[i] - w);
                last = Math.Max(last, centers[i] + w);
            }
            left = Math.Min(left, first - m.PadX);
            right = Math.Max(right, last + m.PadX);
        }
        return (left, right);
    }

    /// <summary>Pozycja rzędu pod <paramref name="x"/> albo -1; odstępy należą do sąsiednich ikon, jak w jednym rzędzie.</summary>
    public static int IndexAt(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<int> rows, ReadOnlySpan<float> centers, ReadOnlySpan<float> scales,
        in LayoutMetrics m, int row, float x)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            float half = (m.SlotWidth(kinds[i], scales[i]) + m.Gap) / 2;
            if (rows[i] == row && x >= centers[i] - half && x < centers[i] + half) return i;
        }
        return -1;
    }

    /// <summary>Gdzie wyląduje przeciągana (albo nowa, <paramref name="moved"/> = -1): liczone na układzie, który nie zależy od luki.</summary>
    public static RowSlot SlotAt(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<int> rows, int moved, in LayoutMetrics m, int row, float x)
    {
        var centers = new float[kinds.Length];
        Rest(kinds, rows, m, centers);
        int n = 0;
        for (int i = 0; i < kinds.Length; i++)
            if (i != moved && rows[i] == row && centers[i] < x) n++;
        return new RowSlot(row, n);
    }

    /// <summary>Miejsce na liście bez przeciąganej pozycji: najpierw cały górny rząd, potem dolny.</summary>
    public static int ListIndex(ReadOnlySpan<int> rows, int moved, RowSlot slot)
    {
        if (slot.Row == 0) return slot.Index;
        int top = 0;
        for (int i = 0; i < rows.Length; i++)
            if (i != moved && rows[i] == 0) top++;
        return top + slot.Index;
    }
}
