using System;

namespace FloorPlan.Core;

/// <summary>
/// How far a piece reaches from its spot's point along the piece's own axes, before it is turned, in meters. The point
/// need not be in the middle: a TV stands on its point, most wall pieces have their back on it.
/// </summary>
public readonly record struct PieceSize(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)
{
    public double Width => MaxX - MinX;

    public double Height => MaxY - MinY;

    public double Depth => MaxZ - MinZ;

    /// <summary>The part of the floor it covers, for the lining-up tools that work on the floor plan.</summary>
    public Footprint Footprint => new(MinX, MinZ, MaxX, MaxZ);

    /// <summary>One of the eight corners, numbered by bits: 1 picks the far x, 2 the far y, 4 the far z.</summary>
    public (double X, double Y, double Z) Corner(int index) =>
        ((index & 1) == 0 ? MinX : MaxX, (index & 2) == 0 ? MinY : MaxY, (index & 4) == 0 ? MinZ : MaxZ);

    /// <summary>
    /// The size of the piece tilted by rx and rz, along the axes it still has after them. Unity turns z first, then x,
    /// then y, so the turn about y that comes last can work on this as on any upright piece.
    /// </summary>
    public PieceSize Tilted(double rx, double rz = 0)
    {
        if (Pose.Angle(rx) == 0 && Pose.Angle(rz) == 0) return this;

        var tilt = Quat.FromEuler(rx, 0, rz);
        var (minX, minY, minZ) = (double.MaxValue, double.MaxValue, double.MaxValue);
        var (maxX, maxY, maxZ) = (double.MinValue, double.MinValue, double.MinValue);

        for (var index = 0; index < 8; index++)
        {
            var (cx, cy, cz) = Corner(index);
            var (x, y, z) = tilt.Rotate(cx, cy, cz);

            (minX, maxX) = (Math.Min(minX, x), Math.Max(maxX, x));
            (minY, maxY) = (Math.Min(minY, y), Math.Max(maxY, y));
            (minZ, maxZ) = (Math.Min(minZ, z), Math.Max(maxZ, z));
        }

        return new PieceSize(Clean(minX), Clean(minY), Clean(minZ), Clean(maxX), Clean(maxY), Clean(maxZ));
    }

    /// <summary>
    /// The size used for an empty spot of that type, when no piece stands on it to measure. The floor plan matches the
    /// game's spot boxes. The heights are a fair guess, since the game's boxes don't show one.
    /// </summary>
    public static PieceSize OfType(int type)
    {
        var floor = FloorDump.FootprintOf(type);
        var (minY, maxY) = type switch
        {
            SlotTypes.Wall => (-0.3, 0.3),
            SlotTypes.Window => (-0.6, 0.6),
            SlotTypes.Door => (0.0, 2.2),
            SlotTypes.Tabletop => (0.0, 0.3),
            SlotTypes.Bed => (0.0, 0.6),
            _ => (0.0, 1.0),
        };

        return new PieceSize(floor.MinX, minY, floor.MinZ, floor.MaxX, maxY, floor.MaxZ);
    }

    /// <summary>A quarter turn leaves 1e-17 where 0 belongs; that would read as a shift in a test or a name.</summary>
    private static double Clean(double value) => Math.Abs(value) < 1e-9 ? 0 : value;
}

/// <summary>A piece or spot standing in the home, for lining up with: where it is, its size, and whether it is a door or window.</summary>
public readonly record struct PlacedPiece(Pose Pose, PieceSize Size, bool IsOpening);
