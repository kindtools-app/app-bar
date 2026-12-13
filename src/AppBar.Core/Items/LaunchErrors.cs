namespace AppBar.Core.Items;

/// <summary>Które błędy uruchomienia znaczą „tego już nie ma” (kafelek ze znakiem zapytania), a nie zwykłą awarię.</summary>
public static class LaunchErrors
{
    // plik, ścieżka, brak dysku, urządzenie nie gotowe, brak ścieżki sieciowej, brak udziału, zła nazwa
    private static readonly int[] NotFoundCodes = [2, 3, 15, 21, 53, 67, 123];

    public static bool IsNotFoundWin32(int error) => Array.IndexOf(NotFoundCodes, error) >= 0;

    /// <summary>HRESULT z kodem Win32 (FACILITY_WIN32, 0x8007xxxx).</summary>
    public static bool IsNotFound(int hresult) =>
        ((uint)hresult & 0xFFFF0000u) == 0x80070000u && IsNotFoundWin32(hresult & 0xFFFF);
}
