using AppBar.Core.Input;

namespace AppBar.Tests.Input;

public class ReleaseWatchTests
{
    [Fact]
    public void Held_button_never_reports_release()
    {
        var w = new ReleaseWatch(0.25f);
        for (int i = 0; i < 100; i++) Assert.False(w.Step(buttonDown: true, dt: 0.1f));
    }

    [Fact]
    public void Short_release_is_ignored_because_button_up_message_may_still_be_queued()
    {
        var w = new ReleaseWatch(0.25f);
        Assert.False(w.Step(false, 0.1f));
        Assert.False(w.Step(false, 0.1f));
        Assert.False(w.Step(true, 0.1f)); // znowu wciśnięty – licznik od zera
        Assert.False(w.Step(false, 0.2f));
    }

    [Fact]
    public void Release_longer_than_limit_is_reported()
    {
        var w = new ReleaseWatch(0.25f);
        Assert.False(w.Step(false, 0.2f));
        Assert.True(w.Step(false, 0.1f));
    }

    [Fact]
    public void Reset_clears_time()
    {
        var w = new ReleaseWatch(0.25f);
        w.Step(false, 0.2f);
        w.Reset();
        Assert.False(w.Step(false, 0.1f));
    }
}
