namespace AppBar.Core.Input;

/// <summary>Dlaczego skrót się nie nadaje.</summary>
public enum HotkeyProblem
{
    None,
    /// <summary>Za mało klawiszy: sama litera, Shift z literą, Ctrl + C…</summary>
    TooSimple,
    /// <summary>Ctrl + Alt z literą to prawy Alt: ą, €, @.</summary>
    WritesText,
    /// <summary>Klawisz, którego nie obsługujemy.</summary>
    UnknownKey,
}

/// <summary>Skrót klawiszowy. W pliku: <c>Ctrl+Shift+Space</c>.</summary>
public readonly record struct Hotkey(bool Ctrl, bool Alt, bool Shift, int Key)
{
    public const string Default = "Ctrl+Shift+Space";

    private const int Space = 0x20, Tab = 0x09, F4 = 0x73;

    /// <summary>Klawisze spoza liter, cyfr i F1–F11 (F12 Windows rezerwuje dla debugera).</summary>
    private static readonly (string Name, int Key)[] Named =
    [
        ("Space", Space), ("Tab", Tab), ("Insert", 0x2D), ("Home", 0x24), ("End", 0x23), ("PageUp", 0x21), ("PageDown", 0x22),
        ("Left", 0x25), ("Up", 0x26), ("Right", 0x27), ("Down", 0x28), ("Pause", 0x13), ("`", 0xC0),
    ];

    public HotkeyProblem Problem
    {
        get
        {
            if (KeyName(Key) is null) return HotkeyProblem.UnknownKey;
            bool character = Key is >= '0' and <= '9' or >= 'A' and <= 'Z' or 0xC0;
            if (Ctrl && Alt && character) return HotkeyProblem.WritesText;
            if (!Ctrl && !Alt) return HotkeyProblem.TooSimple;
            if (character && !Shift) return HotkeyProblem.TooSimple; // Ctrl + C, Alt + F (menu programu)
            if (Alt && !Ctrl && Key is Tab or F4) return HotkeyProblem.TooSimple; // przełączanie i zamykanie okien
            return HotkeyProblem.None;
        }
    }

    /// <summary>Skrót z pliku; null, gdy jest niepoprawny.</summary>
    public static Hotkey? Parse(string? text)
    {
        bool ctrl = false, alt = false, shift = false;
        int key = 0;
        foreach (string part in (text ?? "").Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) ctrl = true;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
            else if (key == 0 && KeyOf(part) is int k) key = k;
            else return null;
        }
        var hotkey = new Hotkey(ctrl, alt, shift, key);
        return hotkey.Problem == HotkeyProblem.None ? hotkey : null;
    }

    public override string ToString() => string.Join('+', Parts(KeyName(Key) ?? "?"));

    /// <summary>Do pokazania: <c>Ctrl + Shift + Spacja</c>.</summary>
    public string Display(string spaceName) => string.Join(" + ", Parts(Key == Space ? spaceName : KeyName(Key) ?? "?"));

    private IEnumerable<string> Parts(string key)
    {
        if (Ctrl) yield return "Ctrl";
        if (Alt) yield return "Alt";
        if (Shift) yield return "Shift";
        yield return key;
    }

    private static string? KeyName(int key) => key switch
    {
        >= '0' and <= '9' or >= 'A' and <= 'Z' => ((char)key).ToString(),
        >= 0x70 and <= 0x7A => $"F{key - 0x6F}",
        _ => Named.FirstOrDefault(n => n.Key == key).Name,
    };

    private static int? KeyOf(string name)
    {
        for (int k = 1; k < 256; k++)
            if (string.Equals(KeyName(k), name, StringComparison.OrdinalIgnoreCase)) return k;
        return null;
    }
}
