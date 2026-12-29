using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>
/// One box collider of the home as the floor sees it: three corners of its bottom in turn (the fourth is A + C - B), and
/// how high it reaches.
/// </summary>
public readonly record struct WallPiece((double X, double Z) A, (double X, double Z) B, (double X, double Z) C, double MinY, double MaxY);

/// <summary>
/// The home's walls and railings among its colliders: a box no thicker than MaxThickness and at least MinLength long,
/// standing on the floor, running along the world's axes. The lining-up tools put a spot flush with one and Check floor
/// walks around them.
/// </summary>
public static class Walls
{
    public const double MaxThickness = 0.6;
    public const double MinLength = 0.9;

    /// <summary>A wall counts when it reaches from below this high over the floor...</summary>
    public const double BandLow = 0.05;

    /// <summary>...to above this low: so the floor itself and what hangs high on a wall don't count.</summary>
    public const double BandHigh = 1.0;

    /// <summary>A wall this many degrees off the world's axes is taken to run along them; one further off is left out.</summary>
    public const double AngleSlack = 2.0;

    /// <summary>The floor the wall covers, or null when the piece is no wall standing on a floor at that height.</summary>
    public static FloorRect? AsWall(WallPiece piece, double floorY)
    {
        if (!CrossesBand(piece.MinY, piece.MaxY, floorY)) return null;

        var ab = Length(piece.A, piece.B);
        var bc = Length(piece.B, piece.C);

        if (Math.Min(ab, bc) > MaxThickness || Math.Max(ab, bc) < MinLength) return null;

        var (from, to) = ab >= bc ? (piece.A, piece.B) : (piece.B, piece.C);
        var angle = Math.Abs(Math.Atan2(to.Z - from.Z, to.X - from.X) * 180.0 / Math.PI) % 90.0;

        if (Math.Min(angle, 90.0 - angle) > AngleSlack) return null;

        var d = (X: piece.A.X + piece.C.X - piece.B.X, Z: piece.A.Z + piece.C.Z - piece.B.Z);
        var xs = new[] { piece.A.X, piece.B.X, piece.C.X, d.X };
        var zs = new[] { piece.A.Z, piece.B.Z, piece.C.Z, d.Z };

        return new FloorRect(xs.Min(), zs.Min(), xs.Max(), zs.Max());
    }

    /// <summary>
    /// Whether something reaching from bottom to top stands on the floor at that height: it crosses the band just over
    /// it. A wall of the floor above or below, whose collider the game leaves on while that floor is hidden, does not.
    /// </summary>
    public static bool CrossesBand(double bottom, double top, double floorY) => top > floorY + BandLow && bottom < floorY + BandHigh;

    /// <summary>
    /// The whole box, height kept and at any angle, for hanging things on, or null when it does not stand on the floor at
    /// that height. Unlike <see cref="AsWall"/> it keeps short, thick and slanted walls: each of their sides is a face.
    /// </summary>
    public static WallBox? AsBox(WallPiece piece, double floorY) =>
        CrossesBand(piece.MinY, piece.MaxY, floorY) ? WallBox.From(piece) : null;

    /// <summary>The height of a floor (map): the middle height of the game's spots standing on it, or null when it has none.</summary>
    public static double? FloorY(IEnumerable<GameSpot> spots, int map)
    {
        var heights = spots.Where(s => s.Map == map && SlotTypes.StandsOnFloor(s.Type)).Select(s => s.Pose.Y).OrderBy(y => y).ToList();

        return heights.Count == 0 ? null : heights[heights.Count / 2];
    }

    private static double Length((double X, double Z) a, (double X, double Z) b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
}
