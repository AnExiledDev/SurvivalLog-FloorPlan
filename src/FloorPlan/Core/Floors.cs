namespace FloorPlan.Core;

/// <summary>
/// Every home uses the same map ids for its floors. Only the lighthouse has a third floor, the lamp room. The game's ground collider for each floor is named after it
/// (Config_MapPoint.GroundBoxName), so a click on the floor says which floor it landed on.
/// </summary>
public static class Floors
{
    public const int Ground = 1;
    public const int Basement = 101;
    public const int Upstairs = 102;
    public const int LampRoom = 103;

    public static string Label(int map) => map switch
    {
        Ground => "1F",
        Basement => "B1",
        Upstairs => "2F",
        LampRoom => "3F",
        _ => "?",
    };

    /// <summary>The floor of a ground collider by its name, or 0 when the name is not one of the home's floors.</summary>
    public static int OfGroundBox(string? colliderName) => colliderName switch
    {
        "GroudBox_F1" => Ground,
        "GroudBox_B1" => Basement,
        "GroudBox_F2" => Upstairs,
        "GroudBox_F3" => LampRoom,
        _ => 0,
    };

    public static bool IsKnown(int map) => map is Ground or Basement or Upstairs or LampRoom;
}
