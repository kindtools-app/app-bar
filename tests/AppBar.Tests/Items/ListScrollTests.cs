using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class ListScrollTests
{
    [Fact]
    public void Arrows_keep_the_chosen_row_visible()
    {
        var s = new ListScroll(count: 20, visible: 8, rowHeight: 10);
        s.Move(1);
        Assert.Equal((0, 0), (s.Selected, s.Offset));
        for (int i = 0; i < 8; i++) s.Move(1);
        Assert.Equal((8, 10), (s.Selected, s.Offset));
        s.Move(1_000_000);
        Assert.Equal((19, 120), (s.Selected, s.Offset));
        s.Move(-1_000_000);
        Assert.Equal((0, 0), (s.Selected, s.Offset));
    }

    [Fact]
    public void Home_and_End_work_before_anything_is_chosen()
    {
        var end = new ListScroll(count: 20, visible: 8, rowHeight: 10);
        end.MoveToEnd();
        Assert.Equal((19, 120), (end.Selected, end.Offset));
        end.MoveToStart();
        Assert.Equal((0, 0), (end.Selected, end.Offset));

        var home = new ListScroll(count: 20, visible: 8, rowHeight: 10);
        home.ScrollBy(50); // lista przewinięta kółkiem
        home.MoveToStart();
        Assert.Equal((0, 0), (home.Selected, home.Offset));

        var empty = new ListScroll(0, 1, 10);
        empty.MoveToEnd();
        empty.MoveToStart();
        Assert.Equal(-1, empty.Selected);
    }

    [Fact]
    public void Mouse_finds_rows_after_scrolling()
    {
        var s = new ListScroll(20, 8, 10);
        s.ScrollBy(15);
        Assert.Equal(1, s.RowAt(0));
        Assert.Equal(2, s.RowAt(5));
        Assert.Equal(-1, s.RowAt(80));
        Assert.Equal(-1, s.RowAt(-1));
        s.ScrollBy(-999);
        Assert.Equal(0, s.Offset);
    }

    [Fact]
    public void Short_and_empty_lists_do_not_scroll()
    {
        var s = new ListScroll(2, 8, 10);
        s.ScrollBy(100);
        Assert.Equal(0, s.Offset);
        Assert.Equal(-1, s.RowAt(25));
        var empty = new ListScroll(0, 1, 10);
        empty.Move(1);
        Assert.Equal(-1, empty.Selected);
    }
}
