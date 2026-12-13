using AppBar.Core.Edge;

namespace AppBar.Tests.Edge;

public class HookWatchTests
{
    [Fact]
    public void First_check_only_remembers()
    {
        Assert.False(new HookWatch().Check(10, 10, 0));
    }

    [Fact]
    public void Cursor_moved_without_hook_events_means_the_hook_is_gone()
    {
        var w = new HookWatch();
        w.Check(10, 10, 5);
        Assert.True(w.Check(300, 40, 5));
    }

    [Fact]
    public void Cursor_moved_with_hook_events_is_fine()
    {
        var w = new HookWatch();
        w.Check(10, 10, 5);
        Assert.False(w.Check(300, 40, 9));
    }

    [Fact]
    public void Cursor_standing_still_is_fine_even_without_events()
    {
        var w = new HookWatch();
        w.Check(10, 10, 5);
        Assert.False(w.Check(10, 10, 5));
    }

    [Fact]
    public void After_a_reinstall_the_next_check_starts_from_the_new_position()
    {
        var w = new HookWatch();
        w.Check(10, 10, 5);
        Assert.True(w.Check(300, 40, 5)); // dead → reinstall
        Assert.False(w.Check(300, 40, 5)); // nothing moved since
        Assert.False(w.Check(320, 40, 6)); // the new hook sees moves
    }
}
