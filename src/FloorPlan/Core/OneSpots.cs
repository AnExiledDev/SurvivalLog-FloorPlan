using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>
/// Clears out the spots made for one piece that have none: the piece moved away or was packed up, or the install or move
/// it was made for never happened. Every one of them is looked at, however it came to be empty, so none is left behind.
/// </summary>
/// <remarks>
/// A spot goes only once it was empty for <see cref="Wait"/> seconds. The game needs a moment between taking a click and
/// starting the install, and between taking one piece away and putting the next one there.
/// </remarks>
public sealed class EmptySpots
{
    public const double Wait = 1.0;

    private readonly Dictionary<string, double> _emptySince = new();

    /// <summary>When to look again, or null when no spot is empty.</summary>
    public double? NextLook => _emptySince.Count == 0 ? null : _emptySince.Values.Min() + Wait;

    public void Clear() => _emptySince.Clear();

    /// <summary>
    /// Removes the spots that were empty long enough and returns their names. <paramref name="isUsed"/> says whether a
    /// piece stands on a spot, <paramref name="isAimedAt"/> whether one is on its way there.
    /// </summary>
    public List<string> Sweep(IEnumerable<string> spots, double now, Func<string, bool> isUsed, Func<string, bool> isAimedAt, Func<string, bool> remove)
    {
        var removed = new List<string>();
        var empty = spots.Where(name => FreeSpotName.IsFree(name) && !isUsed(name) && !isAimedAt(name)).ToHashSet();

        foreach (var name in _emptySince.Keys.Where(name => !empty.Contains(name)).ToList()) _emptySince.Remove(name);

        foreach (var name in empty)
        {
            if (!_emptySince.TryGetValue(name, out var since))
            {
                _emptySince[name] = now;

                continue;
            }

            if (now - since < Wait) continue;

            _emptySince.Remove(name);

            if (remove(name)) removed.Add(name);
        }

        return removed;
    }
}

/// <summary>What the game says is on its way to a spot.</summary>
/// <param name="IsChoosing">Whether a package or a move still waits for the player to pick a spot.</param>
/// <param name="InstallSpot">The spot picked last for an install. The game keeps the name after an install is called off.</param>
/// <param name="MoveSpot">The spot picked last for a move.</param>
/// <param name="Targets">The spots that installs and moves in progress go to.</param>
public sealed record SpotAims(bool IsChoosing, string? InstallSpot, string? MoveSpot, IReadOnlyCollection<string> Targets)
{
    /// <summary>Whether a piece is on its way there. A picked name counts only while the player is still choosing.</summary>
    public bool Has(string name) => Targets.Contains(name) || (IsChoosing && (InstallSpot == name || MoveSpot == name));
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
