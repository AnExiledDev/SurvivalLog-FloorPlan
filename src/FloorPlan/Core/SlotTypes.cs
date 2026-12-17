namespace FloorPlan.Core;

/// <summary>The game's furniture spot types (Config_SlotType ids) and which of them the editor may touch.</summary>
public static class SlotTypes
{
    public const int Small = 1;
    public const int Medium = 2;
    public const int Large = 3;
    public const int Wall = 4;
    public const int Center = 5;
    public const int Tabletop = 6;
    public const int Bed = 7;
    public const int Door = 8;
    public const int Window = 9;
    public const int Defense = 10;
    public const int ExtraLarge = 11;

    /// <summary>The types a new spot can have, in the order the editor lists them.</summary>
    public static readonly int[] Placeable = { Small, Medium, Large, Wall, Center, Tabletop, Bed };

    /// <summary>The sizes a spot can be changed between.</summary>
    public static readonly int[] Sizes = { Small, Medium, Large };

    /// <summary>
    /// Doors and windows replace part of the building and defenses belong to the yard, so the editor never adds, moves
    /// or resizes those. Extra large spots came with game version 1.2 and the editor doesn't handle them yet.
    /// </summary>
    public static bool IsEditable(int type) => type is >= Small and <= Bed;

    public static bool IsSize(int type) => type is Small or Medium or Large;

    /// <summary>
    /// Whether a spot of this type sits on the floor. A wall or tabletop spot has nothing under it to click, so it starts
    /// at the height of a nearby spot of its type and is moved up or down from there.
    /// </summary>
    public static bool StandsOnFloor(int type) => type is Small or Medium or Large or Center or Bed;
}
