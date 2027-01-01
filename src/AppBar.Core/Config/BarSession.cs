namespace AppBar.Core.Config;

/// <summary>
/// Plik ustawień widziany przez pasek. Gdy plik był zajęty przy starcie, pasek działa na domyślnych wartościach, ale
/// jego lista nie zastępuje listy z pliku: nowe pozycje są do niej dopisywane, a pasek wczytuje całość, gdy tylko się da.
/// </summary>
public sealed class BarSession(SettingsStore store)
{
    private IReadOnlyList<BarItem> unsaved = [];

    /// <summary>False: pliku nie udało się jeszcze odczytać (<see cref="TryRecover"/>).</summary>
    public bool Loaded { get; private set; }

    public AppSettings Start(int attempts = 10, int delayMs = 50)
    {
        Loaded = store.TryLoadCurrent(out var s, attempts, delayMs);
        return s;
    }

    /// <summary>Bieżący plik; false, gdy niedostępny (na pasku zostaje to, co było).</summary>
    public bool TryRead(out AppSettings settings, int attempts = 5)
    {
        if (!Loaded) return TryRecover(out settings, attempts);
        return store.TryLoadCurrent(out settings, attempts);
    }

    /// <summary>Kolejna próba odczytu po nieudanym starcie; zapisuje też pozycje dodane w międzyczasie.</summary>
    public bool TryRecover(out AppSettings settings, int attempts = 1)
    {
        if (!store.TryLoadCurrent(out settings, attempts)) return false;
        if (unsaved.Count > 0)
        {
            var added = unsaved;
            try
            {
                settings = store.Update(f => SettingsMerge.WithAddedItems(f, added));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
        unsaved = [];
        Loaded = true;
        return true;
    }

    /// <summary>Lista z paska do pliku. Plik niedostępny → wyjątek jak w <see cref="SettingsStore.UpdateWithRetry"/>.</summary>
    /// <returns>Zapisany stan do pokazania, gdy różni się od paska (pierwszy udany odczyt); inaczej null.</returns>
    public AppSettings? SaveItems(IReadOnlyList<BarItem> items)
    {
        if (Loaded)
        {
            store.UpdateWithRetry(f => SettingsMerge.WithItems(f, items));
            return null;
        }
        unsaved = items;
        var saved = store.UpdateWithRetry(f => SettingsMerge.WithAddedItems(f, items));
        unsaved = [];
        Loaded = true;
        return saved;
    }
}
