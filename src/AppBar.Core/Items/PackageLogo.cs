using System.Globalization;

namespace AppBar.Core.Items;

/// <summary>
/// Logo aplikacji ze Sklepu: Windows oddaje je na kolorowym kwadracie z małym logo w środku, ale paczka ma też
/// osobne pliki w wielu rozmiarach (jak w menu Start). Wybieramy najlepszy z listy plików folderu paczki.
/// </summary>
public static class PackageLogo
{
    /// <summary>
    /// Nazwa najlepszego pliku dla logo <paramref name="logoPath"/> (np. <c>Assets\Square44x44Logo.png</c>) przy
    /// potrzebnym rozmiarze <paramref name="px"/>, albo null. Kolejność: przezroczyste <c>targetsize-N_altform-unplated</c>,
    /// zwykłe <c>targetsize-N</c>, <c>scale-S</c> (największe), sam plik. W grupie – najmniejszy ≥ px, inaczej największy.
    /// Warianty kontrastowe i jasnego motywu są pomijane.
    /// </summary>
    public static string? Pick(IEnumerable<string> fileNames, string logoPath, int px)
    {
        ArgumentNullException.ThrowIfNull(fileNames);
        string file = Path.GetFileName(logoPath ?? "");
        string stem = Path.GetFileNameWithoutExtension(file);
        string ext = Path.GetExtension(file);
        if (stem.Length == 0) return null;

        var unplated = new List<(int Size, string Name)>();
        var plated = new List<(int Size, string Name)>();
        var scaled = new List<(int Size, string Name)>();
        string? plain = null;

        foreach (var name in fileNames)
        {
            if (!name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) continue;
            if (name.Length == file.Length)
            {
                if (name.Equals(file, StringComparison.OrdinalIgnoreCase)) plain = name;
                continue;
            }
            if (!name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)) continue;
            string q = name[(stem.Length + 1)..^ext.Length].ToLowerInvariant(); // np. targetsize-256_altform-unplated
            if (TryNumber(q, "targetsize-", "_altform-unplated", out int t)) unplated.Add((t, name));
            else if (TryNumber(q, "targetsize-", "", out t)) plated.Add((t, name));
            else if (TryNumber(q, "scale-", "", out t)) scaled.Add((t, name));
        }

        return Best(unplated, px) ?? Best(plated, px) ?? Best(scaled, int.MaxValue) ?? plain;
    }

    private static bool TryNumber(string q, string prefix, string suffix, out int n)
    {
        n = 0;
        if (!q.StartsWith(prefix, StringComparison.Ordinal) || !q.EndsWith(suffix, StringComparison.Ordinal)) return false;
        string digits = q[prefix.Length..^suffix.Length];
        return digits.Length > 0 && digits.All(char.IsAsciiDigit)
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out n);
    }

    private static string? Best(List<(int Size, string Name)> list, int px)
    {
        if (list.Count == 0) return null;
        var bigEnough = list.Where(c => c.Size >= px).OrderBy(c => c.Size).ToList();
        return bigEnough.Count > 0 ? bigEnough[0].Name : list.MaxBy(c => c.Size).Name;
    }
}
