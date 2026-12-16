using AppBar.Core.Config;
using AppBar.Core.Items;

namespace AppBar.Tests.Items;

public class IconRetryTests
{
    [Fact]
    public void Only_tiles_without_icon_are_retried_never_separators_or_actions()
    {
        ItemKind[] kinds = [ItemKind.Program, ItemKind.Folder, ItemKind.Separator, ItemKind.Action, ItemKind.File, ItemKind.Program];
        bool[] hasIcon = [true, false, false, false, false, true];
        Assert.Equal([1, 4], IconRetry.Missing(kinds, hasIcon));
    }

    [Fact]
    public void Nothing_missing_gives_empty_list()
    {
        Assert.Empty(IconRetry.Missing([ItemKind.Program, ItemKind.Separator], [true, false]));
        Assert.Empty(IconRetry.Missing([], []));
    }

    [Fact]
    public void Lists_of_different_length_are_not_retried()
    {
        // pasek w trakcie przebudowy: indeksy by się rozjechały
        Assert.Empty(IconRetry.Missing([ItemKind.Program, ItemKind.Folder], [false]));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(5_000, true, true)]
    [InlineData(119_999, true, true)]
    [InlineData(120_000, true, false)] // po 2 minutach koniec – zostaje tylko podłączenie dysku
    [InlineData(10_000, false, false)] // nic nie brakuje – timer stoi
    public void Startup_polling_runs_for_two_minutes_while_something_is_missing(long sinceStartMs, bool anyMissing, bool expected)
    {
        Assert.Equal(expected, IconRetry.KeepPolling(sinceStartMs, anyMissing));
    }

    [Theory]
    [InlineData(0x8000u, 2u, true)]  // DBT_DEVICEARRIVAL, DBT_DEVTYP_VOLUME
    [InlineData(0x8004u, 2u, false)] // DBT_DEVICEREMOVECOMPLETE
    [InlineData(0x8000u, 5u, false)] // DBT_DEVTYP_DEVICEINTERFACE
    [InlineData(0x0007u, 0u, false)] // DBT_DEVNODES_CHANGED (bez struktury)
    public void Only_volume_arrival_triggers_a_retry(uint wParam, uint deviceType, bool expected)
    {
        Assert.Equal(expected, IconRetry.IsVolumeArrival(wParam, deviceType));
    }

    [Fact]
    public void Schedule_values_are_sane()
    {
        Assert.InRange(IconRetry.DriveArrivalDelayMs, 1000, 2000);
        Assert.Equal(5000, IconRetry.PollIntervalMs);
        Assert.Equal(120_000, IconRetry.PollWindowMs);
    }
}
