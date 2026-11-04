using System;

namespace FloorPlan.Core;

/// <summary>
/// Where a spot sits, in the game's world coordinates (meters), and how it is turned, as Euler angles in degrees the way
/// Unity reports them.
/// </summary>
public readonly record struct Pose(double X, double Y, double Z, double Rx, double Ry, double Rz)
{
    public Pose Moved(double dx, double dy, double dz) => this with { X = X + dx, Y = Y + dy, Z = Z + dz };

    /// <summary>Turned about the vertical axis; the angle is kept between 0 and 360.</summary>
    public Pose Turned(double degrees) => this with { Ry = Angle(Ry + degrees) };

    public Pose At(double x, double y, double z) => this with { X = x, Y = y, Z = z };

    /// <summary>The flat distance between two spots, ignoring height.</summary>
    public double FlatDistanceTo(Pose other)
    {
        var dx = X - other.X;
        var dz = Z - other.Z;

        return Math.Sqrt(dx * dx + dz * dz);
    }

    public static double Angle(double degrees)
    {
        var angle = degrees % 360.0;

        if (angle < 0) angle += 360.0;

        // 359.9999999 from a float round trip reads as a full turn.
        return angle > 359.99995 ? 0 : angle;
    }
}
