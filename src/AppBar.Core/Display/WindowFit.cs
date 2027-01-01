namespace AppBar.Core.Display;

/// <summary>
/// Wysokość i położenie okna ustawień: całe mieści się nad paskiem zadań, a jego tytuł jest pod wysuniętym paskiem App Bar
/// (przy otwartych ustawieniach pasek stoi wysunięty i zasłaniałby przycisk zamknięcia).
/// </summary>
public static class WindowFit
{
    /// <summary>Poniżej tej wysokości okna ważniejsze jest miejsce na ustawienia niż odsłonięty tytuł.</summary>
    public const double MinHeight = 480;

    private static double Free(double workTop, double workBottom, double bar) =>
        workBottom - workTop - bar >= MinHeight ? bar : 0;

    public static double MaxHeight(double workTop, double workBottom, double bar) =>
        Math.Max(1, workBottom - workTop - Free(workTop, workBottom, bar));

    /// <summary>Na środku, a gdy okno jest za wysokie na środek – tuż pod paskiem.</summary>
    public static double Top(double workTop, double workBottom, double bar, double height)
    {
        double centered = workTop + (workBottom - workTop - height) / 2;
        return Math.Max(centered, workTop + Free(workTop, workBottom, bar));
    }

    /// <summary>Okno urosło (np. więcej wierszy): podsuń je w górę, zamiast chować dół pod paskiem zadań.</summary>
    public static double KeepInside(double workTop, double workBottom, double bar, double top, double height) =>
        top + height <= workBottom ? top : Math.Max(workBottom - height, workTop + Free(workTop, workBottom, bar));
}
