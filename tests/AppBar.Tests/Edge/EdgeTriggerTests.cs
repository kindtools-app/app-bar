using System.Drawing;
using AppBar.Core.Edge;

namespace AppBar.Tests.Edge;

public class EdgeTriggerTests
{
    // strefa: x 700..1220 na monitorze od y=0; pasek po wysunięciu: 700..1220 × 0..140
    private static EdgeTrigger Make()
    {
        var e = new EdgeTrigger(new EdgeTriggerOptions());
        e.SetZone(700, 1220, 0);
        return e;
    }

    private static readonly RectangleF Bar = new(700, 0, 520, 140);

    private static EdgeTrigger Shown(long at = 0)
    {
        var e = Make();
        e.OnMouseMove(960, 0, at);
        e.Tick(at + 150);
        e.SetBarBounds(Bar);
        return e;
    }

    [Fact]
    public void Enters_zone_arms_then_shows_after_delay()
    {
        var e = Make();
        e.OnMouseMove(960, 0, 0);
        Assert.Equal(BarVisibility.Arming, e.State);
        Assert.Equal(150, e.NextDeadlineMs);
        Assert.False(e.WantsVisible);
        e.Tick(149);
        Assert.Equal(BarVisibility.Arming, e.State);
        e.Tick(150);
        Assert.Equal(BarVisibility.Shown, e.State);
        Assert.True(e.WantsVisible);
    }

    [Fact]
    public void Zone_is_only_the_top_pixels()
    {
        var e = Make();
        e.OnMouseMove(960, 2, 0); // ZoneHeightPx = 2 ⇒ y = 2 już poza strefą
        Assert.Equal(BarVisibility.Hidden, e.State);
        e.OnMouseMove(960, 1, 10);
        Assert.Equal(BarVisibility.Arming, e.State);
    }

    [Fact]
    public void Click_during_arming_cancels()
    {
        var e = Make();
        e.OnMouseMove(960, 0, 0);
        e.OnMouseDown(100);
        Assert.Equal(BarVisibility.Hidden, e.State);
        e.Tick(150);
        Assert.Equal(BarVisibility.Hidden, e.State);

        e.OnMouseMove(965, 0, 200); // nadal w strefie – nie uzbraja ponownie
        Assert.Equal(BarVisibility.Hidden, e.State);
        e.OnMouseMove(965, 300, 300); // wyjście ze strefy
        e.OnMouseMove(965, 0, 400);   // ponowne wejście – uzbraja
        Assert.Equal(BarVisibility.Arming, e.State);
    }

