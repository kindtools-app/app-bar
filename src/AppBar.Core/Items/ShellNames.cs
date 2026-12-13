namespace AppBar.Core.Items;

/// <summary>
/// Nazwy elementów powłoki do zapisu. Aplikacje z listy „Wszystkie aplikacje” (np. przypięte do paska zadań) przychodzą
/// jako goły identyfikator („Microsoft.WindowsCalculator_8wekyb3d8bbwe!App”) albo z prefiksem GUID – zapisujemy je jako shell:AppsFolder\….
/// </summary>
public static class ShellNames
{
    public const string AppsFolderGuid = "::{4234D49B-0245-4DF3-B780-3893943456E1}";
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    public static string Normalize(string name, string? parentName)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.StartsWith(AppsFolderGuid + @"\", StringComparison.OrdinalIgnoreCase))
            return AppsFolderPrefix + name[(AppsFolderGuid.Length + 1)..];
        bool bare = name.Length > 0 && !name.Contains('\\') && !name.Contains(':');
        // w folderze aplikacji każda nazwa to identyfikator – też taki ze ścieżką „{GUID znanego folderu}\…\x.exe”;
        // zostawiamy tylko gotowe nazwy powłoki i zwykłe ścieżki dysku
        bool usable = name.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || name.StartsWith("::", StringComparison.Ordinal)
            || (name.Length > 2 && name[1] == ':' && name[2] == '\\');
        if (name.Length > 0 && !usable && string.Equals(parentName, AppsFolderGuid, StringComparison.OrdinalIgnoreCase))
            return AppsFolderPrefix + name;
        if (bare && parentName is null && name.Contains('!')) return AppsFolderPrefix + name; // identyfikator pakietu
        return name;
    }
}
