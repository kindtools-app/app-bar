using AppBar.Core.Display;

namespace AppBar.Tests.Display;

public class WindowFitTests
{
    [Fact]
    public void Tall_window_ends_above_the_taskbar_and_starts_below_the_bar()
    {
        double h = WindowFit.MaxHeight(0, 1040, 128);
        double top = WindowFit.Top(0, 1040, 128, h);
        Assert.Equal(128, top);
        Assert.Equal(1040, top + h);
    }

    [Fact]
    public void Short_window_stays_centred() => Assert.Equal(270, WindowFit.Top(0, 1040, 76, 500));

    [Fact]
    public void Low_screen_gives_all_its_height_to_the_window()
    {
        Assert.Equal(560, WindowFit.MaxHeight(0, 560, 128));
        Assert.Equal(0, WindowFit.Top(0, 560, 128, 560));
    }

    [Fact]
    public void Monitor_above_the_main_one() => Assert.Equal(-1080 + 76, WindowFit.Top(-1080, -40, 76, 964));

    [Theory]
    [InlineData(200, 500, 200)] // mieści się – zostaje tam, gdzie je postawiono
    [InlineData(200, 900, 140)]
    [InlineData(300, 964, 76)]
    public void Grown_window_moves_up_only_as_much_as_needed(double top, double height, double expected) =>
        Assert.Equal(expected, WindowFit.KeepInside(0, 1040, 76, top, height));
}
