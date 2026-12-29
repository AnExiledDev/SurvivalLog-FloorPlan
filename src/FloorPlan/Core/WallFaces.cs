using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// A wall as a box: its middle on the floor plan, its first flat axis (one meter long; the second is that turned a
/// quarter), how far it reaches each way along the two, and the heights of its bottom and top. Any angle is fine.
/// </summary>
public readonly record struct WallBox(double MiddleX, double MiddleZ, double AxisX, double AxisZ, double HalfA, double HalfB, double Bottom, double Top)
{
    /// <summary>The box a collider's bottom corners and heights describe. A is the corner before B, and C the one after.</summary>
    public static WallBox From(WallPiece piece)
    {
        var (abX, abZ) = (piece.B.X - piece.A.X, piece.B.Z - piece.A.Z);
        var (bcX, bcZ) = (piece.C.X - piece.B.X, piece.C.Z - piece.B.Z);
        var ab = Math.Sqrt(abX * abX + abZ * abZ);
        var bc = Math.Sqrt(bcX * bcX + bcZ * bcZ);
        var (axisX, axisZ) = ab > 1e-9 ? (abX / ab, abZ / ab) : (1.0, 0.0);

        return new WallBox(
            (piece.A.X + piece.C.X) / 2,
            (piece.A.Z + piece.C.Z) / 2,
            axisX,
            axisZ,
            ab / 2,
            bc / 2,
            piece.MinY,
            piece.MaxY);
    }
}

/// <summary>
/// One upright side of a wall box: 0 and 1 face along the box's first axis and against it, 2 and 3 along its second
/// axis and against it. On a face, u runs along it to the right as seen from in front, v is the height, and depth is how
/// far out from it.
/// </summary>
public readonly record struct WallFace(WallBox Box, int Side)
{
    /// <summary>The way the face looks out, on the floor plan, one meter long.</summary>
    public (double X, double Z) Normal => Side switch
    {
        0 => (Box.AxisX, Box.AxisZ),
        1 => (-Box.AxisX, -Box.AxisZ),
        2 => (-Box.AxisZ, Box.AxisX),
        _ => (Box.AxisZ, -Box.AxisX),
    };

    /// <summary>The way u runs: right, for someone standing in front of the face and looking at it.</summary>
    public (double X, double Z) Along
    {
        get
        {
            var (nx, nz) = Normal;

            // Unity's world is left-handed: looking along (fx, fz), right is (fz, -fx), and here forward is -n.
            return (-nz, nx);
        }
    }

    /// <summary>How far the face reaches each way from its middle along u.</summary>
    public double HalfWidth => Side < 2 ? Box.HalfB : Box.HalfA;

    public (double X, double Z) Middle
    {
        get
        {
            var (nx, nz) = Normal;
            var depth = Side < 2 ? Box.HalfA : Box.HalfB;

            return (Box.MiddleX + nx * depth, Box.MiddleZ + nz * depth);
        }
    }

    /// <summary>
    /// The turn that puts a piece's back against the face. A wall piece has its back at its own z 0 and its front toward
    /// -z, so its +z points into the wall.
    /// </summary>
    public double Ry
    {
        get
        {
            var (nx, nz) = Normal;

            return Pose.Angle(Math.Atan2(-nx, -nz) * 180.0 / Math.PI);
        }
    }

    /// <summary>Where a point on the floor plan is along the face, and how far out from it.</summary>
    public (double U, double Depth) ToFlat(double x, double z)
    {
        var (mx, mz) = Middle;
        var (ux, uz) = Along;
        var (nx, nz) = Normal;
        var dx = x - mx;
        var dz = z - mz;

        return (dx * ux + dz * uz, dx * nx + dz * nz);
    }

    public (double X, double Z) ToWorld(double u, double depth)
    {
        var (mx, mz) = Middle;
        var (ux, uz) = Along;
        var (nx, nz) = Normal;

        return (mx + ux * u + nx * depth, mz + uz * u + nz * depth);
    }
}

/// <summary>
/// Finding the wall face under the mouse and putting a piece on it. Plain math on the walls already read, so it runs
/// without the game.
/// </summary>
public static class WallFaces
{
    /// <summary>A piece sits this far out from the face, so the two never flicker into each other.</summary>
    public const double Standoff = 0.005;

