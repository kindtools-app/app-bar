namespace AppBar.Core.Layout;

/// <summary>Rodzaj miejsca na pasku.</summary>
public enum SlotKind
{
    Item,
    Separator,
}

/// <summary>Wymiary paska w DIP (przed skalą DPI).</summary>
public readonly record struct LayoutMetrics(
    float BaseSize = 44,
    float Gap = 8,
    float PadX = 12,
    float PadY = 8,
    float SeparatorWidth = 1,
    float SeparatorMargin = 2)
{
    public LayoutMetrics() : this(44) { }

    /// <summary>Odległość między środkami sąsiednich ikon przy skali 1.</summary>
    public float Unit => BaseSize + Gap;

    internal float SlotWidth(SlotKind kind, float scale) =>
        kind == SlotKind.Separator ? SeparatorWidth + 2 * SeparatorMargin : BaseSize * scale;
}

public static class BarLayout
{
    /// <summary>
    /// Liczy środki miejsc (względem lewej krawędzi paska) i zwraca całkowitą szerokość paska.
    /// Separator nie skaluje się.
    /// </summary>
    public static float Compute(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<float> scales, in LayoutMetrics m, Span<float> centersX)
    {
        if (scales.Length < kinds.Length || centersX.Length < kinds.Length)
            throw new ArgumentException("scales i centersX muszą mieć co najmniej tyle elementów co kinds.");

        float x = m.PadX;
        for (int i = 0; i < kinds.Length; i++)
        {
            if (i > 0) x += m.Gap;
            float w = m.SlotWidth(kinds[i], scales[i]);
            centersX[i] = x + w / 2;
            x += w;
        }
        return x + m.PadX;
    }

    /// <summary>Miejsce wstawienia upuszczonej pozycji: liczba środków na lewo od <paramref name="x"/>.</summary>
    public static int InsertIndex(ReadOnlySpan<float> centersX, float x)
    {
        int n = 0;
        foreach (float c in centersX)
            if (c < x) n++;
        return n;
    }

    /// <summary>
    /// Indeks miejsca pod <paramref name="x"/>, albo -1. Separatory liczą się tylko z <paramref name="includeSeparators"/>
    /// (pasek: chwytanie, usuwanie); bez tego – np. przy wyborze ikony do powiększenia – są pomijane.
    /// </summary>
    public static int IndexAt(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<float> centersX, ReadOnlySpan<float> scales, in LayoutMetrics m, float x,
        bool includeSeparators = false)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] == SlotKind.Separator && !includeSeparators) continue;
            // połowa odstępu po obu stronach też należy do ikony, żeby nie było „martwych” szczelin
            float half = m.SlotWidth(kinds[i], scales[i]) / 2 + m.Gap / 2;
            if (x >= centersX[i] - half && x < centersX[i] + half) return i;
        }
        return -1;
    }
}

public static class Magnifier
{
    /// <summary>
    /// Docelowe skale: fala z wygładzeniem smoothstep pod kursorem.
    /// <paramref name="unit"/> = odległość między środkami przy skali 1, <paramref name="range"/> w jednostkach.
    /// </summary>
    public static void Targets(ReadOnlySpan<SlotKind> kinds, ReadOnlySpan<float> centersX, float? mouseX,
        float unit, float maxScale, float range, Span<float> targets)
    {
        for (int i = 0; i < kinds.Length; i++)
        {
            if (mouseX is not float mx || kinds[i] == SlotKind.Separator || range <= 0 || unit <= 0)
            {
                targets[i] = 1f;
                continue;
            }
            float t = Math.Max(0f, 1f - Math.Abs(mx - centersX[i]) / unit / range);
            targets[i] = 1f + (maxScale - 1f) * t * t * (3f - 2f * t);
        }
    }
}

public static class Smoother
{
    private const float PerFrameAt60 = 0.28f;
    private const float Epsilon = 0.002f;

    /// <summary>Wygładzanie wykładnicze niezależne od liczby klatek (0,28 na klatkę przy 60 Hz).</summary>
    public static float Step(float current, float target, float dtSeconds)
    {
        if (dtSeconds <= 0) return current;
        float k = 1f - MathF.Pow(1f - PerFrameAt60, dtSeconds * 60f);
        return current + (target - current) * k;
    }

    public static bool IsSettled(float current, float target) => Math.Abs(target - current) <= Epsilon;
}

public static class Easing
{
    /// <summary>Krzywa CSS cubic-bezier(x1, y1, x2, y2) dla czasu t ∈ [0, 1].</summary>
    public static float CubicBezier(float x1, float y1, float x2, float y2, float t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;

        // znajdź parametr s, dla którego x(s) = t: Newton, a gdy pochodna znika – bisekcja
        float s = t;
        for (int i = 0; i < 8; i++)
        {
            float err = Bez(x1, x2, s) - t;
            if (Math.Abs(err) < 1e-6f) return Bez(y1, y2, s);
            float d = BezDeriv(x1, x2, s);
            if (Math.Abs(d) < 1e-6f) break;
            s -= err / d;
        }
        float lo = 0, hi = 1;
        s = t;
        for (int i = 0; i < 30; i++)
        {
            float x = Bez(x1, x2, s);
            if (Math.Abs(x - t) < 1e-6f) break;
            if (x < t) lo = s; else hi = s;
            s = (lo + hi) / 2;
        }
        return Bez(y1, y2, s);
    }

    /// <summary>Krzywa wysuwania paska: cubic-bezier(.2, .9, .25, 1.05).</summary>
    public static float Slide(float t) => CubicBezier(.2f, .9f, .25f, 1.05f, t);

    private static float Bez(float p1, float p2, float s)
    {
        float u = 1 - s;
        return 3 * u * u * s * p1 + 3 * u * s * s * p2 + s * s * s;
    }

    private static float BezDeriv(float p1, float p2, float s)
    {
        float u = 1 - s;
        return 3 * u * u * p1 + 6 * u * s * (p2 - p1) + 3 * s * s * (1 - p2);
    }
}
