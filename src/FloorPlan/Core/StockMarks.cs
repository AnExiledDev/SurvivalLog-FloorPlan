using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// Stock pieces Floor Plan marks itself, in the same form another mod's FloorPlanPieces gives. These cabinets hang on a
/// wall in the game's art and their model's pivot is at its bottom, so they go on walls only. They are read before any
/// other mod's marks, so they keep this mark.
/// </summary>
public static class StockMarks
{
    public const string Mod = "Floor Plan";

    public static IEnumerable<KeyValuePair<int, string>> Pieces() => new[]
    {
        new KeyValuePair<int, string>(80068, "wall"),
        new KeyValuePair<int, string>(80081, "wall"),
        new KeyValuePair<int, string>(80083, "wall"),
        new KeyValuePair<int, string>(80084, "wall"),
    };
}
