using System.Globalization;

namespace AppBar.Core.Items;

public sealed record FolderEntry(string Path, string Name, bool IsFolder, DateTime Changed);

/// <summary>Zawartość folderu do listy pod paskiem: od najnowszych, bez ukrytych.</summary>
/// <param name="Total">Ile pozycji ma folder (lista może być krótsza).</param>
public sealed record FolderListing(IReadOnlyList<FolderEntry> Entries, int Total)
{
    /// <summary>Tyle pokazuje lista; resztę widać w Eksploratorze.</summary>
    public const int Limit = 100;

    /// <summary>Folder z dysku albo sieci. „Ten komputer” i podobne nie mają ścieżki – otwiera je Eksplorator.</summary>
    public static bool CanList(string parsingName)
    {
        ArgumentNullException.ThrowIfNull(parsingName);
        return (parsingName.Length >= 3 && char.IsAsciiLetter(parsingName[0]) && parsingName[1] == ':' && parsingName[2] is '\\' or '/')
            || (parsingName.StartsWith(@"\\", StringComparison.Ordinal) && parsingName.Length > 2 && parsingName[2] is not ('?' or '.'));
    }

    /// <summary>Czyta folder; niedostępny → IOException / UnauthorizedAccessException.</summary>
    public static FolderListing Read(string path, int limit = Limit)
    {
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = false };
        var all = new List<FolderEntry>();
        foreach (var f in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            bool folder = (f.Attributes & FileAttributes.Directory) != 0;
            all.Add(new FolderEntry(f.FullName, folder ? f.Name : WithoutLinkExtension(f.Name), folder, Newer(f.LastWriteTime, f.CreationTime)));
        }
        var newest = all.OrderByDescending(e => e.Changed).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).Take(limit).ToList();
        return new FolderListing(newest, all.Count);
    }

    /// <summary>Plik pobrany albo skopiowany dziś ma nieraz starą datę zmiany – liczy się nowsza z dwóch.</summary>
    public static DateTime Newer(DateTime written, DateTime created) => written > created ? written : created;

    /// <summary>Skróty bez rozszerzenia, jak w Eksploratorze.</summary>
    private static string WithoutLinkExtension(string name) =>
        name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    /// <summary>„dziś”, „wczoraj”, „28 gru”, „28 gru 2025”.</summary>
    public static string When(DateTime changed, DateTime now, CultureInfo culture, string today, string yesterday)
    {
        int days = (now.Date - changed.Date).Days;
        return days == 0 ? today
            : days == 1 ? yesterday
            : changed.ToString(changed.Year == now.Year ? "d MMM" : "d MMM yyyy", culture);
    }
}
