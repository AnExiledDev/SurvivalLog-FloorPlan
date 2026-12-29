namespace FloorPlan.Core;

/// <summary>
/// Makes one held key act again and again: once when it goes down, then, after a short wait, that many times a second.
/// </summary>
public sealed class KeyRepeat
{
    /// <summary>How long a key is held before it repeats, in seconds, so a tap is always one step.</summary>
    public const double Delay = 0.35;

    private double _next;
    private bool _isHeld;

    /// <summary>Whether the key acts this frame. A speed of 0 acts once per press.</summary>
    public bool Fires(bool isDown, bool isHeld, double now, double perSecond)
    {
        if (isDown)
        {
            _isHeld = true;
            _next = now + Delay;

            return true;
        }

        if (!isHeld)
        {
            _isHeld = false;

            return false;
        }

        // A key that was already down when the keys started to count, or was let go while typing, does nothing.
        if (!_isHeld || perSecond <= 0 || now < _next) return false;

        _next = now + 1 / perSecond;

        return true;
    }
}
