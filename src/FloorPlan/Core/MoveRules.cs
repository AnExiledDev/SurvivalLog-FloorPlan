using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>Which furniture the Layout screen may move, and which spots it may go on.</summary>
public static class MoveRules
{
    /// <summary>The game's Move button (Config_FurnitureFunc 1608).</summary>
    public const int MoveFunc = 1608;

    /// <summary>
    /// Config_Furniture ids that stay where they are. The building is made around the first two groups: the hole in the
    /// wall or the way between floors would stay behind. The game plays story scenes around the vehicles.
    /// </summary>
    private static readonly HashSet<int> Fixed = new()
    {
        // Stairs, the ladder and basement entrances.
        386, 879, 9180, 80055, 80127, 80147, 90376, 90377, 90388, 90395, 90454, 90713, 9075, 80057, 90299, 90457,

        // Gates, shutters, a door and a window that are not of the door or window type.
        347, 351, 826, 827, 90617, 90619, 90660, 90674, 90691, 90706,

        // The missile truck and the armored RVs.
        71005, 71006, 90704,
    };

    /// <summary>
    /// Hanging pieces that Config_Furniture lists as medium floor furniture or with no spot type, and where they may go
    /// freely.
    /// </summary>
    private static readonly Dictionary<int, SurfaceSet> Hanging = new()
    {
        // The four cabinets in the neighbor girl's kitchen.
        [80068] = SurfaceSet.Wall, [80081] = SurfaceSet.Wall, [80083] = SurfaceSet.Wall, [80084] = SurfaceSet.Wall,

        // LED and fluorescent wall lamps, and the light tube of a sign. They go anywhere, like every other light.
        [64000] = SurfaceSet.Any, [80162] = SurfaceSet.Any, [90435] = SurfaceSet.Any, [90440] = SurfaceSet.Any, [90444] = SurfaceSet.Any, [80120] = SurfaceSet.Any,
    };

    /// <summary>Whether furniture made for this spot type can be moved at all. Many fixtures have type 0: no spot is made for them.</summary>
    public static bool IsMovableType(int pieceType) => pieceType is not (SlotTypes.Door or SlotTypes.Window or SlotTypes.Defense);

    /// <summary>Whether Floor Plan may let this piece go where the game would not, or give it a Move button.</summary>
    public static bool IsMovable(int configId, int pieceType) => IsMovableType(pieceType) && !Fixed.Contains(configId);

    /// <summary>
    /// Whether a piece on a spot has to go back to its first place before Floor Plan is removed. No spot in the game is
    /// made for type 0, so without Floor Plan its Move button finds no place to go, and a piece with no button can't move at all.
    /// </summary>
    public static bool NeedsFirstPlace(int pieceType, bool hasMoveButton) => pieceType == 0 || !hasMoveButton;

    /// <summary>A spot of the home itself that furniture stands on or hangs from. Spots on top of other furniture keep the game's rules.</summary>
    public static bool IsOpenSpot(string spot, int spotType) =>
        !string.IsNullOrEmpty(spot) && !FurnitureFixes.IsSubSpot(spot) && (SlotTypes.IsEditable(spotType) || spotType == SlotTypes.ExtraLarge);

    /// <summary>
    /// Whether a piece may go on a spot. A place that is no spot has type 0, and the game would call that a match for a
    /// piece of type 0, so two pieces could swap onto a place that can't hold furniture. That is always refused. A piece
    /// the game hangs on walls may use wall spots too, and keeps the spots the game gives it.
    /// </summary>
    public static bool MayPlace(bool gameSays, string spot, int spotType, int configId, int pieceType, bool isRoomAllowed, bool isAnySpot)
    {
        if (spotType == 0) return false;
        if (gameSays) return true;
        if (!IsOpenSpot(spot, spotType) || !IsMovable(configId, pieceType)) return false;

        return isAnySpot || (isRoomAllowed && (pieceType == 0 || (spotType == SlotTypes.Wall && Hanging.ContainsKey(configId))));
    }

    /// <summary>
    /// A light: a piece with no spot type that uses power and has Lamp or Light, capitalized, in its model name. A
    /// nightstand is no light. Normal furniture that is a lamp already has a Move button and a spot type.
    /// </summary>
    public static bool IsLight(int pieceType, bool isElectrical, string? resName) =>
        pieceType == 0
        && isElectrical
        && resName != null
        && (resName.Contains("Lamp", StringComparison.Ordinal) || resName.Contains("Light", StringComparison.Ordinal));

    /// <summary>
    /// Whether a piece with no Move button of its own gets one: lights while the lights setting is on, and every movable
    /// piece while the wider setting is on.
    /// </summary>
    public static bool GetsMoveButton(int configId, int pieceType, bool isLight, bool isMovingLights, bool isMovingFixtures) =>
        IsMovable(configId, pieceType) && ((isLight && isMovingLights) || isMovingFixtures);

    /// <summary>
    /// The surfaces a piece may be placed on freely, on a spot of its own. The list of the game's hanging pieces comes
    /// first, then a mod's mark for its pieces. Lights go anywhere and pieces made for wall spots go on walls. Everything else, cooking gear and working equipment included,
    /// keeps to the normal spots.
    /// </summary>
    public static SurfaceSet FreeSurfaces(int configId, int pieceType, bool isLight, SurfaceSet? marked)
    {
        if (!IsMovable(configId, pieceType)) return SurfaceSet.None;
        if (Hanging.TryGetValue(configId, out var hanging)) return hanging;
        if (marked is { } mark) return mark;
        if (isLight) return SurfaceSet.Any;

        return pieceType == SlotTypes.Wall ? SurfaceSet.Wall : SurfaceSet.None;
    }

    /// <summary>
    /// The type of the spot made for one piece on a surface. Hanging pieces and pieces with no spot type get a wall
    /// spot, which does not count as standing on the floor. A floor piece gets its own type. Null when no spot can be
    /// made for it.
    /// </summary>
    public static int? FreeSpotType(int pieceType, Surface surface)
    {
        if (surface != Surface.Floor || pieceType == 0) return SlotTypes.Wall;

        return SlotTypes.IsEditable(pieceType) ? pieceType : null;
    }

    /// <summary>
    /// Whether a piece may go on a spot made for one piece. The game would let any piece of the spot's type on it, a
    /// stove on a floor spot made for a cabinet, so this is asked instead of the game.
    /// </summary>
    public static bool MayPlaceFree(FreeSpot spot, int pieceType, SurfaceSet surfaces) =>
        surfaces.Has(spot.Surface) && FreeSpotType(pieceType, spot.Surface) == spot.Type;
}
