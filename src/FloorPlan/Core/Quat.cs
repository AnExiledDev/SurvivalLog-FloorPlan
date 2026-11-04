using System;

namespace FloorPlan.Core;

/// <summary>
/// A rotation, as Unity keeps one, built from and turned back into the Euler angles a <see cref="Pose"/> holds. Unity
/// applies Euler angles z first, then x, then y, so q = qy * qx * qz.
/// </summary>
public readonly record struct Quat(double W, double X, double Y, double Z)
{
    public static readonly Quat Identity = new(1, 0, 0, 0);

    public static Quat FromEuler(double rx, double ry, double rz)
    {
        static Quat Axis(double degrees, double x, double y, double z)
        {
            var half = degrees * Math.PI / 360.0;
            var s = Math.Sin(half);

            return new Quat(Math.Cos(half), x * s, y * s, z * s);
        }

        return Axis(ry, 0, 1, 0) * Axis(rx, 1, 0, 0) * Axis(rz, 0, 0, 1);
    }

    public static Quat operator *(Quat a, Quat b) => new(
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z,
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W);

    /// <summary>The opposite turn. Rotations are kept at unit length, so this is the conjugate.</summary>
    public Quat Inverse() => new(W, -X, -Y, -Z);

    public (double X, double Y, double Z) Rotate(double x, double y, double z)
    {
        var turned = this * new Quat(0, x, y, z) * Inverse();

        return (turned.X, turned.Y, turned.Z);
    }

    /// <summary>The Euler angles in degrees, each between 0 and 360, the way Unity reports them.</summary>
    public (double Rx, double Ry, double Rz) ToEuler()
    {
        // The rotation matrix of q = qy * qx * qz; its third row and second column give the angles back.
        var m12 = 2 * (Y * Z - W * X);
        var sinX = Math.Clamp(-m12, -1, 1);
        var rx = Math.Asin(sinX);
        double ry;
        double rz;

        if (Math.Abs(sinX) < 0.9999999)
        {
            ry = Math.Atan2(2 * (X * Z + W * Y), 1 - 2 * (X * X + Y * Y));
            rz = Math.Atan2(2 * (X * Y + W * Z), 1 - 2 * (X * X + Z * Z));
        }
        else
        {
            // Straight up or down: y and z turn about the same axis, so all of it goes to y.
            ry = Math.Atan2(-2 * (X * Z - W * Y), 1 - 2 * (Y * Y + Z * Z));
            rz = 0;
        }

        const double toDegrees = 180.0 / Math.PI;

        return (Pose.Angle(rx * toDegrees), Pose.Angle(ry * toDegrees), Pose.Angle(rz * toDegrees));
    }

    public static Quat Of(Pose pose) => FromEuler(pose.Rx, pose.Ry, pose.Rz);
}

/// <summary>Moving the points that belong to a spot along with it.</summary>
public static class SpotMath
{
    /// <summary>
    /// Where <paramref name="point"/> ends up when the spot it belongs to goes from <paramref name="from"/> to
    /// <paramref name="to"/>: it keeps its place and turn as seen from the spot. The game keeps a spot's place, and the
    /// place a character stands to use its furniture, as separate points; both follow the spot this way.
    /// </summary>
    public static Pose Follow(Pose from, Pose to, Pose point)
    {
        var fromTurn = Quat.Of(from);
        var toTurn = Quat.Of(to);
        var change = toTurn * fromTurn.Inverse();
        var (x, y, z) = change.Rotate(point.X - from.X, point.Y - from.Y, point.Z - from.Z);
        var (rx, ry, rz) = (change * Quat.Of(point)).ToEuler();

        return new Pose(to.X + x, to.Y + y, to.Z + z, rx, ry, rz);
    }

    /// <summary>Whether two poses are the same place and turn, within the given meters and degrees.</summary>
    public static bool IsSame(Pose a, Pose b, double meters, double degrees)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;

        if (dx * dx + dy * dy + dz * dz > meters * meters) return false;

        var dot = Math.Abs(DotOf(Quat.Of(a), Quat.Of(b)));
        var angle = 2 * Math.Acos(Math.Clamp(dot, -1, 1)) * 180.0 / Math.PI;

        return angle <= degrees;
    }

    private static double DotOf(Quat a, Quat b) => a.W * b.W + a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}
