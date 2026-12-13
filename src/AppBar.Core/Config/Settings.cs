using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AppBar.Core.Config;

public enum ItemKind
{
    Program,
    Folder,
    Separator,
    /// <summary>Dokument (Excel, PDF…) – klik otwiera go domyślnym programem.</summary>
    File,
    /// <summary>Kafelek akcji (pauza muzyki, wyciszenie…): <see cref="BarItem.ParsingName"/> = id z <see cref="Items.BarActions"/>.</summary>
    Action,
}

/// <summary>Pozycja paska. <see cref="ParsingName"/> to nazwa elementu powłoki (ścieżka, <c>shell:AppsFolder\…</c>).</summary>
public sealed record BarItem(
    string Id,
    ItemKind Kind,
    string ParsingName,
    string DisplayName,
    string? CustomIconPath = null,
    uint? TileTopArgb = null,
    uint? TileBottomArgb = null,
    string? CustomName = null,
    string? Arguments = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RunAsAdmin = false)
{
    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>Nazwa pokazywana na pasku: własna (okno edycji) albo nazwa z powłoki.</summary>
    [JsonIgnore]
    public string Label => !string.IsNullOrWhiteSpace(CustomName) ? CustomName
        : Kind == ItemKind.Action && Items.BarActions.Find(ParsingName) is { } action ? Localization.Strings.Get(action.LabelKey)
        : DisplayName;

    /// <summary>Argumenty i „jako administrator” mają sens tylko dla programów (.exe, skróty .lnk).</summary>
    public static bool CanTakeArguments(ItemKind kind, string parsingName) =>
        kind == ItemKind.Program
        && (parsingName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || parsingName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase));
}

public sealed record AppSettings
{
    // set zamiast init: generator JSON ustawia wtedy tylko pola obecne w pliku – brakujące (starszy plik) zostają domyślne;
    // z init nadpisałby je zerami
    /// <summary>Największe powiększenie (suwak, plik). Okno paska ma rozmiar na tę granicę.</summary>
    public const double MaxScaleLimit = 2.4;

    public int Version { get; set; } = 1;
    public double MaxScale { get; set; } = 1.7;
    public double WaveRange { get; set; } = 2.5;
    public int RevealDelayMs { get; set; } = 150;
    public int HideDelayMs { get; set; } = 350;
    public bool HideInFullscreen { get; set; } = true;
    /// <summary>Krycie szkła paska (0,40–1,00).</summary>
    public double GlassOpacity { get; set; } = 0.82;
    /// <summary>Kolor akcentu barwiący szkło; null = akcent Windows.</summary>
    public uint? AccentArgb { get; set; }
    /// <summary>Siła barwienia szkła akcentem (0 = szkło jak bez akcentu, 1 = pełna).</summary>
    public double AccentStrength { get; set; }
    /// <summary>Język okien i menu: kod (en, pl, de, fr, es, it) albo pusty = język Windows.</summary>
    public string Language { get; set; } = "";
    /// <summary>Motyw okien ustawień: "" = jak w Windows, "light", "dark". Pasek (szkło) się nie zmienia.</summary>
    public string Theme { get; set; } = "";
    /// <summary>Raz dziennie pytaj GitHub o nowszą wersję (tylko wersja exe / przenośna; Sklep aktualizuje sam).</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>Czas ostatniego sprawdzenia aktualizacji (zapisuje proces sprawdzający).</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }
    /// <summary>Wersja, którą użytkownik pominął („1.2.0”); nowsze są ogłaszane znowu.</summary>
    public string? SkippedVersion { get; set; }
    public IReadOnlyList<BarItem> Items { get; init; } = [];

    /// <summary>Wartości w bezpiecznych zakresach (jak suwaki w szkicach).</summary>
    public AppSettings Clamped() => this with
    {
        MaxScale = Math.Clamp(MaxScale, 1.0, MaxScaleLimit),
        WaveRange = Math.Clamp(WaveRange, 1.0, 4.0),
        RevealDelayMs = Math.Clamp(RevealDelayMs, 0, 2000),
        HideDelayMs = Math.Clamp(HideDelayMs, 0, 2000),
        GlassOpacity = Math.Clamp(GlassOpacity, 0.40, 1.0),
        AccentStrength = Math.Clamp(AccentStrength, 0.0, 1.0),
        Language = Language ?? "",
        Theme = Theme is "light" or "dark" ? Theme : "",
        Items = ValidItems(Items),
    };

    /// <summary>
    /// Ręcznie poprawiany plik bywa niepełny: bez pustych wpisów i pozycji bez ścieżki, brakującą nazwę bierzemy ze ścieżki,
    /// brakujący identyfikator tworzymy (JSON podaje null mimo typów nieprzyjmujących null).
    /// </summary>
    private static List<BarItem> ValidItems(IReadOnlyList<BarItem>? items)
    {
        var list = new List<BarItem>();
        foreach (var raw in items ?? [])
        {
            if (raw is null) continue;
            var i = raw;
            if (i.Kind == ItemKind.Separator)
            {
                list.Add(i with { Id = string.IsNullOrEmpty(i.Id) ? BarItem.NewId() : i.Id, ParsingName = "", DisplayName = "" });
                continue;
            }
            if (i.Kind == ItemKind.Action)
            {
                // nieznana akcja (plik z nowszej wersji, ręczna zmiana) – pomijamy
                if (AppBar.Core.Items.BarActions.Find(i.ParsingName) is not { } action) continue;
                list.Add(i with { Id = string.IsNullOrEmpty(i.Id) ? BarItem.NewId() : i.Id, ParsingName = action.Id, DisplayName = "" });
                continue;
            }
            if (string.IsNullOrWhiteSpace(i.ParsingName)) continue;
            i = i with { ParsingName = AppBar.Core.Items.ShellNames.Normalize(i.ParsingName, null) }; // zapis sprzed poprawki
            string name = string.IsNullOrWhiteSpace(i.DisplayName) ? NameFromPath(i.ParsingName) : i.DisplayName;
            list.Add(i with { Id = string.IsNullOrEmpty(i.Id) ? BarItem.NewId() : i.Id, DisplayName = name });
        }
        return list;
    }

