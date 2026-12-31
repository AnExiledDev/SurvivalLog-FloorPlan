using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>What a piece is placed on.</summary>
public enum Surface
{
    Floor,
    Wall,
    Ceiling,
}

/// <summary>
/// The surfaces a piece may go on. A piece that may go anywhere has the first three. Top is the top of other furniture,
/// like a table: a piece there counts as standing on the floor, only higher.
/// </summary>
[Flags]
public enum SurfaceSet
{
    None = 0,
    Floor = 1,
    Wall = 2,
    Ceiling = 4,
    Top = 8,
    Any = Floor | Wall | Ceiling,
}

/// <summary>A ray from the camera through the mouse, in world coordinates. The direction need not be one meter long.</summary>
public readonly record struct SurfaceRay(double X, double Y, double Z, double DX, double DY, double DZ)
{
    public (double X, double Y, double Z) At(double t) => (X + DX * t, Y + DY * t, Z + DZ * t);
}

/// <summary>
/// Where the mouse points on a surface: which surface, on which floor (map), the point, the way the surface faces out
/// (one meter long), the wall face when it is a wall, and how far along the ray the point is.
/// </summary>
public readonly record struct SurfaceHit(
    Surface Surface,
    int Map,
    (double X, double Y, double Z) Point,
    (double X, double Y, double Z) Outward,
    WallFace? Face,
    double Distance);

public static class Surfaces
{
    public static SurfaceSet Of(Surface surface) => surface switch
    {
        Surface.Floor => SurfaceSet.Floor,
        Surface.Wall => SurfaceSet.Wall,
        Surface.Ceiling => SurfaceSet.Ceiling,
        _ => SurfaceSet.None,
    };

    public static bool Has(this SurfaceSet set, Surface surface) => (set & Of(surface)) != 0;

    /// <summary>
    /// Which of the two hits a piece that may go on those surfaces takes. A wall closer than the floor wins when the
    /// piece may go on a wall. Otherwise the floor wins when the piece may go there, so a floor piece looks through
    /// walls the way it always has. A wall piece aimed at the floor in front of a wall gets nothing.
    /// </summary>
    public static SurfaceHit? Choose(SurfaceHit? floor, SurfaceHit? wall, SurfaceSet allowed)
    {
        var wallIsNearer = wall is { } w && (floor is not { } f || w.Distance <= f.Distance);

        if (wallIsNearer && allowed.Has(Surface.Wall)) return wall;
        if (floor != null && allowed.Has(Surface.Floor)) return floor;

        return null;
    }
}

/// <summary>
/// The ceiling. The game has no ceiling to point at, so its height is taken from the tops of the walls around, and a
/// piece goes to it from the floor point under the mouse.
/// </summary>
public static class Ceiling
{
    /// <summary>The tilt that hangs a piece made for a wall from the ceiling: its back goes up.</summary>
    public const double WallPieceTilt = 270;

    /// <summary>
    /// The ceiling's height over a floor: the middle of the tops of the walls on that floor, or null when it has none.
    /// The middle one is used so a tall chimney or a low railing does not decide it.
    /// </summary>
    public static double? HeightOf(IReadOnlyList<WallBox> boxes, double floorY)
    {
        var tops = new List<double>();

        for (var i = 0; i < boxes.Count; i++)
        {
            if (WallFaces.IsInView(boxes[i], floorY)) tops.Add(boxes[i].Top);
        }

        if (tops.Count == 0) return null;

        tops.Sort();

        return tops[tops.Count / 2];
    }

    /// <summary>
    /// A piece hung with its top at the ceiling, a hair under it, at that place on the floor, turned by ry and tilted by
    /// rx. The size is the piece's own, before the tilt.
    /// </summary>
    public static Pose PoseAt(double x, double z, double ceilingY, PieceSize size, double ry, double rx)
    {
        var tilted = size.Tilted(rx);

        return new Pose(x, ceilingY - WallFaces.Standoff - tilted.MaxY, z, Pose.Angle(rx), Pose.Angle(ry), 0);
    }
}
