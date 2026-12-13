using AppBar.Core.Input;

namespace AppBar.Tests.Input;

public class ClickGestureTests
{
    private const int Slop = 4;

    [Fact]
    public void Press_and_release_on_same_item_clicks()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        Assert.Equal(2, g.Up(2, 101, 11));
    }

    [Fact]
    public void Release_on_other_item_does_not_click()
    {
        var g = new ClickGesture(Slop);
        g.Down(3, 100, 10);
        Assert.Null(g.Up(1, 102, 10));
    }

    [Fact]
    public void Moving_beyond_slop_cancels_even_back_on_same_item()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        g.Move(60, 10);
        Assert.Null(g.Up(2, 100, 10));
    }

    [Fact]
    public void Release_without_press_does_not_click()
    {
        var g = new ClickGesture(Slop);
        Assert.Null(g.Up(2, 100, 10));
    }

    [Fact]
    public void Gesture_is_consumed_by_release()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        g.Up(2, 100, 10);
        Assert.Null(g.Up(2, 100, 10));
    }

    [Fact]
    public void Press_on_empty_space_does_not_click()
    {
        var g = new ClickGesture(Slop);
        g.Down(-1, 100, 10);
        Assert.Null(g.Up(-1, 100, 10));
    }

    [Fact]
    public void Move_beyond_slop_on_item_starts_drag_once()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        Assert.False(g.Move(102, 10));
        Assert.True(g.Move(110, 10));
        Assert.True(g.Dragging);
        Assert.False(g.Move(130, 10));
        Assert.Equal(2, g.PressedIndex);
    }

    [Fact]
    public void Move_on_empty_space_never_starts_drag()
    {
        var g = new ClickGesture(Slop);
        g.Down(-1, 100, 10);
        Assert.False(g.Move(150, 10));
        Assert.False(g.Dragging);
    }

    [Fact]
    public void Release_after_drag_is_not_click_and_next_click_works()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        g.Move(150, 10);
        Assert.Null(g.Up(2, 100, 10));
        Assert.False(g.Dragging);
        g.Down(3, 50, 10);
        Assert.Equal(3, g.Up(3, 50, 10));
    }

    [Fact]
    public void Cancel_ends_drag_without_click()
    {
        var g = new ClickGesture(Slop);
        g.Down(2, 100, 10);
        g.Move(150, 10);
        g.Cancel();
        Assert.False(g.Dragging);
        Assert.Null(g.Up(2, 150, 10));
    }

    [Fact]
    public void Vertical_slop_is_separate()
    {
        var g = new ClickGesture(4, 10);
        g.Down(1, 100, 10);
        Assert.False(g.Move(100, 18));
        Assert.True(g.Move(100, 21));
    }
}
