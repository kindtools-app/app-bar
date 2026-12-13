namespace AppBar.Core.Input;

/// <summary>
/// Zabezpieczenie przed zawieszonym przeciąganiem: gdy fizyczny przycisk jest puszczony dłużej niż
/// <c>limitSeconds</c>, a komunikat puszczenia nie dotarł (np. zgubione przechwycenie myszy), trzeba przerwać.
/// Krótka przerwa jest ignorowana – komunikat puszczenia może jeszcze czekać w kolejce.
/// </summary>
public sealed class ReleaseWatch(float limitSeconds)
{
    private float upFor;

    public bool Step(bool buttonDown, float dt)
    {
        upFor = buttonDown ? 0 : upFor + dt;
        return upFor >= limitSeconds;
    }

    public void Reset() => upFor = 0;
}
