using AppBar.Core.Config;

namespace AppBar.Core.Items;

/// <summary>
/// Ponowne wczytanie brakujących ikon (kafelek ze znakiem zapytania), gdy dysk pojawia się po starcie paska –
/// np. Google Drive montuje G: kilka sekund po zalogowaniu. Wyzwalacze: podłączenie woluminu
/// (WM_DEVICECHANGE) i krótki okres sprawdzania co kilka sekund po starcie.
/// </summary>
public static class IconRetry
{
    /// <summary>Opóźnienie po podłączeniu woluminu – dysk potrzebuje chwili, zanim pliki są widoczne.</summary>
    public const int DriveArrivalDelayMs = 1500;

    /// <summary>Co ile sprawdzać brakujące ikony po starcie.</summary>
    public const int PollIntervalMs = 5000;

    /// <summary>Jak długo po starcie sprawdzać (potem tylko podłączenie dysku).</summary>
    public const int PollWindowMs = 120_000;

    private const uint DbtDeviceArrival = 0x8000, DbtDevTypVolume = 2;

    /// <summary>Indeksy kafelków bez ikony, które mają ikonę z dysku (bez separatorów i kafelków akcji).</summary>
    public static IReadOnlyList<int> Missing(IReadOnlyList<ItemKind> kinds, IReadOnlyList<bool> hasIcon)
    {
        if (kinds.Count != hasIcon.Count) return [];
        var result = new List<int>();
        for (int i = 0; i < kinds.Count; i++)
            if (kinds[i] is not (ItemKind.Separator or ItemKind.Action) && !hasIcon[i]) result.Add(i);
        return result;
    }

    /// <summary>Czy dalej sprawdzać co <see cref="PollIntervalMs"/>: tylko w pierwszych 2 minutach i tylko, gdy czegoś brakuje.</summary>
    public static bool KeepPolling(long sinceStartMs, bool anyMissing) => anyMissing && sinceStartMs < PollWindowMs;

    /// <summary>WM_DEVICECHANGE: nowy wolumin (dysk, pendrive, dysk sieciowy/wirtualny z rozgłoszeniem).</summary>
    public static bool IsVolumeArrival(uint wParam, uint deviceType) => wParam == DbtDeviceArrival && deviceType == DbtDevTypVolume;
}
