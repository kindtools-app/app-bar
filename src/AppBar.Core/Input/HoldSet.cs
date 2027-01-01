namespace AppBar.Core.Input;

/// <summary>Powód trzymania paska otwartego. Każdy zwalniany osobno – koniec jednego nie chowa paska, gdy trwa inny.</summary>
[Flags]
public enum HoldReason
{
    None = 0,
    Menu = 1,
    OleDrag = 2,
    Reorder = 4,
    Settings = 8,
    /// <summary>Pokaz paska przy pierwszym uruchomieniu.</summary>
    Welcome = 16,
    /// <summary>Lista zawartości folderu pod paskiem.</summary>
    FolderList = 32,
}

public sealed class HoldSet
{
    private HoldReason reasons;

    public bool Any => reasons != HoldReason.None;

    public bool Has(HoldReason reason) => (reasons & reason) != 0;

    public void Set(HoldReason reason, bool on) => reasons = on ? reasons | reason : reasons & ~reason;
}
