namespace FloorPlan.Core;

/// <summary>One of the game's own spots in the loaded home, as the game has it: its MapSlot row and its place.</summary>
public sealed record GameSpot(string Name, int Type, int Map, int Room, Pose Pose);

/// <summary>
/// A spot in a Floor Plan layout: a new one the player added, or one of the game's own spots with its place or size
/// changed (then its name is the game's).
/// </summary>
public sealed record EditedSpot(string Name, bool IsNew, int Type, int Map, int Room, Pose Pose)
{
    public static EditedSpot From(GameSpot spot) => new(spot.Name, false, spot.Type, spot.Map, spot.Room, spot.Pose);
}