    [Fact]
    public void Leaving_zone_during_arming_cancels()
    {
        var e = Make();
        e.OnMouseMove(960, 0, 0);
        e.OnMouseMove(960, 50, 80);
        Assert.Equal(BarVisibility.Hidden, e.State);
        Assert.Null(e.NextDeadlineMs);
        e.Tick(150);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Outside_zone_width_never_arms()
    {
        var e = Make();
        e.OnMouseMove(699, 0, 0);
        e.OnMouseMove(1221, 0, 10);
        e.OnMouseMove(100, 0, 20);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Fullscreen_blocks_arming()
    {
        var e = Make();
        e.SetFullscreen(true);
        e.OnMouseMove(960, 0, 0);
        e.Tick(500);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Fullscreen_hides_shown_bar()
    {
        var e = Shown();
        e.SetFullscreen(true);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Fullscreen_cancels_arming()
    {
        var e = Make();
        e.OnMouseMove(960, 0, 0);
        e.SetFullscreen(true);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Leaving_bar_lingers_then_hides()
    {
        var e = Shown();
        e.OnMouseMove(960, 60, 900);  // nad paskiem
        Assert.Equal(BarVisibility.Shown, e.State);
        e.OnMouseMove(960, 400, 1000); // poza paskiem
        Assert.Equal(BarVisibility.Lingering, e.State);
        Assert.True(e.WantsVisible);
        Assert.Equal(1350, e.NextDeadlineMs);
        e.Tick(1349);
        Assert.Equal(BarVisibility.Lingering, e.State);
        e.Tick(1350);
        Assert.Equal(BarVisibility.Hidden, e.State);
        Assert.False(e.WantsVisible);
        Assert.Null(e.NextDeadlineMs);
    }

    [Fact]
    public void Returning_during_linger_keeps_shown()
    {
        var e = Shown();
        e.OnMouseMove(960, 400, 1000);
        e.OnMouseMove(960, 60, 1200);
        Assert.Equal(BarVisibility.Shown, e.State);
        Assert.Null(e.NextDeadlineMs);
        e.Tick(2000);
        Assert.Equal(BarVisibility.Shown, e.State);
    }

    [Fact]
    public void Staying_in_zone_after_reveal_keeps_shown_even_without_bounds()
    {
        var e = Make();
        e.OnMouseMove(960, 0, 0);
        e.Tick(150);
        e.OnMouseMove(961, 0, 200); // pasek jeszcze nie podał granic
        Assert.Equal(BarVisibility.Shown, e.State);
    }

    [Fact]
    public void Click_outside_while_lingering_hides_immediately()
    {
        var e = Shown();
        e.OnMouseMove(960, 400, 1000);
        e.OnMouseDown(1100);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Click_on_shown_bar_keeps_it_shown()
    {
        var e = Shown();
        e.OnMouseMove(960, 30, 900);
        e.OnMouseDown(950);
        Assert.Equal(BarVisibility.Shown, e.State);
    }

    [Fact]
    public void Dragging_reveals_without_delay_rules_change()
    {
        var e = Make();
        e.SetDragging(true);
        e.OnMouseMove(960, 0, 0);
        Assert.Equal(BarVisibility.Arming, e.State);
        e.Tick(150);
        Assert.Equal(BarVisibility.Shown, e.State);
    }

    [Fact]
    public void Pinned_is_always_shown()
    {
        var e = Make();
        e.SetPinned(true);
        Assert.Equal(BarVisibility.Shown, e.State);
        e.OnMouseMove(10, 900, 0);
        e.OnMouseDown(10);
        e.Tick(10_000);
        Assert.Equal(BarVisibility.Shown, e.State);
        e.SetPinned(false);
        e.OnMouseMove(10, 900, 10_001);
        Assert.Equal(BarVisibility.Lingering, e.State);
    }

    [Fact]
    public void Idle_has_no_deadline()
    {
        var e = Make();
        Assert.Equal(BarVisibility.Hidden, e.State);
        Assert.Null(e.NextDeadlineMs);
        e.OnMouseMove(100, 500, 0);
        Assert.Null(e.NextDeadlineMs);
    }

    [Fact]
    public void No_zone_set_never_arms()
    {
        var e = new EdgeTrigger(new EdgeTriggerOptions());
        e.OnMouseMove(0, 0, 0);
        Assert.Equal(BarVisibility.Hidden, e.State);
    }

    [Fact]
    public void Custom_delays_are_used()
    {
        var e = new EdgeTrigger(new EdgeTriggerOptions(RevealDelayMs: 400, HideDelayMs: 50));
        e.SetZone(0, 100, 0);
        e.OnMouseMove(50, 0, 0);
        Assert.Equal(400, e.NextDeadlineMs);
        e.Tick(400);
        e.SetBarBounds(new RectangleF(0, 0, 100, 100));
        e.OnMouseMove(50, 500, 1000);
        Assert.Equal(1050, e.NextDeadlineMs);
    }

    [Fact]
    public void HideNow_hides_shown_bar()
    {
        var e = Shown();
        e.HideNow();
        Assert.Equal(BarVisibility.Hidden, e.State);
        Assert.False(e.WantsVisible);
    }

    [Fact]
    public void HideNow_does_not_rearm_until_cursor_leaves_zone()
    {
        var e = Shown();
        e.HideNow();
        e.OnMouseMove(960, 0, 1000);
        Assert.Equal(BarVisibility.Hidden, e.State);
        e.OnMouseMove(960, 300, 1010);
        e.OnMouseMove(960, 0, 1020);
        Assert.Equal(BarVisibility.Arming, e.State);
    }

    [Fact]
    public void HideNow_is_ignored_when_pinned()
    {
        var e = Make();
        e.SetPinned(true);
        e.HideNow();
        Assert.Equal(BarVisibility.Shown, e.State);
    }
}
