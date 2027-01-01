using System.Globalization;
using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public sealed class FolderListingTests : IDisposable
{
    private readonly string dir = Directory.CreateTempSubdirectory("appbar-lista").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    [Theory]
    [InlineData(@"C:\Users\a\Downloads", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"\\serwer\zdjecia", true)]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", false)] // Ten komputer
    [InlineData(@"shell:AppsFolder\x", false)]
    [InlineData(@"\\?\usb#vid", false)] // telefon
    [InlineData("", false)]
    public void Only_real_folders_have_a_list(string name, bool expected) => Assert.Equal(expected, FolderListing.CanList(name));

    [Fact]
    public void Newest_first_folders_among_files_without_hidden_ones()
    {
        var now = DateTime.Now;
        File.WriteAllText(Path.Combine(dir, "raport.pdf"), "");
        Directory.CreateDirectory(Path.Combine(dir, "Muzyka"));
        File.WriteAllText(Path.Combine(dir, "gra.lnk"), "");
        File.WriteAllText(Path.Combine(dir, "desktop.ini"), "");
        File.SetAttributes(Path.Combine(dir, "desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        File.SetLastWriteTime(Path.Combine(dir, "raport.pdf"), now.AddHours(1));
        Directory.SetLastWriteTime(Path.Combine(dir, "Muzyka"), now.AddHours(3));
        File.SetLastWriteTime(Path.Combine(dir, "gra.lnk"), now.AddHours(2));

        var list = FolderListing.Read(dir);
        Assert.Equal(["Muzyka", "gra", "raport.pdf"], list.Entries.Select(e => e.Name));
        Assert.Equal([true, false, false], list.Entries.Select(e => e.IsFolder));
        Assert.EndsWith("gra.lnk", list.Entries[1].Path);
        Assert.Equal(3, list.Total);

        var one = FolderListing.Read(dir, limit: 1);
        Assert.Equal((1, 3), (one.Entries.Count, one.Total));
    }

    [Fact]
    public void Old_file_downloaded_today_counts_as_new()
    {
        DateTime old = new(2019, 5, 5), today = new(2026, 1, 2);
        Assert.Equal(today, FolderListing.Newer(written: old, created: today));
        Assert.Equal(today, FolderListing.Newer(written: today, created: old));
    }

    [Fact]
    public void Missing_folder_is_an_error_not_an_empty_list() =>
        Assert.ThrowsAny<IOException>(() => FolderListing.Read(Path.Combine(dir, "nie-ma")));

    [Theory]
    [InlineData("2026-01-02T23:59", "dziś")]
    [InlineData("2026-01-03T00:01", "3 sty")] // zegar pliku w przyszłości
    [InlineData("2026-01-01T08:00", "wczoraj")]
    [InlineData("2025-12-28T08:00", "28 gru 2025")]
    public void Date_is_short(string changed, string expected) =>
        Assert.Equal(expected, FolderListing.When(DateTime.Parse(changed, CultureInfo.InvariantCulture), new DateTime(2026, 1, 2, 12, 0, 0),
            CultureInfo.GetCultureInfo("pl-PL"), "dziś", "wczoraj"));
}
