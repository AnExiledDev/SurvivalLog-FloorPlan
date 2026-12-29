using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// One box collider read from the home. Painted is a box of the wall paint the player can change
/// (Renovation/Wall in its path): it is drawn exactly where the wall shows.
/// </summary>
public readonly record struct ReadWall(WallBox Box, bool IsPainted);

/// <summary>
/// The walls of one floor, ready for pointing at. The game often keeps two boxes for one wall (a collider and the paint
/// in front of it) and cuts a long wall into pieces, so boxes of one wall are joined first. Most room walls are drawn
/// only about 1 m tall while the game hangs its own wall spots up to nearly 3 m, so a room wall can be used up to
/// <see cref="RoomHeight"/> over the floor. A railing keeps its real height.
/// </summary>
public sealed class WallSet
{
    /// <summary>A room wall can be used up to this high over its floor, even when it is drawn lower.</summary>
    public const double RoomHeight = 4.0;

    /// <summary>Two layers of one wall: parallel boxes no further apart than this.</summary>
    public const double JoinAcross = 0.3;

    /// <summary>How far apart two boxes on one line may be, end to end, and how much their sides may differ, to join.</summary>
    public const double JoinSlack = 0.05;

    /// <summary>Two boxes count as parallel when their long sides are within about 2 degrees.</summary>
    public const double ParallelSlack = 0.035;

    /// <summary>
    /// A box thinner than this is a railing (guard rails, stair rails, cages): drawn at its real height, so it is never
    /// raised. Every room wall in the four homes is at least 0.2 m thick.
    /// </summary>
    public const double RailingThickness = 0.14;

    /// <summary>A wall drawn lower than this over the floor is a curb or a flower bed, so it is not raised either.</summary>
    public const double MinRaisedTop = 0.9;

    private readonly WallBox[] _one = new WallBox[1];

    private WallSet(double floorY, IReadOnlyList<WallBox> drawn, IReadOnlyList<WallBox> usable, IReadOnlyList<PlacedPiece> openings)
    {
        FloorY = floorY;
        Drawn = drawn;
        Usable = usable;
        Openings = openings;
    }

    public double FloorY { get; }

    /// <summary>The walls as drawn, for finding the one the mouse is on.</summary>
    public IReadOnlyList<WallBox> Drawn { get; }

    /// <summary>The same walls in the same order, room walls raised: for the face in use and for fitting a piece on it.</summary>
    public IReadOnlyList<WallBox> Usable { get; }

    /// <summary>The windows on this floor, which a piece on a wall must not cover.</summary>
    public IReadOnlyList<PlacedPiece> Openings { get; }

    public static WallSet Empty(double floorY) => new(floorY, Array.Empty<WallBox>(), Array.Empty<WallBox>(), Array.Empty<PlacedPiece>());

    /// <summary>The windows (spots of type 9) on that floor, as pieces to keep clear of.</summary>
    public static List<PlacedPiece> OpeningsOf(IEnumerable<GameSpot> spots, int map)
    {
        var openings = new List<PlacedPiece>();

        foreach (var spot in spots)
        {
            if (spot.Map == map && spot.Type == SlotTypes.Window) openings.Add(new PlacedPiece(spot.Pose, PieceSize.OfType(SlotTypes.Window), true));
        }

        return openings;
    }

    /// <summary>
    /// The walls of a floor from the boxes read there. The same boxes in any order give the same walls, value for value,
    /// so a face kept from an earlier read is still found.
    /// </summary>
    public static WallSet Of(IReadOnlyList<ReadWall> walls, double floorY, IReadOnlyList<PlacedPiece> openings)
    {
        var sorted = new List<ReadWall>(walls);

        sorted.Sort(Compare);

        var groups = new List<Group>();
        var whole = new List<WallBox>();

        foreach (var wall in sorted)
        {
            if (Thickness(wall.Box) > Walls.MaxThickness) whole.Add(wall.Box);
            else groups.Add(Group.Of(wall));
        }

        JoinAll(groups, IsSameWall);
        JoinAll(groups, IsOneLine);

        var drawn = new List<WallBox>(groups.Count + whole.Count);
        var usable = new List<WallBox>(groups.Count + whole.Count);

        foreach (var group in groups)
        {
            var box = group.Box with { Top = group.DrawnTop };

            drawn.Add(box);
            usable.Add(IsRaised(group, floorY) ? box with { Top = Math.Max(group.DrawnTop, floorY + RoomHeight) } : box);
        }

        drawn.AddRange(whole);
        usable.AddRange(whole);

        return new WallSet(floorY, drawn, usable, openings);
    }

