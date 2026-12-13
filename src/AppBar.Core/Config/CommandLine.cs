namespace AppBar.Core.Config;

public static class CommandLine
{
    /// <summary>Wartość po fladze (<c>--settings D:\x.json</c>) albo null, gdy flagi lub wartości brak.</summary>
    public static string? Value(IReadOnlyList<string> args, string flag)
    {
        for (int i = 0; i < args.Count - 1; i++)
            if (args[i] == flag && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) return args[i + 1];
        return null;
    }
}
