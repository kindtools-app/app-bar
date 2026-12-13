using System.Globalization;
using AppBar.Core.Config;
using AppBar.Core.Items;
using AppBar.Core.Localization;

namespace AppBar.Tests.Items;

public class BarActionsTests
{
    [Fact]
    public void Ids_are_unique_and_prefixed()
    {
        Assert.All(BarActions.All, a => Assert.StartsWith(BarActions.Prefix, a.Id));
        Assert.Equal(BarActions.All.Count, BarActions.All.Select(a => a.Id).Distinct().Count());
    }

    [Fact]
    public void Every_label_is_translated()
    {
        foreach (var lang in Strings.SupportedLanguages)
        {
            Strings.Culture = CultureInfo.GetCultureInfo(lang);
            foreach (var a in BarActions.All)
            {
                Assert.NotEqual(a.LabelKey, Strings.Get(a.LabelKey));
                if (a.ActiveLabelKey is { } k) Assert.NotEqual(k, Strings.Get(k));
                if (a.UnavailableLabelKey is { } u) Assert.NotEqual(u, Strings.Get(u));
            }
        }
        Strings.Culture = CultureInfo.InvariantCulture;
    }

    [Fact]
    public void Action_tile_label_follows_the_language_unless_renamed()
    {
        var item = BarActions.NewItem(BarActions.Find("action:mic.mute")!);
        Strings.Culture = CultureInfo.GetCultureInfo("pl");
        Assert.Equal("Wycisz mikrofon", item.Label);
        Strings.Culture = CultureInfo.GetCultureInfo("en");
        Assert.Equal("Mute microphone", item.Label);
        Assert.Equal("Mic", (item with { CustomName = "Mic" }).Label);
        Strings.Culture = CultureInfo.InvariantCulture;
    }

    [Fact]
    public void Only_stateful_actions_have_an_active_label()
    {
        foreach (var a in BarActions.All)
        {
            Assert.Equal(a.HasState, a.ActiveLabelKey is not null);
            Assert.Equal(a.HasState, a.UnavailableLabelKey is not null);
        }
    }

    [Fact]
    public void Known_action_tiles_survive_loading_and_unknown_ones_are_dropped()
    {
        var known = BarActions.NewItem(BarActions.All[0]);
        var unknown = new BarItem("x", ItemKind.Action, "action:does.not.exist", "");
        var s = new AppSettings { Items = [known, unknown] }.Clamped();
        var only = Assert.Single(s.Items);
        Assert.Equal(known.ParsingName, only.ParsingName);
        Assert.Equal(ItemKind.Action, only.Kind);
    }

    [Fact]
    public void Is_on_bar_finds_an_added_action()
    {
        var a = BarActions.All[3];
        Assert.False(BarActions.IsOnBar([], a));
        Assert.True(BarActions.IsOnBar([BarActions.NewItem(a)], a));
    }

    [Fact]
    public void Insert_item_clamps_the_position()
    {
        var a = BarActions.NewItem(BarActions.All[0]);
        var b = BarActions.NewItem(BarActions.All[1]);
        var list = ItemEdits.InsertItem([a], 99, b);
        Assert.Equal([a.Id, b.Id], list.Select(i => i.Id));
        Assert.Equal(b.Id, ItemEdits.InsertItem([a], -5, b)[0].Id);
    }

    [Fact]
    public void Label_follows_the_state()
    {
        var mic = BarActions.Find("action:mic.mute")!;
        Strings.Culture = CultureInfo.GetCultureInfo("pl");
        Assert.Equal("Wycisz mikrofon", mic.LabelFor(BarActionState.Normal));
        Assert.Equal("Mikrofon wyciszony · kliknij, aby włączyć", mic.LabelFor(BarActionState.Active));
        Assert.Equal("Brak mikrofonu", mic.LabelFor(BarActionState.Unavailable));
        Assert.Equal("Odtwórz / pauza", BarActions.All[0].LabelFor(BarActionState.Unavailable));
        Strings.Culture = CultureInfo.InvariantCulture;
    }
}