    /// <summary>
    /// The wall face the ray points at, or null. The face in use is kept while the ray stays on it, up to its raised top.
    /// Otherwise the nearest drawn wall is found, so a low wall near the camera does not hide a wall seen over it. Only
    /// when no drawn wall is hit, and the caller wants it, does the raised part of a low wall count.
    /// </summary>
    public SurfaceHit? Hit(SurfaceRay ray, int map, WallFace? held, bool reachAboveDrawn)
    {
        if (held is { } face && IndexOf(Usable, face.Box) >= 0)
        {
            _one[0] = face.Box;

            if (WallFaces.Hit(ray, _one, FloorY, map, face) is { } kept && kept.Face == face) return kept;
        }

        if (WallFaces.Hit(ray, Drawn, FloorY, map, null) is { } hit && hit.Face is { } drawnFace)
        {
            var index = IndexOf(Drawn, drawnFace.Box);

            return index < 0 ? hit : hit with { Face = new WallFace(Usable[index], drawnFace.Side) };
        }

        return reachAboveDrawn ? WallFaces.Hit(ray, Usable, FloorY, map, null) : null;
    }

    private static bool IsRaised(Group group, double floorY) =>
        !group.IsRailing && group.Box.HalfA * 2 >= Walls.MinLength && group.DrawnTop >= floorY + MinRaisedTop;

    private static int IndexOf(IReadOnlyList<WallBox> boxes, WallBox box)
    {
        for (var i = 0; i < boxes.Count; i++)
        {
            if (boxes[i] == box) return i;
        }

        return -1;
    }

    private static double Thickness(WallBox box) => 2 * Math.Min(box.HalfA, box.HalfB);

    /// <summary>Joins any two groups the test allows, again and again, until no two are left to join.</summary>
    private static void JoinAll(List<Group> groups, Func<Group, Group, bool> canJoin)
    {
        var joined = true;

        while (joined)
        {
            joined = false;

            for (var i = 0; i < groups.Count && !joined; i++)
            {
                for (var j = i + 1; j < groups.Count; j++)
                {
                    if (!canJoin(groups[i], groups[j])) continue;

                    groups[i] = groups[i].With(groups[j]);
                    groups.RemoveAt(j);
                    joined = true;
                    break;
                }
            }
        }
    }

    /// <summary>Two layers of one wall: parallel, side by side along most of a stretch, and close across.</summary>
    private static bool IsSameWall(Group a, Group b)
    {
        if (!IsParallel(a.Box, b.Box)) return false;

        var (aLo, aHi, bLo, bHi) = Spans(a.Box, b.Box);

        return Overlap(aLo.Along, aHi.Along, bLo.Along, bHi.Along) > JoinSlack
            && -Overlap(aLo.Across, aHi.Across, bLo.Across, bHi.Across) <= JoinAcross;
    }

    /// <summary>
    /// Two pieces of one wall on one line: parallel, the same sides, touching end to end, and drawn from the same bottom
    /// to the same top. A low wall next to a tall one stays apart, so each keeps its own top.
    /// </summary>
    private static bool IsOneLine(Group a, Group b)
    {
        if (!IsParallel(a.Box, b.Box)) return false;
        if (Math.Abs(a.DrawnTop - b.DrawnTop) > JoinSlack || Math.Abs(a.Box.Bottom - b.Box.Bottom) > JoinSlack) return false;

        var (aLo, aHi, bLo, bHi) = Spans(a.Box, b.Box);

        return Overlap(aLo.Along, aHi.Along, bLo.Along, bHi.Along) >= -JoinSlack
            && Math.Abs(aLo.Across - bLo.Across) <= JoinSlack
            && Math.Abs(aHi.Across - bHi.Across) <= JoinSlack;
    }

    private static double Overlap(double aLo, double aHi, double bLo, double bHi) => Math.Min(aHi, bHi) - Math.Max(aLo, bLo);

    private static bool IsParallel(WallBox a, WallBox b) => Math.Abs(a.AxisX * b.AxisZ - a.AxisZ * b.AxisX) <= ParallelSlack;

    /// <summary>Both boxes along and across the first one's axes, measured from its middle.</summary>
    private static ((double Along, double Across) Lo, (double Along, double Across) Hi, (double Along, double Across) OtherLo, (double Along, double Across) OtherHi) Spans(WallBox a, WallBox b)
    {
        var (aLo, aHi) = SpanIn(a, a);
        var (bLo, bHi) = SpanIn(b, a);

        return (aLo, aHi, bLo, bHi);
    }

