using System.Drawing;
using AppBar.Core.Display;

namespace AppBar.Tests.Display;

public class DesktopClampTests
{
    private static readonly Rectangle Main = new(0, 0, 1920, 1080);
    private static readonly Rectangle Right = new(1920, 0, 1920, 1080);
    private static readonly Rectangle Above = new(0, -1080, 1920, 1080);

    [Fact]
    public void PointOnAMonitorIsUnchanged()
    {
        Assert.Equal(new Point(960, 500), DesktopClamp.Clamp(new Point(960, 500), [Main, Right]));
    }

    [Fact]
    public void PushingAgainstTopEdgeGivesTopRow()
    {
        // hak myszy podaje surową pozycję poza ekranem, zanim system ją przytnie
        Assert.Equal(new Point(1042, 0), DesktopClamp.Clamp(new Point(1042, -9), [Main]));
    }

    [Fact]
    public void ClampsToNearestMonitorCornerAndRightEdge()
    {
        Assert.Equal(new Point(1919, 0), DesktopClamp.Clamp(new Point(1925, -4), [Main]));
        Assert.Equal(new Point(3839, 1079), DesktopClamp.Clamp(new Point(3900, 1200), [Main, Right]));
    }

    [Fact]
    public void MonitorAboveKeepsNegativeY()
    {
        Assert.Equal(new Point(500, -20), DesktopClamp.Clamp(new Point(500, -20), [Main, Above]));
    }

    [Fact]
    public void NoMonitorsLeavesPointAlone()
    {
        Assert.Equal(new Point(5, -5), DesktopClamp.Clamp(new Point(5, -5), []));
    }
}
