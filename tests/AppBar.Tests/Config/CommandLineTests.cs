using AppBar.Core.Config;

namespace AppBar.Tests.Config;

public class CommandLineTests
{
    [Fact]
    public void Value_after_flag_is_returned()
    {
        Assert.Equal(@"D:\t\s.json", CommandLine.Value(["--warp", "--settings", @"D:\t\s.json"], "--settings"));
    }

    [Fact]
    public void Missing_flag_gives_null()
    {
        Assert.Null(CommandLine.Value(["--warp"], "--settings"));
    }

    [Fact]
    public void Flag_without_value_gives_null()
    {
        Assert.Null(CommandLine.Value(["--settings"], "--settings"));
    }

    [Fact]
    public void Next_flag_is_not_a_value()
    {
        Assert.Null(CommandLine.Value(["--settings", "--warp"], "--settings"));
    }
}
