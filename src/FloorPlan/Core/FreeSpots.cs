using System;

namespace FloorPlan.Core;

/// <summary>
/// The game opens a spot only when the player has two tags (AreaUnlockConstants.IsSlotUnlocked): the one the spot's
/// MapSlot row names, and the one for the part of the home it stands in (from the map's UnlockBoxes, like WK_YardOpen
/// for the Wage Slave's yard). A spot tag like WK_Slot_F2_41 is bought with a talent or Survival Points, and AllFree
/// gives it away. Any other missing tag is a part of the home the story hasn't built yet, like the yards that open from
/// day 42, so the spot stays shut.
/// </summary>
public static class FreeSpots
{
    /// <summary>Whether AllFree opens a spot, from its two tags (empty when there is none).</summary>
    public static bool Opens(string spotTag, string areaTag, Func<string, bool> hasTag, Func<string, bool> isBoughtTag) =>
        (spotTag.Length == 0 || isBoughtTag(spotTag) || hasTag(spotTag))
        && (areaTag.Length == 0 || hasTag(areaTag));
}
