using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>One free spot the game has a row and points for, with the row id it was given and when it was made.</summary>
public sealed record FreeEntry(string Name, int Id, FreeSpot Spot, double MadeAt);

/// <summary>
/// The free spots of this game session. Each name keeps the row id it first got for as long as the game runs, well
/// above the ids of the layouts' new spots, so a spot taken out and made again lands on the same row.
/// </summary>
public sealed class FreeSpots
{
    public const int FirstId = 9_100_000;

    private readonly Dictionary<string, FreeEntry> _spots = new();
    private readonly Dictionary<string, int> _ids = new();
    private int _nextId = FirstId;

    /// <summary>Goes up on every change, so the game side knows when to write its rows again.</summary>
    public int Version { get; private set; }

    public int Count => _spots.Count;

    public IEnumerable<FreeEntry> All => _spots.Values;

    public FreeEntry? Find(string name) => _spots.TryGetValue(name, out var entry) ? entry : null;

    public bool Contains(string name) => _spots.ContainsKey(name);

    /// <summary>
    /// Adds the spot under its name, or returns the one already there. madeAt starts its grace time, again for a spot
    /// made again, so the game has the whole grace time to aim at it each time.
    /// </summary>
    public FreeEntry Add(FreeSpot spot, double madeAt)
    {
        var name = FreeSpotName.Encode(spot);

        if (_spots.TryGetValue(name, out var known))
        {
            if (madeAt <= known.MadeAt) return known;

            return _spots[name] = known with { MadeAt = madeAt };
        }

        if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = _nextId++;

        var entry = new FreeEntry(name, id, spot, madeAt);

        _spots[name] = entry;
        Version++;

        return entry;
    }

    /// <summary>Adds a spot from a name found in a save or on a piece of furniture; false when it is not a free spot's name.</summary>
    public bool Adopt(string name, double madeAt)
    {
        if (_spots.ContainsKey(name) || !FreeSpotName.TryParse(name, out var spot)) return false;

        Add(spot, madeAt);

        return true;
    }

    public bool Remove(string name)
    {
        if (!_spots.Remove(name)) return false;

        Version++;

        return true;
    }

    /// <summary>The free spots of one home on one floor.</summary>
    public List<FreeEntry> On(string homeKey, int map)
    {
        var found = new List<FreeEntry>();

        foreach (var entry in _spots.Values)
        {
            if (entry.Spot.HomeKey == homeKey && entry.Spot.Map == map) found.Add(entry);
        }

        return found;
    }

    /// <summary>
    /// The free spots to take out: those of that home nothing refers to any more, once their grace time is over. A spot
    /// is kept while a piece stands on it, an install or move aims at it, or it was made less than graceSeconds ago.
    /// </summary>
    public List<string> Unused(string homeKey, ISet<string> inUse, double now, double graceSeconds)
    {
        var unused = new List<string>();

        foreach (var entry in _spots.Values)
        {
            if (entry.Spot.HomeKey != homeKey || inUse.Contains(entry.Name)) continue;
            if (now - entry.MadeAt < graceSeconds) continue;

            unused.Add(entry.Name);
        }

        return unused;
    }
}
