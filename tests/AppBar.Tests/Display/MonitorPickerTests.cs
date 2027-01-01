using System.Drawing;
using AppBar.Core.Display;

namespace AppBar.Tests.Display;

public class MonitorPickerTests
{
    private static MonitorInfo Mon(string name, bool primary, bool isVirtual, int x = 0) =>
        new(name, new Rectangle(x, 0, 1920, 1080), new Rectangle(x, 0, 1920, 1040), primary, isVirtual, 96);

    [Fact]
    public void Prefers_physical_primary()
    {
        var picked = MonitorPicker.Pick(new[] { Mon("V", false, true, 1920), Mon("P", true, false) });
        Assert.Equal("P", picked?.DeviceName);
    }

    [Fact]
    public void Virtual_primary_falls_back_to_physical()
    {
        var picked = MonitorPicker.Pick(new[] { Mon("V", true, true), Mon("P", false, false, 1920) });
        Assert.Equal("P", picked?.DeviceName);
    }

    [Fact]
    public void Only_virtual_returns_primary()
    {
        var picked = MonitorPicker.Pick(new[] { Mon("V2", false, true, 1920), Mon("V1", true, true) });
        Assert.Equal("V1", picked?.DeviceName);
    }

    [Fact]
    public void Chosen_monitor_wins_over_primary()
    {
        var all = new[] { Mon("P", true, false) with { Id = "id-p" }, Mon("S", false, false, 1920) with { Id = "id-s" }, Mon("V", false, true, 3840) with { Id = "id-v" } };
        Assert.Equal("S", MonitorPicker.Pick(all, "ID-S")?.DeviceName);
        Assert.Equal("V", MonitorPicker.Pick(all, "id-v")?.DeviceName); // jawny wybór, także wirtualny
        Assert.Equal("P", MonitorPicker.Pick(all, "")?.DeviceName);
    }

    [Fact]
    public void Disconnected_choice_falls_back_to_primary() =>
        Assert.Equal("P", MonitorPicker.Pick(new[] { Mon("S", false, false, 1920) with { Id = "id-s" }, Mon("P", true, false) }, "gone")?.DeviceName);

    [Fact]
    public void Window_belongs_to_the_monitor_under_its_centre()
    {
        var left = Mon("L", true, false);
        Assert.True(left.Shows(new Rectangle(-8, -8, 1936, 1096)));
        Assert.False(left.Shows(new Rectangle(1920, 0, 1920, 1080)));
    }

    [Fact]
    public void Empty_returns_null() => Assert.Null(MonitorPicker.Pick(Array.Empty<MonitorInfo>()));

    [Fact]
    public void Several_physical_non_primary_takes_first()
    {
        var picked = MonitorPicker.Pick(new[] { Mon("V", true, true), Mon("P1", false, false, 1920), Mon("P2", false, false, 3840) });
        Assert.Equal("P1", picked?.DeviceName);
    }
}
