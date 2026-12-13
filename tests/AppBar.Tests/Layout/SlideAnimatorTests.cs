using AppBar.Core.Layout;

namespace AppBar.Tests.Layout;

public class SlideAnimatorTests
{
    private static void Run(SlideAnimator a, float seconds, float dt = 1 / 144f)
    {
        for (float t = 0; t < seconds; t += dt) a.Step(dt);
    }

    [Fact]
    public void StartsHiddenAndIdle()
    {
        var a = new SlideAnimator(0.28f);
        Assert.Equal(0f, a.Position);
        Assert.True(a.IsIdle);
        Assert.False(a.Visible);
    }

    [Fact]
    public void ShowReachesFullyOutAfterDuration()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        Assert.False(a.IsIdle);
        Run(a, 0.30f);
        Assert.True(a.IsIdle);
        Assert.Equal(1f, a.Position, 3);
    }

    [Fact]
    public void ShowIsHalfwayOrMoreAtHalfTime()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        Run(a, 0.14f);
        Assert.InRange(a.Position, 0.5f, 1.0f); // ease-out: szybki start
    }

    [Fact]
    public void HideReturnsToZero()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        Run(a, 0.3f);
        a.SetVisible(false);
        Run(a, 0.3f);
        Assert.True(a.IsIdle);
        Assert.Equal(0f, a.Position, 3);
    }

    [Fact]
    public void ReversingMidwayDoesNotJump()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        Run(a, 0.07f);
        float before = a.Position;
        a.SetVisible(false);
        a.Step(0);
        Assert.True(Math.Abs(a.Position - before) < 0.01f, $"skok z {before} do {a.Position}");
        a.Step(1 / 144f);
        Assert.True(a.Position < before, "po odwróceniu pasek ma się chować");
    }

    [Fact]
    public void SettingSameTargetTwiceDoesNotRestart()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        Run(a, 0.2f);
        float p = a.Position;
        a.SetVisible(true);
        a.Step(0);
        Assert.Equal(p, a.Position, 4);
    }

    [Fact]
    public void LargeTimeStepDoesNotOvershootPastEnd()
    {
        var a = new SlideAnimator(0.28f);
        a.SetVisible(true);
        a.Step(5f);
        Assert.True(a.IsIdle);
        Assert.Equal(1f, a.Position, 3);
    }
}
