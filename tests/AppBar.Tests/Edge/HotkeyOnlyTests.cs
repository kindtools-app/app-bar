using System.Drawing;
using AppBar.Core.Edge;

namespace AppBar.Tests.Edge;

public class HotkeyOnlyTests
{
    private static EdgeTrigger New()
    {
        var t = new EdgeTrigger(new EdgeTriggerOptions(100, 100, 2, HotkeyOnly: true));
        t.SetZone(0, 1000, 0);
        return t;
    }

    [Fact]
    public void Edge_does_nothing()
    {
        var t = New();
        t.OnMouseMove(500, 0, 0);
        t.Tick(5000);
        Assert.False(t.WantsVisible);
        Assert.Null(t.NextDeadlineMs);
    }

    [Fact]
    public void Shortcut_opens_and_only_shortcut_closes()
    {
        var t = New();
        t.Toggle();
        t.SetBarBounds(new RectangleF(400, 0, 200, 60));
        t.OnMouseMove(500, 30, 0);
        t.OnMouseMove(900, 700, 10);
        t.OnMouseDown(20);
        t.SetFullscreen(true);
        t.Tick(9999);
        Assert.True(t.WantsVisible);
        t.Toggle();
        Assert.False(t.WantsVisible);
    }

    [Fact]
    public void Menu_does_not_close_an_open_bar_and_settings_do_not_leave_a_closed_one_open()
    {
        var t = New();
        t.Toggle();
        t.SetPinned(true);
        t.SetPinned(false);
        Assert.True(t.WantsVisible);
        t.HideNow();
        Assert.False(t.WantsVisible);
        t.SetPinned(true);
        Assert.True(t.WantsVisible);
        t.SetPinned(false);
        Assert.False(t.WantsVisible);
    }

    [Fact]
    public void Shortcut_is_ignored_when_the_edge_opens_the_bar()
    {
        var t = new EdgeTrigger(new EdgeTriggerOptions());
        t.Toggle();
        Assert.False(t.WantsVisible);
    }
}