    /// <summary>A piece on a wall keeps its bottom at least this far over the floor.</summary>
    public const double FloorClearance = 0.05;

    /// <summary>The face in use is kept until the mouse ray is this far off its edge, so a corner does not flicker.</summary>
    public const double HoldReach = 0.15;

    /// <summary>A floor piece whose nearest side is this far in front of a wall or closer is lined up with.</summary>
    public const double FrontReach = 0.8;

    /// <summary>
    /// Whether a wall belongs to the floor in view. The game hides other floors without turning off their colliders, so
    /// a ray can reach a wall of the floor above or below.
    /// </summary>
    public static bool IsInView(WallBox box, double floorY) => Walls.CrossesBand(box.Bottom, box.Top, floorY);

    /// <summary>
    /// The wall face the ray points at, or null. The face in use (held) is kept while the ray is within reach of it.
    /// Otherwise it is the nearest upright side facing the camera of a wall on the floor in view. A ray that meets a
    /// wall on its top or bottom first gets nothing from that wall. Pass the face of the hit back in as held next time.
    /// </summary>
    public static SurfaceHit? Hit(SurfaceRay ray, IReadOnlyList<WallBox> boxes, double floorY, int map, WallFace? held)
    {
        var length = Math.Sqrt(ray.DX * ray.DX + ray.DY * ray.DY + ray.DZ * ray.DZ);

        if (length < 1e-12) return null;
        if (held is { } face && IsKept(ray, boxes, floorY, face) is { } t) return HitOn(ray, face, t, length, map);

        WallFace? best = null;
        var bestT = double.MaxValue;

        for (var i = 0; i < boxes.Count; i++)
        {
            if (!IsInView(boxes[i], floorY)) continue;
            if (Enter(ray, boxes[i]) is not { } entry || entry.T >= bestT) continue;

            best = entry.Face;
            bestT = entry.T;
        }

        return best is { } found ? HitOn(ray, found, bestT, length, map) : null;
    }

    /// <summary>
    /// The piece's rectangle in the face's u and v moved up or down to fit between the floor and the wall's top, or null
    /// when it is too tall to fit: a low railing takes no piece that would hang above it.
    /// </summary>
    public static SnapRect? Fit(WallFace face, SnapRect rect, double floorY)
    {
        var low = Math.Max(floorY + FloorClearance, face.Box.Bottom);
        var high = face.Box.Top;

        if (rect.Height > high - low + 1e-9) return null;
        if (rect.MinV < low) return rect.Moved(0, low - rect.MinV);
        if (rect.MaxV > high) return rect.Moved(0, high - rect.MaxV);

        return rect;
    }

    /// <summary>
    /// The pose that puts a piece of that size where its rectangle is on the face: back to the wall, a hair out from it.
    /// The size is read from the piece, so a pivot at its bottom or its middle both land right.
    /// </summary>
    public static Pose PoseOn(WallFace face, SnapRect rect, PieceSize size)
    {
        var u = (rect.MinU + rect.MaxU) / 2 - (size.MinX + size.MaxX) / 2;
        var y = rect.MinV - size.MinY;
        var (x, z) = face.ToWorld(u, Standoff + size.MaxZ);

        return new Pose(x, y, z, 0, face.Ry, 0);
    }

    /// <summary>
    /// What a piece on this face lines up with, as rectangles in its u and v, put in the list given (cleared first, so
    /// one list serves a whole drag): the face itself, for its ends, bottom and top; then every piece around that is on
    /// it or stands no more than <see cref="FrontReach"/> in front of it. Pieces behind it are left out.
    /// </summary>
    public static void Neighbors(WallFace face, double floorY, IReadOnlyList<PlacedPiece> around, List<SnapTarget> into)
    {
        var half = face.HalfWidth;

        into.Clear();
        into.Add(new SnapTarget(new SnapRect(-half, Math.Max(floorY + FloorClearance, face.Box.Bottom), half, face.Box.Top), SnapKind.Bounds));

        for (var i = 0; i < around.Count; i++)
        {
            var piece = around[i];
            var turn = Quat.Of(piece.Pose);
            var (minU, minV, minDepth) = (double.MaxValue, double.MaxValue, double.MaxValue);
            var (maxU, maxV, maxDepth) = (double.MinValue, double.MinValue, double.MinValue);

            for (var corner = 0; corner < 8; corner++)
            {
                var (cx, cy, cz) = piece.Size.Corner(corner);
                var (rx, ry, rz) = turn.Rotate(cx, cy, cz);
                var (u, depth) = face.ToFlat(piece.Pose.X + rx, piece.Pose.Z + rz);
                var v = piece.Pose.Y + ry;

                (minU, maxU) = (Math.Min(minU, u), Math.Max(maxU, u));
                (minV, maxV) = (Math.Min(minV, v), Math.Max(maxV, v));
                (minDepth, maxDepth) = (Math.Min(minDepth, depth), Math.Max(maxDepth, depth));
            }

            if (maxDepth <= 0 || minDepth > FrontReach) continue;

            into.Add(new SnapTarget(new SnapRect(minU, minV, maxU, maxV), piece.IsOpening ? SnapKind.Opening : SnapKind.Piece));
        }
    }

