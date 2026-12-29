using System;

namespace FloorPlan.Core;

/// <summary>Whether the spot boxes that were found are still the ones the game uses, and why a changed spot can't be moved.</summary>
public static class HomeMarkers
{
    /// <summary>
    /// Whether the boxes have to be looked up again. The game keeps the homes it left for later use, so there can be two
    /// sets of boxes with the same names, and only the ones in the home on screen count. Zero is a home that isn't there.
    /// </summary>
    /// <param name="found">The object id of the box holder the boxes were read from.</param>
    /// <param name="inUse">The object id of the box holder of the home on screen, or zero when the game doesn't say.</param>
    public static bool IsStale(int found, int inUse, bool isSameMap) => found == 0 || !isSameMap || inUse != 0 && inUse != found;

    /// <summary>
    /// Whether a changed spot's box is in the home but wasn't read yet. A spot the home has no box for doesn't count: the
    /// boxes would be read again every time the Layout screen opens, and never find it.
    /// </summary>
    public static bool IsUnread(EditedSpot spot, Func<string, bool> isRead, Func<string, bool> isInHome) =>
        !spot.IsNew && SlotTypes.IsEditable(spot.Type) && !isRead(spot.Name) && isInHome(spot.Name);

    /// <summary>Why a changed spot stays where the game put it, for the log. Null when it can be moved.</summary>
    public static string? WhyNotMoved(bool hasMarker, SlotRow? row)
    {
        if (!hasMarker) return "the home has no box with its name";
        if (row == null) return "the game's spot table doesn't have it";

        return SlotTypes.IsEditable(row.Type) ? null : $"it's a type of spot that can't be changed ({row.Type})";
    }
}
