using AppBar.Core.Input;

namespace AppBar.Tests.Input;

public class HoldSetTests
{
    [Fact]
    public void Empty_is_not_held()
    {
        Assert.False(new HoldSet().Any);
    }

    [Fact]
    public void Ending_one_reason_keeps_bar_held_while_another_remains()
    {
        var h = new HoldSet();
        h.Set(HoldReason.Reorder, true);
        h.Set(HoldReason.OleDrag, true);
        h.Set(HoldReason.OleDrag, false);
        Assert.True(h.Any);
        h.Set(HoldReason.Reorder, false);
        Assert.False(h.Any);
    }

    [Fact]
    public void Setting_same_reason_twice_needs_one_release()
    {
        var h = new HoldSet();
        h.Set(HoldReason.Menu, true);
        h.Set(HoldReason.Menu, true);
        h.Set(HoldReason.Menu, false);
        Assert.False(h.Any);
    }
}

public class HoldSetSettingsTests
{
    [Fact]
    public void Settings_reason_is_independent()
    {
        var h = new HoldSet();
        h.Set(HoldReason.Settings, true);
        h.Set(HoldReason.Menu, true);
        h.Set(HoldReason.Menu, false);
        Assert.True(h.Any);
    }

    [Fact]
    public void Tells_which_reason_holds()
    {
        var h = new HoldSet();
        h.Set(HoldReason.FolderList, true);
        Assert.True(h.Has(HoldReason.FolderList));
        Assert.False(h.Has(HoldReason.Menu));
        h.Set(HoldReason.FolderList, false);
        Assert.False(h.Has(HoldReason.FolderList));
    }
}
