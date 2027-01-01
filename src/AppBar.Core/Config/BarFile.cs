using System.Text.Json;
using System.Text.Json.Nodes;

namespace AppBar.Core.Config;

/// <summary>
/// Eksport i import paska: pozycje i wygląd w jednym pliku, do przeniesienia na inny komputer. Język, motyw, monitor
/// i aktualizacje zostają na swoim komputerze. Ścieżki z folderu użytkownika są zapisywane jako <c>%USERPROFILE%\…</c>.
/// </summary>
public static class BarFile
{
    public const string Extension = ".appbar";
    private const string FormatName = "format", Format = "kindtools-app-bar", UserProfile = "%USERPROFILE%";

    private static readonly string[] Exported =
    [
        "version", "maxScale", "waveRange", "revealDelayMs", "hideDelayMs", "hideInFullscreen",
        "glassOpacity", "accentArgb", "accentStrength",
        "openByHotkey", "hotkey", "hideAfterClick", "folderList", "secondRow", "items",
    ];

    public static string Write(AppSettings settings, string userProfile)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var portable = settings with { Items = [.. settings.Items.Select(i => MapPaths(i, p => ToPortable(p, userProfile)))] };
        var all = SettingsJson.ToNode(portable);
        var root = new JsonObject { [FormatName] = Format };
        foreach (string name in Exported)
            if (all[name] is { } value) root[name] = value.DeepClone();
        return SettingsJson.Write(root);
    }

    /// <summary>Pasek z pliku albo null, gdy to nie jest plik paska.</summary>
    public static AppSettings? Read(string text, string userProfile)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject root || root["items"] is not JsonArray) return null;
            if (root[FormatName] is not JsonValue f || !f.TryGetValue(out string? format) || format != Format) return null;
            var s = SettingsJson.Parse(text);
            // ścieżki najpierw: Clamped uzupełnia z nich brakujące nazwy
            return (s with { Items = [.. (s.Items ?? []).OfType<BarItem>().Select(i => MapPaths(i, p => FromPortable(p, userProfile)))] }).Clamped();
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Pozycje i wygląd z <paramref name="imported"/>, reszta z pliku ustawień.</summary>
    public static AppSettings Apply(AppSettings file, AppSettings imported)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(imported);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return file with
        {
            MaxScale = imported.MaxScale,
            WaveRange = imported.WaveRange,
            RevealDelayMs = imported.RevealDelayMs,
            HideDelayMs = imported.HideDelayMs,
            HideInFullscreen = imported.HideInFullscreen,
            GlassOpacity = imported.GlassOpacity,
            AccentArgb = imported.AccentArgb,
            AccentStrength = imported.AccentStrength,
            OpenByHotkey = imported.OpenByHotkey,
            Hotkey = imported.Hotkey,
            HideAfterClick = imported.HideAfterClick,
            FolderList = imported.FolderList,
            SecondRow = imported.SecondRow,
            // ręcznie sklejony plik może powtarzać id, a po nim pasek i okno edycji znajdują pozycję
            Items = [.. imported.Items.Select(i => ids.Add(i.Id) ? i : i with { Id = BarItem.NewId() })],
            UnknownItems = imported.UnknownItems,
        };
    }

    private static BarItem MapPaths(BarItem item, Func<string, string> map) => item with
    {
        ParsingName = item.ParsingName is null ? "" : map(item.ParsingName),
        CustomIconPath = item.CustomIconPath is null ? null : map(item.CustomIconPath),
    };

    private static string ToPortable(string path, string userProfile)
    {
        string root = userProfile.TrimEnd('\\');
        return root.Length > 0 && path.StartsWith(root + @"\", StringComparison.OrdinalIgnoreCase) ? UserProfile + path[root.Length..] : path;
    }

    private static string FromPortable(string path, string userProfile) =>
        path.StartsWith(UserProfile + @"\", StringComparison.OrdinalIgnoreCase) ? userProfile.TrimEnd('\\') + path[UserProfile.Length..] : path;
}
