using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// The game shows a spot's box on the Layout screen only once the spot is open: one still to be unlocked (bought,
/// earned, or in an area not reached yet) has its box switched off. The editor draws its own box for each of those,
/// so every spot of the home can be seen and edited.
/// </summary>
public static class HiddenSpots
{
    /// <summary>
    /// The game's spots the editor may touch whose box the game has switched off, leaving out those already drawn and
    /// sub-slots (spots on a piece of furniture).
    /// </summary>
    public static List<EditedSpot> ToDraw(IEnumerable<GameSpot> gameSpots, ISet<string> drawn, Func<string, bool> isShownByGame)
    {
        var hidden = new List<EditedSpot>();

        foreach (var spot in gameSpots)
        {
            if (!SlotTypes.IsEditable(spot.Type) || spot.Name.Contains('/') || drawn.Contains(spot.Name) || isShownByGame(spot.Name)) continue;

            hidden.Add(EditedSpot.From(spot));
        }

        return hidden;
    }
}
