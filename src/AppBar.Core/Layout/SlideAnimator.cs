namespace AppBar.Core.Layout;

/// <summary>
/// Wysuwanie/chowanie paska po krzywej <see cref="Easing.Slide"/>. Odwrócenie w połowie zaczyna nową
/// krzywą od bieżącej pozycji (bez skoku). Pozycja 0 = schowany, 1 = wysunięty (krzywa może lekko przestrzelić).
/// </summary>
public sealed class SlideAnimator(float durationSeconds)
{
    private const int InverseSteps = 256;

    private bool showing;
    private float u = 1f; // postęp bieżącej krzywej 0..1

    public float Position { get; private set; }

    /// <summary>Kierunek docelowy: true = wysuwanie/wysunięty.</summary>
    public bool Visible => showing;

    public bool IsIdle => u >= 1f;

    public void SetVisible(bool visible)
    {
        if (visible == showing) return;
        showing = visible;
        // nowa krzywa startuje tam, gdzie pasek jest teraz
        float target = showing ? Position : 1f - Position;
        u = InverseSlide(Math.Clamp(target, 0f, 1f));
    }

    public void Step(float dtSeconds)
    {
        if (IsIdle) return;
        u = Math.Min(1f, u + dtSeconds / durationSeconds);
        if (u >= 1f) Position = showing ? 1f : 0f;
        else Position = showing ? Easing.Slide(u) : 1f - Easing.Slide(u);
    }

    // najmniejsze u, dla którego Slide(u) >= v (krzywa rośnie aż do przestrzelenia przy końcu)
    private static float InverseSlide(float v)
    {
        for (int i = 0; i <= InverseSteps; i++)
        {
            float t = i / (float)InverseSteps;
            if (Easing.Slide(t) >= v) return t;
        }
        return 1f;
    }
}
