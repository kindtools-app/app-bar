using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class LaunchErrorsTests
{
    [Theory]
    [InlineData(2)]   // plik
    [InlineData(3)]   // ścieżka
    [InlineData(15)]  // brak dysku (odłączony pendrive)
    [InlineData(21)]  // urządzenie nie gotowe (czytnik bez karty)
    [InlineData(53)]  // brak ścieżki sieciowej
    [InlineData(67)]  // brak udziału sieciowego
    [InlineData(123)] // zła nazwa
    public void Missing_target_codes_are_not_found(int win32)
    {
        Assert.True(LaunchErrors.IsNotFoundWin32(win32));
        Assert.True(LaunchErrors.IsNotFound(unchecked((int)(0x80070000u | (uint)win32))));
    }

    [Theory]
    [InlineData(5)]    // brak dostępu
    [InlineData(1155)] // brak skojarzenia
    public void Other_errors_are_not_not_found(int win32)
    {
        Assert.False(LaunchErrors.IsNotFoundWin32(win32));
        Assert.False(LaunchErrors.IsNotFound(unchecked((int)(0x80070000u | (uint)win32))));
    }

    [Fact]
    public void Non_win32_hresult_is_not_not_found()
    {
        Assert.False(LaunchErrors.IsNotFound(unchecked((int)0x80004005)));
    }
}
