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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RunAsAdmin = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SecondRow = false)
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
    /// <summary>Monitor paska (<see cref="Display.MonitorInfo.Id"/>); pusty = główny. Odłączony: pasek jest na głównym, wybór zostaje.</summary>
    public string Monitor { get; set; } = "";
    /// <summary>Pasek otwiera i zamyka tylko skrót (<see cref="Hotkey"/>); krawędź ekranu nie działa.</summary>
    public bool OpenByHotkey { get; set; }
    public string Hotkey { get; set; } = Input.Hotkey.Default;
    /// <summary>Przy otwieraniu skrótem: pasek chowa się po uruchomieniu programu.</summary>
    public bool HideAfterClick { get; set; } = true;
    /// <summary>
    /// Kliknięcie w folder pokazuje listę plików pod paskiem; false – otwiera Eksplorator. Plik sprzed 1.1 nie ma tej opcji,
    /// więc po aktualizacji zostaje Eksplorator; nowa instalacja zaczyna od listy (<see cref="ForNewInstall"/>).
    /// </summary>
    public bool FolderList { get; set; }

    /// <summary>Początkowy stan, gdy pliku ustawień jeszcze nie ma.</summary>
    public static AppSettings ForNewInstall() => new() { FolderList = true };
    /// <summary>Drugi rząd ikon (<see cref="BarItem.SecondRow"/>).</summary>
    public bool SecondRow { get; set; }
    public IReadOnlyList<BarItem> Items { get; init; } = [];

    /// <summary>Pozycje, których ta wersja nie rozumie (plik z nowszej): niewidoczne na pasku, wracają do pliku przy zapisie.</summary>
    [JsonIgnore]
    public IReadOnlyList<UnknownItem> UnknownItems { get; init; } = [];

    /// <summary>Opcje, których ta wersja nie zna – przepisywane bez zmian.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Unknown { get; set; }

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
        Monitor = Monitor ?? "",
        Hotkey = (Input.Hotkey.Parse(Hotkey) ?? Input.Hotkey.Parse(Input.Hotkey.Default))!.Value.ToString(),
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
        return AppBar.Core.Items.ItemRows.Normalize(list);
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
    /// <summary>
    /// Na plik trafiają tylko opcje zmienione względem <paramref name="baseline"/> (stanu, który pokazywało okno). Okno
    /// otwarte, gdy plik był zajęty, zna tylko wartości domyślne – nie może nimi nadpisać prawdziwych.
    /// </summary>
    public static AppSettings WithOptions(AppSettings file, AppSettings baseline, AppSettings options)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(options);
        T Pick<T>(Func<AppSettings, T> field) =>
            EqualityComparer<T>.Default.Equals(field(options), field(baseline)) ? field(file) : field(options);
        // pozycje i stan sprawdzania aktualizacji zapisuje kto inny – okno ustawień ich nie rusza
        return file with
        {
            MaxScale = Pick(s => s.MaxScale),
            WaveRange = Pick(s => s.WaveRange),
            RevealDelayMs = Pick(s => s.RevealDelayMs),
            HideDelayMs = Pick(s => s.HideDelayMs),
            HideInFullscreen = Pick(s => s.HideInFullscreen),
            GlassOpacity = Pick(s => s.GlassOpacity),
            AccentArgb = Pick(s => s.AccentArgb),
            AccentStrength = Pick(s => s.AccentStrength),
            Language = Pick(s => s.Language),
            Theme = Pick(s => s.Theme),
            CheckForUpdates = Pick(s => s.CheckForUpdates),
            Monitor = Pick(s => s.Monitor),
            OpenByHotkey = Pick(s => s.OpenByHotkey),
            Hotkey = Pick(s => s.Hotkey),
            HideAfterClick = Pick(s => s.HideAfterClick),
            FolderList = Pick(s => s.FolderList),
            SecondRow = Pick(s => s.SecondRow),
        };
    }

    /// <summary>Pozycje z pliku i te dodane na pasku, zanim plik dało się odczytać.</summary>
    public static AppSettings WithAddedItems(AppSettings file, IReadOnlyList<BarItem> added)
    {
        ArgumentNullException.ThrowIfNull(file);
        var known = file.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        return file with { Items = [.. file.Items, .. added.Where(i => !known.Contains(i.Id))] };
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
[JsonSerializable(typeof(BarItem))]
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
        if (!File.Exists(FilePath)) return AppSettings.ForNewInstall();
        try
        {
            return SettingsJson.Parse(File.ReadAllText(FilePath)).Clamped();
        }
        catch (JsonException)
        {
            // kopia czytana najpierw: gdy jest zajęta, wyjątek wychodzi, zanim cokolwiek ruszymy – następna próba się uda
            var lastGood = ReadLastGood();
            BackupCorrupt();
            if (lastGood is null) return new AppSettings();
            Save(lastGood);
            return lastGood;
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
            using (var file = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(System.Text.Encoding.UTF8.GetBytes(SettingsJson.Write(settings.Clamped())));
                file.Flush(flushToDisk: true); // zanik prądu tuż po zapisie nie zostawia pliku z samymi zerami
            }
            KeepLastGood();
            File.Move(tmp, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>Kopia poprzedniego stanu pliku, na wypadek uszkodzenia.</summary>
    public string LastGoodPath => FilePath + ".bak";

    private void KeepLastGood()
    {
        try
        {
            if (File.Exists(FilePath)) File.Copy(FilePath, LastGoodPath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // kopia zajęta (antywirus) – zostaje starsza, zapis ustawień jest ważniejszy
        }
    }

    /// <summary>Ostatni dobry stan; null, gdy kopii brak albo też jest zła.</summary>
    private AppSettings? ReadLastGood()
    {
        try
        {
            if (!File.Exists(LastGoodPath)) return null;
            return SettingsJson.Parse(File.ReadAllText(LastGoodPath)).Clamped();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void BackupCorrupt()
    {
        var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        File.Move(FilePath, $"{FilePath}.bad-{stamp}", overwrite: true);
    }
}