    private static string NameFromPath(string path)
    {
        string n = System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(n) || n.EndsWith(':') ? path : n;
    }
}

/// <summary>
/// Pasek i okno ustawień zapisują ten sam plik: każdy podmienia tylko swoje pola –
/// okno ustawień opcje, pasek listę pozycji.
/// </summary>
public static class SettingsMerge
{
    public static AppSettings WithOptions(AppSettings file, AppSettings options)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(options);
        // stan sprawdzania aktualizacji zapisują osobno proces sprawdzający i okno „O programie” – okno ustawień go nie cofa
        return options with { Items = file.Items, Version = file.Version, LastUpdateCheck = file.LastUpdateCheck, SkippedVersion = file.SkippedVersion };
    }

    public static AppSettings WithItems(AppSettings file, IReadOnlyList<BarItem> items)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file with { Items = items };
    }

    /// <summary>„Przywróć domyślne” w oknie ustawień: wartości suwaków jak w nowym pliku; kolor, pełny ekran i pozycje zostają.</summary>
    public static AppSettings SliderDefaults(AppSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var d = new AppSettings();
        return s with
        {
            MaxScale = d.MaxScale,
            WaveRange = d.WaveRange,
            RevealDelayMs = d.RevealDelayMs,
            HideDelayMs = d.HideDelayMs,
            GlassOpacity = d.GlassOpacity,
            AccentStrength = d.AccentStrength,
        };
    }

    /// <summary>Te same pozycje w tej samej kolejności (wtedy pasek nie musi czytać ikon od nowa).</summary>
    public static bool SameItems(IReadOnlyList<BarItem> a, IReadOnlyList<BarItem> b) =>
        a.Count == b.Count && a.SequenceEqual(b);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>Odczyt i zapis <c>settings.json</c>. Zapis atomowy; uszkodzony plik trafia do kopii i startujemy od domyślnych.</summary>
public sealed class SettingsStore(string path, TimeProvider time)
{
    public static string DefaultPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AppBar", "settings.json");

    public string FilePath { get; } = path;

    /// <summary>Odczyt przy starcie: plik chwilowo niedostępny → domyślne (pasek musi wystartować).</summary>
    public AppSettings Load()
    {
        try
        {
            return LoadCurrent();
        }
        catch (IOException)
        {
            return new AppSettings(); // plik chwilowo zablokowany – nie ruszamy go, start z pustym paskiem
        }
        catch (UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    /// <summary>
    /// Odczyt bez udawania: plik niedostępny → wyjątek (IOException / UnauthorizedAccessException).
    /// Brak pliku → domyślne; uszkodzony → kopia i domyślne.
    /// </summary>
    public AppSettings LoadCurrent()
    {
        if (!File.Exists(FilePath)) return new AppSettings();
        try
        {
            var json = File.ReadAllText(FilePath);
            var s = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
            return (s ?? new AppSettings()).Clamped();
        }
        catch (JsonException)
        {
            BackupCorrupt();
            return new AppSettings();
        }
    }

    /// <summary>Bieżący plik z kilkoma próbami; false, gdy wciąż niedostępny (wtedy zostaje to, co było).</summary>
    public bool TryLoadCurrent(out AppSettings settings, int attempts = 5, int delayMs = 50)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                settings = LoadCurrent();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i >= attempts - 1) { settings = new AppSettings(); return false; }
                Thread.Sleep(delayMs);
            }
        }
    }

    /// <summary>
    /// Wczytaj bieżący plik, zmień i zapisz – pod blokadą wspólną dla paska i okna ustawień, żeby żaden nie nadpisał
    /// zmian drugiego. Plik niedostępny → wyjątek (nigdy zapis „pustego” stanu). Zwraca zapisane.
    /// </summary>
    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        using var mutex = new Mutex(false, MutexName);
        try
        {
            if (!mutex.WaitOne(TimeSpan.FromSeconds(2))) throw new IOException("Plik ustawień zajęty przez drugi program.");
        }
        catch (AbandonedMutexException)
        {
            // drugi program padł w trakcie zapisu – blokada jest teraz nasza
        }
        try
        {
            var next = change(LoadCurrent()).Clamped();
            Save(next);
            return next;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary><see cref="Update"/> z ponowieniem przy chwilowej blokadzie pliku (antywirus, indeksowanie, drugi program).</summary>
    public AppSettings UpdateWithRetry(Func<AppSettings, AppSettings> change, int attempts = 5, int delayMs = 50)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                return Update(change);
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && i < attempts - 1)
            {
                Thread.Sleep(delayMs);
            }
        }
    }

    private string MutexName =>
        @"Local\AppBar.SettingsFile." + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(FilePath).ToUpperInvariant())))[..16];

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var dir = System.IO.Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // własny plik tymczasowy procesu i wątku – dwa programy zapisujące naraz nie podmieniają sobie treści
        var tmp = $"{FilePath}.{Environment.ProcessId}.{Environment.CurrentManagedThreadId}.tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings.Clamped(), SettingsJsonContext.Default.AppSettings));
            File.Move(tmp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private void BackupCorrupt()
    {
        var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        File.Move(FilePath, $"{FilePath}.bad-{stamp}", overwrite: true);
    }
}
