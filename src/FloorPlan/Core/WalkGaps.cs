using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>A flat rectangle on the floor, in world x and z (meters).</summary>
public readonly record struct FloorRect(double MinX, double MinZ, double MaxX, double MaxZ);

/// <summary>
/// How far a spot's box reaches from the spot's point along the spot's own axes before it is turned, in meters. The box
/// need not be centered on the point.
/// </summary>
public readonly record struct Footprint(double MinX, double MinZ, double MaxX, double MaxZ)
{
    /// <summary>The world rectangle the box covers with the spot at that pose, turned about the vertical axis.</summary>
    public FloorRect Around(Pose pose)
    {
        var minX = double.MaxValue;
        var minZ = double.MaxValue;
        var maxX = double.MinValue;
        var maxZ = double.MinValue;

        foreach (var (x, z) in new[] { (MinX, MinZ), (MinX, MaxZ), (MaxX, MinZ), (MaxX, MaxZ) })
        {
            var (wx, wz) = ToWorld(pose, x, z);

            minX = Math.Min(minX, wx);
            maxX = Math.Max(maxX, wx);
            minZ = Math.Min(minZ, wz);
            maxZ = Math.Max(maxZ, wz);
        }

        return new FloorRect(minX, minZ, maxX, maxZ);
    }

    /// <summary>Where a point given along the spot's own x and z lands on the floor with the spot at that pose.</summary>
    public static (double X, double Z) ToWorld(Pose pose, double x, double z)
    {
        var angle = pose.Ry * Math.PI / 180.0;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);

        // Unity turns (1, 0, 0) by Ry to (cos, 0, -sin) and (0, 0, 1) to (sin, 0, cos).
        return (pose.X + x * cos + z * sin, pose.Z - x * sin + z * cos);
    }
}

/// <summary>A spot's box on the floor: the floor height it stands at and the area it covers.</summary>
public sealed record WalkBox(string Name, double Y, FloorRect Area);

/// <summary>A strip of floor between two boxes that is too narrow to walk through, drawn at height Y.</summary>
public readonly record struct NarrowGap(FloorRect Area, double Y);

/// <summary>
/// Where spots stand too close for a character to walk between them, the game's spots included, since any of them
/// can be moved. Walls are not known here, so a spot close to a wall is not caught.
/// </summary>
public static class WalkGaps
{
    /// <summary>Five normal steps: the gap the editor asks for by default.</summary>
    public const double DefaultMinGap = 0.5;

    /// <summary>Rounding from many 10 cm steps in floats must not turn a gap of exactly the minimum red.</summary>
    private const double Tolerance = 0.001;

    /// <summary>
    /// Boxes this close are side by side on purpose (the editor leaves a 2 cm gap between spots it puts together): the
    /// floor between them is no way through, so it is not a narrow gap.
    /// </summary>
    public const double Touching = 0.05;

    /// <summary>The boxes on that floor of every spot a character walks around, as each one is now.</summary>
    public static List<WalkBox> Boxes(Editor editor, int map, Func<int, Footprint?> footprintOf)
    {
        var boxes = new List<WalkBox>();

        foreach (var spot in editor.AllSpots)
        {
            if (spot.Map != map || !SlotTypes.StandsOnFloor(spot.Type)) continue;
            if (footprintOf(spot.Type) is not { } footprint) continue;

            boxes.Add(new WalkBox(spot.Name, spot.Pose.Y, footprint.Around(spot.Pose)));
        }

        return boxes;
    }

    /// <summary>
    /// Every gap between two boxes that is wider than touching and narrower than minGap. A gap between two spots that
    /// are both left out by <paramref name="isLeftOut"/> is not one: the game puts some of its spots that close together.
    /// </summary>
    public static List<NarrowGap> Narrow(IReadOnlyList<WalkBox> boxes, double minGap, Func<string, bool>? isLeftOut = null)
    {
        var gaps = new List<NarrowGap>();

        for (var i = 0; i < boxes.Count; i++)
        {
            for (var j = i + 1; j < boxes.Count; j++)
            {
                var a = boxes[i];
                var b = boxes[j];

                if (isLeftOut != null && isLeftOut(a.Name) && isLeftOut(b.Name)) continue;
                if (Between(a.Area, b.Area, minGap) is { } area) gaps.Add(new NarrowGap(area, Math.Min(a.Y, b.Y)));
            }
        }

        return gaps;
    }

    /// <summary>The floor between two rectangles when they are apart by less than minGap, else null.</summary>
    public static FloorRect? Between(FloorRect a, FloorRect b, double minGap)
    {
        // Positive when apart along that axis, negative when they overlap along it.
        var gapX = Math.Max(b.MinX - a.MaxX, a.MinX - b.MaxX);
        var gapZ = Math.Max(b.MinZ - a.MaxZ, a.MinZ - b.MaxZ);
        var isApartX = gapX > Touching;
        var isApartZ = gapZ > Touching;

        if (!isApartX && !isApartZ) return null;

        var distance = isApartX && isApartZ ? Math.Sqrt(gapX * gapX + gapZ * gapZ) : Math.Max(gapX, gapZ);

        if (distance >= minGap - Tolerance) return null;

        // Side by side, the strip runs only where they face each other; it has no length when they only meet at a corner.
        if (isApartX && !isApartZ && gapZ > -Tolerance) return null;
        if (isApartZ && !isApartX && gapX > -Tolerance) return null;

        var x = isApartX ? (Math.Min(a.MaxX, b.MaxX), Math.Max(a.MinX, b.MinX)) : (Math.Max(a.MinX, b.MinX), Math.Min(a.MaxX, b.MaxX));
        var z = isApartZ ? (Math.Min(a.MaxZ, b.MaxZ), Math.Max(a.MinZ, b.MinZ)) : (Math.Max(a.MinZ, b.MinZ), Math.Min(a.MaxZ, b.MaxZ));

        return new FloorRect(x.Item1, z.Item1, x.Item2, z.Item2);
    }
}

/// <summary>One line of the editor's floor grid, along x (constant z) or along z (constant x).</summary>
public readonly record struct GridLine(bool AlongX, double At, double From, double To, bool IsMajor);

/// <summary>
/// The editor's floor grid around the selected spot: one square per normal step (10 cm), a stronger line every five
/// squares, lined up on the spot's point so each press moves the spot exactly one square.
/// </summary>
public static class FloorGrid
{
    public const double Cell = 0.1;
    public const int MajorEvery = 5;

    public static List<GridLine> Lines(double centerX, double centerZ, double reach)
    {
        var lines = new List<GridLine>();
        var count = (int)Math.Round(reach / Cell);

        for (var k = -count; k <= count; k++)
        {
            var isMajor = k % MajorEvery == 0;
            var offset = k * Cell;

            lines.Add(new GridLine(true, centerZ + offset, centerX - reach, centerX + reach, isMajor));
            lines.Add(new GridLine(false, centerX + offset, centerZ - reach, centerZ + reach, isMajor));
        }

        return lines;
    }
}
