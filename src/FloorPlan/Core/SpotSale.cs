namespace FloorPlan.Core;

/// <summary>
/// Some home spots are bought with Survival Points: the game asks ConfigManager.GetFurnitureSlotLockState, and a spot
/// that says Buyable opens the buy prompt instead of taking furniture. NotSold is a spot that is never sold, and Hidden
/// is one that can't be bought yet. The numbers are the game's FurnitureSlotLockState.
/// </summary>
public static class SpotSale
{
    public const int NotSold = 0;
    public const int Unlocked = 1;
    public const int Hidden = 2;
    public const int Buyable = 3;

    /// <summary>With AllFree on, a spot for sale on a built floor counts as bought. Anything else keeps the game's answer.</summary>
    public static int WithAllFree(int state, bool isAllFree, bool isFreeSpot) =>
        isAllFree && isFreeSpot && state is (Hidden or Buyable) ? Unlocked : state;

    /// <summary>
    /// The Layout screen draws each spot's box and price tag once, when it opens. When AllFree changes while it is open,
    /// it has to be drawn again. It is open while it shows boxes.
    /// </summary>
    public static bool NeedsRedraw(bool isChanged, int shownBoxes) => isChanged && shownBoxes > 0;
}
