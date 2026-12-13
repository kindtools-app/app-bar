using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class ShellNamesTests
{
    private const string AppsFolder = "::{4234D49B-0245-4DF3-B780-3893943456E1}";

    [Fact]
    public void Guid_prefix_becomes_shell_apps_folder() =>
        Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App",
            ShellNames.Normalize(AppsFolder + @"\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", null));

    [Fact]
    public void Bare_app_id_from_taskbar_gets_prefix() =>
        Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", ShellNames.Normalize("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", AppsFolder));

    [Fact]
    public void Bare_app_id_without_known_parent_gets_prefix() =>
        Assert.Equal(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", ShellNames.Normalize("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", null));

    [Fact]
    public void Desktop_app_id_in_apps_folder_gets_prefix() =>
        Assert.Equal(@"shell:AppsFolder\Microsoft.Windows.Explorer", ShellNames.Normalize("Microsoft.Windows.Explorer", AppsFolder.ToLowerInvariant()));

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App")]
    [InlineData(@"G:\My Drive\Plan!.gsheet")]
    [InlineData("https://example.com/!a")]
    [InlineData("Microsoft.Windows.Explorer")]
    public void Other_names_are_unchanged(string name) => Assert.Equal(name, ShellNames.Normalize(name, null));

    [Fact]
    public void Desktop_app_id_with_known_folder_path_in_apps_folder_gets_prefix() =>
        Assert.Equal(@"shell:AppsFolder\{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\notepad++.exe",
            ShellNames.Normalize(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Notepad++\notepad++.exe", AppsFolder));

    [Theory]
    [InlineData(@"shell:AppsFolder\X!App")]
    [InlineData(@"D:\Games\game.exe")]
    public void Already_usable_names_in_apps_folder_are_unchanged(string name) =>
        Assert.Equal(name, ShellNames.Normalize(name, AppsFolder));
}