    /// <summary>How far the box reaches along and across the frame box's axes, from the frame box's middle.</summary>
    private static ((double Along, double Across) Lo, (double Along, double Across) Hi) SpanIn(WallBox box, WallBox frame)
    {
        var (ax, az) = (frame.AxisX, frame.AxisZ);
        var (minA, minB, maxA, maxB) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

        for (var corner = 0; corner < 4; corner++)
        {
            var (x, z) = CornerOf(box, corner);
            var (dx, dz) = (x - frame.MiddleX, z - frame.MiddleZ);
            var along = dx * ax + dz * az;
            var across = -dx * az + dz * ax;

            (minA, maxA) = (Math.Min(minA, along), Math.Max(maxA, along));
            (minB, maxB) = (Math.Min(minB, across), Math.Max(maxB, across));
        }

        return ((minA, minB), (maxA, maxB));
    }

    private static (double X, double Z) CornerOf(WallBox box, int corner)
    {
        var a = (corner & 1) == 0 ? -box.HalfA : box.HalfA;
        var b = (corner & 2) == 0 ? -box.HalfB : box.HalfB;

        return (box.MiddleX + box.AxisX * a - box.AxisZ * b, box.MiddleZ + box.AxisZ * a + box.AxisX * b);
    }

    /// <summary>
    /// The same box turned so its first axis runs along its long side and points to +x (or +z when it runs along z).
    /// Two boxes of one wall then share their axes, whichever way their colliders were turned.
    /// </summary>
    private static WallBox AlongLongSide(WallBox box)
    {
        var (ax, az, halfA, halfB) = box.HalfA >= box.HalfB
            ? (box.AxisX, box.AxisZ, box.HalfA, box.HalfB)
            : (-box.AxisZ, box.AxisX, box.HalfB, box.HalfA);

        if (ax < -1e-9 || (Math.Abs(ax) <= 1e-9 && az < 0)) (ax, az) = (-ax, -az);

        return box with { AxisX = ax, AxisZ = az, HalfA = halfA, HalfB = halfB };
    }

    private static int Compare(ReadWall a, ReadWall b)
    {
        var order = a.Box.MiddleX.CompareTo(b.Box.MiddleX);

        if (order == 0) order = a.Box.MiddleZ.CompareTo(b.Box.MiddleZ);
        if (order == 0) order = a.Box.Bottom.CompareTo(b.Box.Bottom);
        if (order == 0) order = a.Box.Top.CompareTo(b.Box.Top);
        if (order == 0) order = a.Box.HalfA.CompareTo(b.Box.HalfA);
        if (order == 0) order = a.Box.HalfB.CompareTo(b.Box.HalfB);
        if (order == 0) order = a.Box.AxisX.CompareTo(b.Box.AxisX);
        if (order == 0) order = a.IsPainted.CompareTo(b.IsPainted);

        return order;
    }

    /// <summary>
    /// Boxes joined into one wall. Box spans them all, with the top of the highest. The drawn top is that of the paint
    /// when there is any, since a collider behind the paint can reach far higher than what shows.
    /// </summary>
    private readonly record struct Group(WallBox Box, double DrawnTop, bool IsPainted, bool IsRailing)
    {
        public static Group Of(ReadWall wall) =>
            new(AlongLongSide(wall.Box), wall.Box.Top, wall.IsPainted, !wall.IsPainted && Thickness(wall.Box) < RailingThickness);

        public Group With(Group other)
        {
            var (lo, hi) = SpanIn(Box, Box);
            var (otherLo, otherHi) = SpanIn(other.Box, Box);
            var (minA, maxA) = (Math.Min(lo.Along, otherLo.Along), Math.Max(hi.Along, otherHi.Along));
            var (minB, maxB) = (Math.Min(lo.Across, otherLo.Across), Math.Max(hi.Across, otherHi.Across));
            var (midA, midB) = ((minA + maxA) / 2, (minB + maxB) / 2);
            var box = Box with
            {
                MiddleX = Box.MiddleX + Box.AxisX * midA - Box.AxisZ * midB,
                MiddleZ = Box.MiddleZ + Box.AxisZ * midA + Box.AxisX * midB,
                HalfA = (maxA - minA) / 2,
                HalfB = (maxB - minB) / 2,
                Bottom = Math.Min(Box.Bottom, other.Box.Bottom),
                Top = Math.Max(Box.Top, other.Box.Top),
            };
            var drawnTop = (IsPainted, other.IsPainted) switch
            {
                (true, false) => DrawnTop,
                (false, true) => other.DrawnTop,
                _ => Math.Max(DrawnTop, other.DrawnTop),
            };

            return new Group(box, drawnTop, IsPainted || other.IsPainted, IsRailing && other.IsRailing);
        }
    }
}
