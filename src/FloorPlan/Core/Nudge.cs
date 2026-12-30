using System;

namespace FloorPlan.Core;

public enum NudgeDirection
{
    Left,
    Right,
    Forward,
    Back,
    Up,
    Down,
}

/// <summary>
/// How far one press moves or turns a spot, and which way. Left, right, forward and back are as the camera looks, snapped
/// to the nearest of the world's axes, so a spot moves along the house's walls whichever way the camera is turned.
/// </summary>
public static class Nudge
{
    /// <summary>The three step sizes: fine, normal and coarse, in meters.</summary>
    public static readonly double[] Distances = { 0.01, 0.1, 1.0 };

    /// <summary>The turn for each step size, in degrees.</summary>
    public static readonly double[] Turns = { 1, 15, 90 };

    public const int DefaultStep = 1;

    public static int ClampStep(int step) => Math.Clamp(step, 0, Distances.Length - 1);

    /// <summary>The move for one press, given the camera's facing on the ground (x and z of its forward vector).</summary>
    public static (double Dx, double Dy, double Dz) Delta(NudgeDirection direction, int step, double cameraForwardX, double cameraForwardZ) =>
        DeltaBy(direction, Distances[ClampStep(step)], cameraForwardX, cameraForwardZ);

    /// <summary>The same for a distance in meters.</summary>
    public static (double Dx, double Dy, double Dz) DeltaBy(NudgeDirection direction, double distance, double cameraForwardX, double cameraForwardZ)
    {
        var (fx, fz) = SnapToAxis(cameraForwardX, cameraForwardZ);

        // Unity's world is left-handed: with forward (fx, fz) on the ground, right is (fz, -fx).
        return direction switch
        {
            NudgeDirection.Forward => (fx * distance, 0, fz * distance),
            NudgeDirection.Back => (-fx * distance, 0, -fz * distance),
            NudgeDirection.Right => (fz * distance, 0, -fx * distance),
            NudgeDirection.Left => (-fz * distance, 0, fx * distance),
            NudgeDirection.Up => (0, distance, 0),
            NudgeDirection.Down => (0, -distance, 0),
            _ => (0, 0, 0),
        };
    }

    /// <summary>
    /// The move for one press of a piece on a wall facing the turn ry. Left and right go along the wall, the way they
    /// look from the camera; forward and up go up the wall, back and down go down it. A piece never leaves its wall.
    /// </summary>
    public static (double Dx, double Dy, double Dz) OnWall(NudgeDirection direction, int step, double ry, double cameraForwardX, double cameraForwardZ) =>
        OnWallBy(direction, Distances[ClampStep(step)], ry, cameraForwardX, cameraForwardZ);

    /// <summary>The same for a distance in meters.</summary>
    public static (double Dx, double Dy, double Dz) OnWallBy(NudgeDirection direction, double distance, double ry, double cameraForwardX, double cameraForwardZ)
    {
        var radians = ry * Math.PI / 180.0;

        // The piece's right on the floor is the camera's right while the camera looks at the wall. Seen from behind the
        // wall, right is the other way.
        var (alongX, alongZ) = (Math.Cos(radians), -Math.Sin(radians));
        var (rightX, rightZ) = (cameraForwardZ, -cameraForwardX);

        if (double.IsFinite(rightX) && double.IsFinite(rightZ) && alongX * rightX + alongZ * rightZ < 0) (alongX, alongZ) = (-alongX, -alongZ);

        return direction switch
        {
            NudgeDirection.Right => (alongX * distance, 0, alongZ * distance),
            NudgeDirection.Left => (-alongX * distance, 0, -alongZ * distance),
            NudgeDirection.Forward or NudgeDirection.Up => (0, distance, 0),
            NudgeDirection.Back or NudgeDirection.Down => (0, -distance, 0),
            _ => (0, 0, 0),
        };
    }

    /// <summary>The world axis closest to the camera's facing; straight down or unknown reads as the world's forward.</summary>
    public static (double X, double Z) SnapToAxis(double x, double z)
    {
        if (!double.IsFinite(x) || !double.IsFinite(z) || (x == 0 && z == 0)) return (0, 1);

        return Math.Abs(x) > Math.Abs(z) ? (Math.Sign(x), 0) : (0, Math.Sign(z));
    }

    /// <summary>The direction a page or key names, or null for any other word.</summary>
    public static NudgeDirection? Parse(string text) => text switch
    {
        "left" => NudgeDirection.Left,
        "right" => NudgeDirection.Right,
        "forward" => NudgeDirection.Forward,
        "back" => NudgeDirection.Back,
        "up" => NudgeDirection.Up,
        "down" => NudgeDirection.Down,
        _ => null,
    };
}
