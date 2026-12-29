using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>
/// The spots made for one piece that may have to go: the piece on one left it, or a spot was made for an install that
/// has not happened yet. A spot goes away once nobody stands on it and no install or move is aimed at it.
/// </summary>
public sealed class LeftSpots
{
    /// <summary>No piece left it: it was made for an install.</summary>
    public const long NoPiece = -1;

    private readonly Dictionary<string, long> _spots = new();

    public int Count => _spots.Count;

    public bool Contains(string name) => _spots.ContainsKey(name);

    /// <summary>A piece left a spot. Only spots made for one piece are kept track of. False for any other name.</summary>
    public bool Left(string? name, long pieceId)
    {
        if (name == null || !FreeSpotName.IsFree(name)) return false;

        _spots[name] = pieceId;

        return true;
    }

    /// <summary>A spot made for an install that has not happened yet.</summary>
    public bool Made(string name) => Left(name, NoPiece);

    public void Clear() => _spots.Clear();

    /// <summary>
    /// Removes every spot nobody stands on and nothing is aimed at, and stops tracking the ones somebody stands on.
    /// <paramref name="isUsed"/> is asked with the name and the piece that left it, which does not count. Returns the
    /// names removed.
    /// </summary>
    public List<string> Settle(Func<string, long, bool> isUsed, Func<string, bool> isAimedAt, Func<string, bool> remove)
    {
        var removed = new List<string>();

        foreach (var (name, leaver) in _spots.ToList())
        {
            if (isUsed(name, leaver))
            {
                _spots.Remove(name);

                continue;
            }

            if (isAimedAt(name)) continue;

            _spots.Remove(name);

            if (remove(name)) removed.Add(name);
        }

        return removed;
    }
}

public enum PlaceResult
{
    /// <summary>The game took the spot. The install or move is on its way.</summary>
    Placed,

    /// <summary>No spot could be made there.</summary>
    NoSpot,

    /// <summary>The game said no, so the spot was taken out again.</summary>
    Refused,
}

/// <summary>Placing a waiting piece on a spot made for it.</summary>
public static class FreePlacing
{
    /// <summary>
    /// Makes the spot and hands it to the game. When the game refuses, the spot is taken out again and the piece keeps
    /// waiting. <paramref name="select"/> answers whether the game took it.
    /// </summary>
    public static (PlaceResult Result, string? Name) Place(FreeSpot spot, Func<FreeSpot, string?> add, Func<string, bool> select, Func<string, bool> remove)
    {
        if (add(spot) is not { } name) return (PlaceResult.NoSpot, null);

        var isTaken = false;

        try
        {
            isTaken = select(name);
        }
        finally
        {
            if (!isTaken) remove(name);
        }

        return isTaken ? (PlaceResult.Placed, name) : (PlaceResult.Refused, null);
    }
}

/// <summary>Getting every piece off the spots made for one piece before Floor Plan is removed.</summary>
public static class UninstallExits
{
    /// <summary>
    /// Sends each piece on a spot made for one piece back to its first place, and packs it up when that fails. Returns
    /// the pieces still on one, which the game would load on a spot it no longer has.
    /// </summary>
    public static List<StandingPiece> Run(IEnumerable<StandingPiece> pieces, Func<StandingPiece, bool> sendBack, Func<StandingPiece, bool> packUp)
    {
        var stuck = new List<StandingPiece>();

        foreach (var piece in pieces.Where(piece => FreeSpotName.IsFree(piece.Slot)).ToList())
        {
            if (!sendBack(piece) && !packUp(piece)) stuck.Add(piece);
        }

        return stuck;
    }
}

/// <summary>The spots made for one piece that a save names, read before its furniture is built.</summary>
public static class SaveSpots
{
    /// <summary>
    /// Every spot name in the save that reads back exactly, once each. The game's spots, other mods' names and names
    /// changed by hand are left out, so the game treats those the way it does without Floor Plan.
    /// </summary>
    public static List<FreeSpot> From(IEnumerable<string?> slotNames)
    {
        var spots = new List<FreeSpot>();
        var seen = new HashSet<string>();

        foreach (var name in slotNames)
        {
            if (name == null || !seen.Add(name)) continue;
            if (FreeSpotName.Read(name) is { } spot) spots.Add(spot);
        }

        return spots;
    }
}
