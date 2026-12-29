using System;

namespace FloorPlan.Core;

/// <summary>
/// Where the player can stand to use a piece on a wall or ceiling. The caller checks each point against the walkable
/// ground in turn and takes the first that is on it; these are the points to try, nearest the piece first.
/// </summary>
public static class StandPoint
{
    /// <summary>How far out from the wall the first point is: an arm's length from the piece.</summary>
    public const double FirstOut = 0.6;

    public const double OutStep = 0.3;

    public const double MaxOut = 1.5;

    /// <summary>How far to each side the last points step, for a piece with something right in front of it.</summary>
    public const double Side = 0.5;

    /// <summary>
    /// The points in front of a spot on a wall, on the floor at floorY, starting firstOut meters away, each turned to face the wall. Straight out
    /// first, further each time, then a step to either side.
    /// </summary>
    public static Pose[] InFront(Pose wallSpot, double floorY, double firstOut = FirstOut)
    {
        var turn = Pose.Angle(wallSpot.Ry);
        var radians = turn * Math.PI / 180.0;

        // The piece's front is its local -z, so out from the wall is -forward and along it is the piece's right.
        var (outX, outZ) = (-Math.Sin(radians), -Math.Cos(radians));
        var (alongX, alongZ) = (Math.Cos(radians), -Math.Sin(radians));
        var steps = Math.Max(0, (int)Math.Round((MaxOut - firstOut) / OutStep)) + 1;
        var points = new Pose[steps + 2];

        for (var i = 0; i < steps; i++)
        {
            var distance = firstOut + i * OutStep;

            points[i] = new Pose(wallSpot.X + outX * distance, floorY, wallSpot.Z + outZ * distance, 0, turn, 0);
        }

        points[steps] = new Pose(wallSpot.X + outX * firstOut - alongX * Side, floorY, wallSpot.Z + outZ * firstOut - alongZ * Side, 0, turn, 0);
        points[steps + 1] = new Pose(wallSpot.X + outX * firstOut + alongX * Side, floorY, wallSpot.Z + outZ * firstOut + alongZ * Side, 0, turn, 0);

        return points;
    }

    /// <summary>Whether a point is on the open side of a wall spot, where its piece faces.</summary>
    public static bool IsInFront(Pose wallSpot, double x, double z)
    {
        var radians = Pose.Angle(wallSpot.Ry) * Math.PI / 180.0;

        return (x - wallSpot.X) * -Math.Sin(radians) + (z - wallSpot.Z) * -Math.Cos(radians) > 0;
    }

    /// <summary>The point on the floor straight under a ceiling spot, facing the way the piece turns.</summary>
    public static Pose Below(Pose ceilingSpot, double floorY) =>
        new(ceilingSpot.X, floorY, ceilingSpot.Z, 0, Pose.Angle(ceilingSpot.Ry), 0);
}
