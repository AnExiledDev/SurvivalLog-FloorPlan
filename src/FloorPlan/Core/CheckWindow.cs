using System;

namespace FloorPlan.Core;

/// <summary>
/// When the spots look for a new table, map or markers. The game makes those only at start-up and when play starts (a
/// load, a new game or a trip), so the checks run for a while after each of those and stop once everything is in place.
/// Without a hook for play starting they never stop.
/// </summary>
public sealed class CheckWindow
{
    /// <summary>How long the checks run after a start at least, since the game can still be making the new map.</summary>
    public const float MinSeconds = 10f;

    private bool _isOpen = true;
    private float _closesNoSoonerThan = MinSeconds;

    /// <summary>Play started (or a game was loaded): check again for a while.</summary>
    public void Open(float now)
    {
        _isOpen = true;
        _closesNoSoonerThan = now + MinSeconds;
    }

    /// <summary>Whether to check now. Closes for good, until the next start, once the minimum time is up and all is in place.</summary>
    public bool IsOpen(float now, bool canSeeStarts, Func<bool> isSettled)
    {
        if (!canSeeStarts) return true;

        if (!_isOpen) return false;

        if (now >= _closesNoSoonerThan && isSettled()) _isOpen = false;

        return _isOpen;
    }
}
