using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// A box of the home (a wall, a railing, a prop of the scene, or furniture placed in it when IsPlaced) as the floor
/// sees it: the floor it covers and how high it reaches.
/// </summary>
public sealed record SceneBox(string Name, FloorQuad Area, double MinY, double MaxY, bool IsPlaced = false);

/// <summary>
/// The home as the game's physics has it. Boxes gives the boxes standing on that floor of the home near it, apart from
/// the furniture placed in it; BlockersAt everything over that area from just above the floor to about table height,
/// first by name, with furniture placed in the home marked IsPlaced (the piece being moved left out); IsHomeFloor
/// whether a point is over the home's own floor at about that height, or null when that floor's own floor can't be told.
/// </summary>
public interface IHomeShape
{
    IReadOnlyList<SceneBox> Boxes(int map, double floorY);

    IReadOnlyList<SceneBox> BlockersAt(FloorQuad area, double floorY);

    bool? IsHomeFloor(int map, double x, double z, double floorY);
}

/// <summary>
/// The wall faces nearest a point along each of the grid's two axes: LowU is the nearest face of a wall on the side of
/// smaller u, facing the point, HighU the nearest on the other side; the same for v. Null where no wall is in reach.
/// </summary>
public readonly record struct FreeFaces(double? LowU, double? HighU, double? LowV, double? HighV);

/// <summary>
/// Walls and railings, found among the home's boxes: a box no thicker than MaxThickness and at least MinLength long,
/// standing on the floor. Free placement lines its squares up on the face of the wall nearest the mouse on each axis
/// and puts a piece flush with a wall it comes near, as the game's own spots are.
/// </summary>
public static class FreeWalls
{
    public const double MaxThickness = 0.6;
    public const double MinLength = 0.9;

    /// <summary>A wall counts when it reaches from below this high over the floor...</summary>
    public const double BandLow = 0.05;

    /// <summary>...to above this low: so the floor itself and what hangs high on a wall don't count.</summary>
    public const double BandHigh = 1.0;

    /// <summary>How far from the mouse a wall's face may be and still line up the squares.</summary>
    public const double Reach = 10.0;

    /// <summary>A wall counts for a point this far past either of its ends, so a doorway does not break the line.</summary>
    public const double DoorSlack = 1.0;

    /// <summary>A wall this many degrees off the grid's axes is taken to run along them.</summary>
    public const double AngleSlack = 2.0;

    public static bool IsWall(SceneBox box, double floorY)
    {
        if (box.MaxY <= floorY + BandLow || box.MinY >= floorY + BandHigh) return false;

        var (a, b) = Sides(box.Area);

        return Math.Min(a, b) <= MaxThickness && Math.Max(a, b) >= MinLength;
    }

    /// <summary>
    /// The grid with its lines on the nearer of the two wall faces each way, when there is one; along an axis with no
    /// wall in reach it keeps its own lines.
    /// </summary>
    public static FreeGridFrame Align(FreeGridFrame grid, FreeFaces faces, double x, double z)
    {
        var (u, v) = grid.ToGrid(x, z);

        return grid with
        {
            OffsetU = OffsetOf(faces.LowU, faces.HighU, u, grid.OffsetU, grid.Step),
            OffsetV = OffsetOf(faces.LowV, faces.HighV, v, grid.OffsetV, grid.Step),
        };
    }

    private static double OffsetOf(double? low, double? high, double at, double own, double step)
    {
        double? face = low is { } l && (high is not { } h || at - l <= h - at) ? low : high;

        if (face is not { } f || step <= 0) return own;

        var offset = f - Math.Floor(f / step) * step;

        return Math.Round(offset, 4);
    }

    /// <summary>How long the quad's two sides are.</summary>
    public static (double AB, double BC) Sides(FloorQuad quad) => (Distance(quad.A, quad.B), Distance(quad.B, quad.C));

    private static double Distance((double X, double Z) a, (double X, double Z) b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
}

/// <summary>The walls of one floor seen along one grid's axes, for finding the faces nearest a point fast.</summary>
public sealed class FreeWallSet
{
    private readonly FreeGridFrame _grid;
    private readonly List<Face> _alongU = new();
    private readonly List<Face> _alongV = new();

    /// <summary>A wall's two faces across it (Low, High) and where it runs from and to along it.</summary>
    private readonly record struct Face(double Low, double High, double From, double To);

    public FreeWallSet(IEnumerable<SceneBox> boxes, double floorY, int theta)
    {
        _grid = new FreeGridFrame(theta, 0, 0, 1);

        foreach (var box in boxes)
        {
            if (!FreeWalls.IsWall(box, floorY)) continue;

            var minU = double.MaxValue;
            var maxU = double.MinValue;
            var minV = double.MaxValue;
            var maxV = double.MinValue;

            foreach (var (x, z) in box.Area.Corners)
            {
                var (u, v) = _grid.ToGrid(x, z);

                minU = Math.Min(minU, u);
                maxU = Math.Max(maxU, u);
                minV = Math.Min(minV, v);
                maxV = Math.Max(maxV, v);
            }

            var (ab, bc) = FreeWalls.Sides(box.Area);
            var (from, to) = ab >= bc ? (box.Area.A, box.Area.B) : (box.Area.B, box.Area.C);
            var (fu, fv) = _grid.ToGrid(from.X, from.Z);
            var (tu, tv) = _grid.ToGrid(to.X, to.Z);
            var angle = Math.Abs(Math.Atan2(tv - fv, tu - fu) * 180.0 / Math.PI) % 180.0;
            var offAxis = Math.Min(angle, 180.0 - angle);

            if (offAxis <= FreeWalls.AngleSlack) _alongU.Add(new Face(minV, maxV, minU, maxU));
            else if (Math.Abs(offAxis - 90.0) <= FreeWalls.AngleSlack) _alongV.Add(new Face(minU, maxU, minV, maxV));
        }
    }

    public int Theta => _grid.Theta;

    public int Count => _alongU.Count + _alongV.Count;

    public FreeFaces FacesAt(double x, double z)
    {
        var (u, v) = _grid.ToGrid(x, z);
        var (lowU, highU) = Nearest(_alongV, u, v);
        var (lowV, highV) = Nearest(_alongU, v, u);

        return new FreeFaces(lowU, highU, lowV, highV);
    }

    /// <summary>The nearest face on each side of the point across the walls, of walls that run past it along them.</summary>
    private static (double? Low, double? High) Nearest(List<Face> faces, double across, double along)
    {
        double? low = null;
        double? high = null;

        foreach (var face in faces)
        {
            if (along < face.From - FreeWalls.DoorSlack || along > face.To + FreeWalls.DoorSlack) continue;

            if (face.High <= across + 1e-9)
            {
                if (across - face.High <= FreeWalls.Reach && (low is not { } l || face.High > l)) low = face.High;
            }
            else if (face.Low >= across - 1e-9)
            {
                if (face.Low - across <= FreeWalls.Reach && (high is not { } h || face.Low < h)) high = face.Low;
            }
        }

        return (low, high);
    }
}
