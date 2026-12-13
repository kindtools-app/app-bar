namespace AppBar.Core.Config;

/// <summary>
/// Sygnały okna ustawień do paska: zarejestrowane komunikaty okna (<c>RegisterWindowMessage</c>) wysyłane
/// do ukrytego okna zasobnika paska.
/// </summary>
public static class BarMessages
{
    /// <summary>Klasa okna zasobnika paska – adresat sygnałów.</summary>
    public const string TrayClass = "AppBar.Tray";
    /// <summary>Plik ustawień zmieniony – pasek wczytuje go od nowa.</summary>
    public const string SettingsChanged = "AppBar.SettingsChanged";
    /// <summary>wParam = uchwyt okna ustawień, gdy jest aktywne; 0 – nieaktywne/zamknięte.</summary>
    public const string SettingsActive = "AppBar.SettingsActive";
    /// <summary>wParam 1 – pokaż falę na środku paska (ruszany suwak), 0 – koniec podglądu.</summary>
    public const string WavePreview = "AppBar.WavePreview";
    /// <summary>Zamknij pasek (okno „O programie” przed podmianą exe przy aktualizacji).</summary>
    public const string Exit = "AppBar.Exit";
    /// <summary>Proces sprawdzający znalazł nowszą wersję; wParam = <see cref="PackVersion"/>.</summary>
    public const string UpdateAvailable = "AppBar.UpdateAvailable";
    /// <summary>Flaga AppBar.exe: sprawdź aktualizację w tle (bez okna) i daj znać paskowi.</summary>
    public const string CheckUpdatesFlag = "--check-updates";
    /// <summary>Flaga AppBar.exe: okno „O programie” (z flagą okna ustawień).</summary>
    public const string AboutFlag = "--about";

    /// <summary>Wersja w jednym słowie komunikatu: major&lt;&lt;32 | minor&lt;&lt;16 | build.</summary>
    public static long PackVersion(Version v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return ((long)Math.Max(v.Major, 0) << 32) | ((long)(Math.Max(v.Minor, 0) & 0xFFFF) << 16) | (long)(Math.Max(v.Build, 0) & 0xFFFF);
    }

    public static Version UnpackVersion(long packed) => new((int)(packed >> 32), (int)((packed >> 16) & 0xFFFF), (int)(packed & 0xFFFF));
    /// <summary>Właściwość okna (SetProp) znakująca otwarte okno ustawień – druga kopia po niej wyciąga je na wierzch
    /// (tytuł zależy od języka, więc nie nadaje się do szukania).</summary>
    public const string SettingsWindowProp = "AppBar.SettingsWindow";
    /// <summary>Flaga AppBar.exe: zamiast paska okno ustawień (ten sam exe – jeden plik do pobrania i aktualizacji).</summary>
    public const string SettingsWindowFlag = "--settings-window";
    /// <summary>Flaga AppBar.exe: okno edycji pozycji o podanym id.</summary>
    public const string EditFlag = "--edit";
}
