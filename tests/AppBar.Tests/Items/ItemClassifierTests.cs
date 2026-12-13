using AppBar.Core.Config;
using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class ItemClassifierTests
{
    [Fact]
    public void Folder_is_folder()
    {
        Assert.Equal(ItemKind.Folder, ItemClassifier.Classify(@"D:\Projects", isFolder: true));
    }

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\Users\x\Desktop\Chrome.lnk")]
    [InlineData(@"C:\Users\x\Desktop\Microsoft Flight Simulator (2020).url")]
    [InlineData(@"C:\Users\x\Desktop\Tool.appref-ms")]
    public void Exe_lnk_url_appref_are_programs(string path)
    {
        Assert.Equal(ItemKind.Program, ItemClassifier.Classify(path, isFolder: false));
    }

    [Fact]
    public void AppsFolder_is_program()
    {
        Assert.Equal(ItemKind.Program,
            ItemClassifier.Classify(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", isFolder: false));
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://example.com/page")]
    public void Http_url_is_rejected(string url)
    {
        Assert.Null(ItemClassifier.Classify(url, isFolder: false));
    }

    [Theory]
    [InlineData(@"G:\My Drive\BUDŻET.xlsx")]
    [InlineData(@"C:\Docs\umowa.pdf")]
    [InlineData(@"C:\notes\todo.txt")]
    [InlineData(@"G:\My Drive\Plan.gsheet")]
    [InlineData(@"C:\Docs\README")]
    public void Document_files_are_files(string path)
    {
        Assert.Equal(ItemKind.File, ItemClassifier.Classify(path, isFolder: false));
    }

    [Fact]
    public void Extension_case_insensitive()
    {
        Assert.Equal(ItemKind.Program, ItemClassifier.Classify(@"E:\SETUP.EXE", isFolder: false));
    }

    [Fact]
    public void Http_folder_flag_does_not_make_url_a_folder()
    {
        Assert.Null(ItemClassifier.Classify("https://example.com/", isFolder: true));
    }
}
