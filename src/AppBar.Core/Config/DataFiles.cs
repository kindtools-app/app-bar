using System.Reflection;
using Kindtools.Common.Storage;
using Kindtools.Common.Updates;

namespace AppBar.Core.Config;

/// <summary>
/// Stałe Kindtools App Bar: pliki danych, identyfikatory (nie zmieniają się nigdy – inaczej użytkownik straci ustawienia
/// lub autostart), repozytorium wydań.
/// </summary>
public static class DataFiles
{
    public const string Settings = "settings.json";
    public const string Log = "appbar.log";
    /// <summary>Wartość w kluczu Run (wersja exe) – ta sama co od początku.</summary>
    public const string RunValueName = "AppBar";
    /// <summary>StartupTask w manifeście MSIX.</summary>
    public const string StartupTaskId = "AppBarStartup";
    /// <summary>Repozytorium w organizacji Kindtools (wydania, zgłoszenia).</summary>
    public const string RepositoryName = "app-bar";
    /// <summary>Exe dołączany do wydań – po nim samoaktualizacja znajduje plik.</summary>
    public const string ExeName = "AppBar.exe";
    /// <summary>Zmienna środowiskowa z innym folderem danych (testy).</summary>
    public const string OverrideVariable = "APPBAR_DATA";

    /// <summary>
    /// Ustawienia jak dotąd w %APPDATA%\AppBar, log w %LOCALAPPDATA%\AppBar; w wersji przenośnej oba w folderze Data obok exe.
    /// </summary>
    public static DataLocationOptions Options { get; } = new(
        OverrideVariable,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AppBar"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AppBar"));

    /// <summary>Wersja programu (z Directory.Build.props).</summary>
    public static Version AppVersion { get; } = typeof(DataFiles).Assembly.GetName().Version ?? new Version(0, 0, 0);
}

/// <summary>Stan sprawdzania aktualizacji w pliku ustawień (pola <see cref="AppSettings"/>), zapis od razu do pliku.</summary>
public sealed class StoredUpdateState(SettingsStore store) : IUpdateCheckState
{
    // plik niedostępny: nie wiadomo, czy użytkownik nie wyłączył sprawdzania – wtedy nie pytamy sieci
    private AppSettings current = store.TryLoadCurrent(out var s) ? s : new AppSettings { CheckForUpdates = false };

    public bool CheckForUpdates => current.CheckForUpdates;

    public DateTimeOffset? LastUpdateCheck => current.LastUpdateCheck;

    public string? SkippedVersion => current.SkippedVersion;

    public void MarkChecked(DateTimeOffset checkedAt) => Save(s => s with { LastUpdateCheck = checkedAt });

    public void Skip(string version) => Save(s => s with { SkippedVersion = version });

    private void Save(Func<AppSettings, AppSettings> change)
    {
        try
        {
            current = store.UpdateWithRetry(change, attempts: 10, delayMs: 50);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            current = change(current); // plik zajęty: zapamiętaj w pamięci, następnym razem się uda
        }
    }
}