    /// <summary>How far along the ray the held face still counts, or null when the ray has left it.</summary>
    private static double? IsKept(SurfaceRay ray, IReadOnlyList<WallBox> boxes, double floorY, WallFace face)
    {
        if (!IsInView(face.Box, floorY) || !Contains(boxes, face.Box)) return null;

        var (nx, nz) = face.Normal;
        var facing = ray.DX * nx + ray.DZ * nz;

        // The face looks away from the camera, or the ray runs along it.
        if (facing > -1e-9) return null;

        var (mx, mz) = face.Middle;
        var t = ((mx - ray.X) * nx + (mz - ray.Z) * nz) / facing;

        if (t <= 0) return null;

        var (x, y, z) = ray.At(t);
        var (u, _) = face.ToFlat(x, z);
        var offSide = Math.Max(0, Math.Abs(u) - face.HalfWidth);
        var offEnd = Math.Max(0, Math.Max(face.Box.Bottom - y, y - face.Box.Top));

        return offSide * offSide + offEnd * offEnd <= HoldReach * HoldReach ? t : null;
    }

    private static bool Contains(IReadOnlyList<WallBox> boxes, WallBox box)
    {
        for (var i = 0; i < boxes.Count; i++)
        {
            if (boxes[i] == box) return true;
        }

        return false;
    }

    private static SurfaceHit HitOn(SurfaceRay ray, WallFace face, double t, double length, int map)
    {
        var (nx, nz) = face.Normal;

        return new SurfaceHit(Surface.Wall, map, ray.At(t), (nx, 0, nz), face, t * length);
    }

    /// <summary>
    /// Where the ray goes into the box from outside, and through which upright side, or null when it misses, starts
    /// inside, or goes in through the top or bottom.
    /// </summary>
    private static (double T, WallFace Face)? Enter(SurfaceRay ray, WallBox box)
    {
        var (ax, az) = (box.AxisX, box.AxisZ);
        var (bx, bz) = (-box.AxisZ, box.AxisX);
        var (ox, oz) = (ray.X - box.MiddleX, ray.Z - box.MiddleZ);
        var near = double.MinValue;
        var far = double.MaxValue;
        var enteredBy = -1;

        bool Slab(double origin, double direction, double low, double high, int plusSide, int minusSide)
        {
            if (Math.Abs(direction) < 1e-12) return origin >= low && origin <= high;

            var t1 = (low - origin) / direction;
            var t2 = (high - origin) / direction;
            var tIn = Math.Min(t1, t2);

            // Going the minus way, the ray comes in through the plus side.
            if (tIn > near)
            {
                near = tIn;
                enteredBy = direction < 0 ? plusSide : minusSide;
            }

            far = Math.Min(far, Math.Max(t1, t2));

            return true;
        }

        if (!Slab(ox * ax + oz * az, ray.DX * ax + ray.DZ * az, -box.HalfA, box.HalfA, 0, 1)) return null;
        if (!Slab(ox * bx + oz * bz, ray.DX * bx + ray.DZ * bz, -box.HalfB, box.HalfB, 2, 3)) return null;
        if (!Slab(ray.Y, ray.DY, box.Bottom, box.Top, -1, -1)) return null;
        if (near > far || near <= 0 || enteredBy < 0) return null;

        return (near, new WallFace(box, enteredBy));
    }
}
