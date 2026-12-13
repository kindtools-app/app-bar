namespace AppBar.Tests.Layout;

public class SmootherTests
{
    [Fact]
    public void One_60hz_frame_moves_28_percent() =>
        Assert.Equal(1.28f, Smoother.Step(1f, 2f, 1f / 60), 3);

    [Fact]
    public void Is_framerate_independent()
    {
        float a = 1f; for (int i = 0; i < 6; i++) a = Smoother.Step(a, 2f, 1f / 60);
        float b = 1f; for (int i = 0; i < 9; i++) b = Smoother.Step(b, 2f, 1f / 90);
        float c = Smoother.Step(1f, 2f, 0.1f);
        Assert.Equal(a, b, 4);
        Assert.Equal(a, c, 4);
    }

    [Fact]
    public void Zero_dt_does_not_move() => Assert.Equal(1f, Smoother.Step(1f, 2f, 0f), 5);

    [Fact]
    public void Huge_dt_lands_on_target() => Assert.Equal(2f, Smoother.Step(1f, 2f, 10f), 4);

    [Fact]
    public void IsSettled_threshold()
    {
        Assert.True(Smoother.IsSettled(1.0019f, 1f));
        Assert.False(Smoother.IsSettled(1.0021f, 1f));
    }
}
