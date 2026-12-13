using AppBar.Core.Config;

namespace AppBar.Core.Items;

/// <summary>
/// Co wolno położyć na pasku: foldery, programy (w tym skróty, .url ze Steam, aplikacje ze Sklepu) i dowolne pliki
/// (dokumenty). Nie: adresy stron przeciągnięte z przeglądarki (to nie są pliki).
/// </summary>
public static class ItemClassifier
{
    private static readonly string[] ProgramExtensions = [".exe", ".lnk", ".url", ".appref-ms"];

    public static ItemKind? Classify(string parsingName, bool isFolder)
    {
        if (string.IsNullOrWhiteSpace(parsingName)) return null;
        if (parsingName.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            parsingName.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return null;
        if (parsingName.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase)) return ItemKind.Program;
        if (isFolder) return ItemKind.Folder;

        foreach (var ext in ProgramExtensions)
            if (parsingName.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return ItemKind.Program;
        return ItemKind.File;
    }
}
