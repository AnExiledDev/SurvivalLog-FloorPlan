using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// The spots a save's furniture stands on, kept from just before the game builds it until the loaded home's layout has
/// taken in the ones it is missing. Given out once per load, and never for a home that was up before the load was done.
/// </summary>
public sealed class SavedSpots
{
    private IReadOnlyList<string?> _names = Array.Empty<string?>();
    private bool _isLoaded;

    /// <summary>A start of play: the save's spots, or none for a new game. What an earlier save left is gone.</summary>
    public void Read(IReadOnlyList<string?> names)
    {
        _names = names;
        _isLoaded = false;
    }

    /// <summary>The save is loaded, so the next home found is its home.</summary>
    public void Loaded() => _isLoaded = true;

    /// <summary>Forgets them: with the layouts off, the furniture on them gets packed up.</summary>
    public void Drop() => Read(Array.Empty<string?>());

    /// <summary>The save's spots, once, or none before it is loaded.</summary>
    public IReadOnlyList<string?> Take()
    {
        if (!_isLoaded) return Array.Empty<string?>();

        var names = _names;

        Drop();

        return names;
    }
}
