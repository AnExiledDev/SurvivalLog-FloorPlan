using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>Something a spot lines up against or stops at: another spot's box, or a wall of the home.</summary>
public readonly record struct Block(FloorRect Area, bool IsWall);

/// <summary>A line drawn on the floor while a spot is placed, along the edge or wall it lined up with.</summary>
public readonly record struct GuideLine(double X1, double Z1, double X2, double Z2);

/// <summary>A pose after snapping, with the lines that show what it lined up with.</summary>
public sealed record Snapped(Pose Pose, IReadOnlyList<GuideLine> Guides);

/// <summary>One way along a world axis: Axis 0 is x, 1 is z; Sign is 1 or -1.</summary>
public readonly record struct AxisWay(int Axis, int Sign);

/// <summary>
/// What a floor snap holds on to during a drag: the way to the wall it went flush with and that wall's face (as
/// <see cref="Align.Snap(Pose, Footprint, bool, IReadOnlyList{Block}, SnapSettings, FloorHold)"/> measures it), and the
/// edges it lined up with. Start a drag with <see cref="None"/>.
/// </summary>
public readonly record struct FloorHold(AxisWay? Wall, double WallFace, SnapHold Edges)
{
    public static readonly FloorHold None = default;
}

/// <summary>A floor snap's result: the pose, a line for the wall and for each axis it lined up on (null for none), and the hold.</summary>
public readonly record struct FloorSnap(Pose Pose, GuideLine? WallGuide, GuideLine? GuideX, GuideLine? GuideZ, FloorHold Hold);

/// <summary>
/// The editor's lining-up tools, on spot boxes and walls as flat rectangles on the floor. A spot's back is its own +z
/// side: the game's spots stand with that side against a wall and are used from the other side. Next to a wall a
/// spot goes flush; next to another spot it keeps a tiny gap, so two boxes never share an edge.
/// </summary>
public static class Align
{
    /// <summary>The tiny gap left between two spots that are put side by side, in meters.</summary>
    public const double SpotGap = 0.02;

    public const double Tolerance = 0.001;

    /// <summary>How far ahead a slide looks for something to stop at.</summary>
    public const double SlideReach = 30;

    /// <summary>A wall this close to a box being placed takes the box flush against it, back first.</summary>
    public const double WallReach = 0.5;

    /// <summary>An edge of a spot nearby this close to the box's own lines the box up with it.</summary>
    public const double EdgeReach = 0.25;

    /// <summary>Only spots this close to the box being placed are lined up with.</summary>
    public const double NearSpots = 3.0;

    /// <summary>A wall counts as beside a box when they face each other along at least this much.</summary>
    public const double MinFacing = 0.2;

    /// <summary>How far a guide line reaches past the box along a wall.</summary>
    private const double GuideOverhang = 0.3;

    /// <summary>The world axis and way a camera-relative direction is, or null for up and down.</summary>
    public static AxisWay? Way(NudgeDirection direction, double cameraForwardX, double cameraForwardZ)
    {
        if (direction is NudgeDirection.Up or NudgeDirection.Down) return null;

        var (dx, _, dz) = Nudge.Delta(direction, Nudge.Distances.Length - 1, cameraForwardX, cameraForwardZ);

        return dx != 0 ? new AxisWay(0, Math.Sign(dx)) : new AxisWay(1, Math.Sign(dz));
    }

    /// <summary>
    /// How far the box moves that way to touch the nearest block ahead that faces it: flush with a wall, a tiny gap short
    /// of a spot. 0 when it already touches; null when nothing is ahead within reach.
    /// </summary>
    public static double? Slide(FloorRect box, AxisWay way, IEnumerable<Block> blocks)
    {
        var front = Front(box, way);
        var across = (Lo(box, 1 - way.Axis), Hi(box, 1 - way.Axis));
        double? best = null;

        foreach (var block in blocks)
        {
            if (Overlap(across, (Lo(block.Area, 1 - way.Axis), Hi(block.Area, 1 - way.Axis))) <= Tolerance) continue;

            var gap = Back(block.Area, way) - front;

            // A block the box already reaches into is no stop: the slide goes past it to the next.
            if (gap < -Tolerance || gap > SlideReach) continue;

            var move = gap - (block.IsWall ? 0 : SpotGap);

            if (best is not { } known || move < known) best = move;
        }

        return best is { } found ? Math.Max(0, found) : null;
    }

    /// <summary>The pose moved by that far along that way.</summary>
    public static Pose Moved(Pose pose, AxisWay way, double distance) =>
        way.Axis == 0 ? pose.Moved(way.Sign * distance, 0, 0) : pose.Moved(0, 0, way.Sign * distance);

    /// <summary>A copy of the spot right beside it that way, a tiny gap apart, turned the same.</summary>
    public static Pose Beside(Pose pose, Footprint footprint, AxisWay way)
    {
        var box = footprint.Around(pose);

        return Moved(pose, way, Hi(box, way.Axis) - Lo(box, way.Axis) + SpotGap);
    }

    /// <summary>A copy of the spot in front of it, turned the same, its back walkGap away from the spot's front.</summary>
    public static Pose InFront(Pose pose, Footprint footprint, double walkGap)
    {
        var (x, z) = Footprint.ToWorld(pose, 0, -(footprint.MaxZ - footprint.MinZ + Math.Max(0, walkGap)));

        return pose.At(x, pose.Y, z);
    }

    /// <summary>The turn that puts a spot's back toward a wall lying that way from it.</summary>
    public static double BackToward(AxisWay way) => way.Axis == 0 ? (way.Sign > 0 ? 90 : 270) : (way.Sign > 0 ? 0 : 180);

    /// <summary>
    /// The moving spot turned like the reference and lined up with it, height kept. Side by side (more apart across the
    /// reference than along its depth) their backs go on one line; one in front of the other, their left or right sides
    /// do, whichever is the smaller move.
    /// </summary>
    public static Pose AlignTo(Pose moving, Footprint movingBox, Pose reference, Footprint referenceBox)
    {
        var (lx, lz) = ToLocal(reference, moving.X, moving.Z);

        if (Math.Abs(lx) >= Math.Abs(lz))
        {
            lz = referenceBox.MaxZ - movingBox.MaxZ;
        }
        else
        {
            var left = referenceBox.MinX - movingBox.MinX;
            var right = referenceBox.MaxX - movingBox.MaxX;

            lx = Math.Abs(left - lx) <= Math.Abs(right - lx) ? left : right;
        }

        var (x, z) = Footprint.ToWorld(reference, lx, lz);

        return moving with { X = x, Z = z, Ry = reference.Ry };
    }

    /// <summary>Where a world point is along a spot's own x and z.</summary>
    public static (double X, double Z) ToLocal(Pose pose, double x, double z)
    {
        var angle = pose.Ry * Math.PI / 180.0;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var dx = x - pose.X;
        var dz = z - pose.Z;

        return (dx * cos - dz * sin, dx * sin + dz * cos);
    }

    /// <summary>
    /// Where a spot being placed lands. Near a wall (when it may face one) it turns its back to the nearest wall and goes
    /// flush with it; then each axis the wall left free lines up with a nearby wall, a spot's edge, or a spot's side a
    /// tiny gap away, whichever is nearest within reach.
    /// </summary>
    public static Snapped Snap(Pose raw, Footprint footprint, bool canFaceWall, IReadOnlyList<Block> blocks)
    {
        var guides = new List<GuideLine>();
        var pose = raw;
        int? lockedAxis = null;

        if (canFaceWall && NearestWall(raw, footprint, blocks) is { } wall)
        {
            pose = Moved(raw with { Ry = BackToward(wall.Way) }, wall.Way, wall.Gap);
            lockedAxis = wall.Way.Axis;
            guides.Add(WallGuide(footprint.Around(pose), wall.Way, wall.Face));
        }

        for (var axis = 0; axis < 2; axis++)
        {
            if (axis == lockedAxis) continue;
            if (NearestEdge(footprint.Around(pose), axis, blocks) is not { } edge) continue;

            pose = Moved(pose, new AxisWay(axis, 1), edge.Shift);
            guides.Add(edge.Guide);
        }

        return new Snapped(pose, guides);
    }

    private readonly record struct WallHit(AxisWay Way, double Gap, double Face);

    private readonly record struct EdgeHit(double Shift, GuideLine Guide);

    /// <summary>
    /// Where a spot being placed lands, as <see cref="Snap(Pose, Footprint, bool, IReadOnlyList{Block})"/> does, with
    /// catch and hold. The wall it went flush with is kept until it is out of reach by more than the hold adds to the
    /// catch, so a spot near a corner does not flip between two walls. The axes the wall leaves free line up through
    /// <see cref="SurfaceSnap"/>. Pass the hold it gives back into the next call of the same drag.
    /// </summary>
    public static FloorSnap Snap(Pose raw, Footprint footprint, bool canFaceWall, IReadOnlyList<Block> blocks, SnapSettings settings, FloorHold hold)
    {
        var pose = raw;
        WallHit? wall = null;
        GuideLine? wallGuide = null;

        if (canFaceWall)
        {
            var keepReach = WallReach + Math.Max(0, settings.Hold - settings.Catch);

            wall = hold.Wall is { } heldWay ? NearestWall(raw, footprint, blocks, heldWay, hold.WallFace, keepReach) : null;
            wall ??= NearestWall(raw, footprint, blocks);
        }

        if (wall is { } found)
        {
            pose = Moved(raw with { Ry = BackToward(found.Way) }, found.Way, found.Gap);
            wallGuide = WallGuide(footprint.Around(pose), found.Way, found.Face);
        }

        var box = footprint.Around(pose);
        var rect = new SnapRect(box.MinX, box.MinZ, box.MaxX, box.MaxZ);
        var lockedAxis = wall?.Way.Axis;
        var edges = SurfaceSnap.Snap(rect, new BlockTargets(blocks), settings, hold.Edges, false, lockedAxis != 0, lockedAxis != 1, SpotGap);

        pose = pose.Moved(edges.Rect.MinU - rect.MinU, 0, edges.Rect.MinV - rect.MinV);

        return new FloorSnap(
            pose,
            wallGuide,
            edges.U is { } alongX ? EdgeGuide(0, alongX, edges.Rect) : null,
            edges.V is { } alongZ ? EdgeGuide(1, alongZ, edges.Rect) : null,
            new FloorHold(wall?.Way, wall?.Face ?? 0, edges.Hold));
    }

    /// <summary>
    /// The floor a spot or piece covers at that pose, tilt included. A piece made for a wall and hung from the ceiling
    /// lies on its back, so its outline is its height, not its depth.
    /// </summary>
    public static FloorRect Outline(Pose pose, PieceSize size) => size.Tilted(pose.Rx, pose.Rz).Footprint.Around(pose);

    /// <summary>The line along a spot edge or wall a free axis lined up with, from the piece across to what it met.</summary>
    private static GuideLine EdgeGuide(int axis, SnapMatch match, SnapRect piece)
    {
        var other = match.With.Rect;
        var from = Math.Min(piece.Lo(1 - axis), other.Lo(1 - axis));
        var to = Math.Max(piece.Hi(1 - axis), other.Hi(1 - axis));

        // A wall runs on past the piece: the line shows only the stretch beside it, as the wall line does.
        if (match.With.Kind == SnapKind.Solid)
        {
            from = piece.Lo(1 - axis) - GuideOverhang;
            to = piece.Hi(1 - axis) + GuideOverhang;
        }

        return axis == 0 ? new GuideLine(match.Line, from, match.Line, to) : new GuideLine(from, match.Line, to, match.Line);
    }

    /// <summary>The nearest wall face within reach of the box turned back to it, on a side of the spot's point.</summary>
    private static WallHit? NearestWall(Pose raw, Footprint footprint, IReadOnlyList<Block> blocks) =>
        NearestWall(raw, footprint, blocks, null, 0, WallReach);

    /// <summary>
    /// The nearest wall face within that reach, looking only at the one way and face given when there is a way: that is
    /// the wall a drag is held to.
    /// </summary>
    private static WallHit? NearestWall(Pose raw, Footprint footprint, IReadOnlyList<Block> blocks, AxisWay? onlyWay, double onlyFace, double reach)
    {
        WallHit? best = null;

        foreach (var way in Ways)
        {
            if (onlyWay is { } only && only != way) continue;

            var box = footprint.Around(raw with { Ry = BackToward(way) });
            var point = way.Sign * (way.Axis == 0 ? raw.X : raw.Z);
            var across = (Lo(box, 1 - way.Axis), Hi(box, 1 - way.Axis));

            foreach (var block in blocks)
            {
                if (!block.IsWall) continue;
                if (Overlap(across, (Lo(block.Area, 1 - way.Axis), Hi(block.Area, 1 - way.Axis))) < MinFacing) continue;

                var face = Back(block.Area, way);

                if (face < point) continue;

                var gap = face - Front(box, way);

                if (onlyWay != null && Math.Abs(face * way.Sign - onlyFace) > Tolerance) continue;
                if (Math.Abs(gap) > reach || (best is { } known && Math.Abs(known.Gap) <= Math.Abs(gap))) continue;

                best = new WallHit(way, gap, face * way.Sign);
            }
        }

        return best;
    }

    private static readonly AxisWay[] Ways = { new(0, 1), new(0, -1), new(1, 1), new(1, -1) };

    /// <summary>The blocks as snap targets, made as they are read: walls are solid, spots are pieces.</summary>
    private readonly struct BlockTargets : ISnapTargets
    {
        private readonly IReadOnlyList<Block> _blocks;

        public BlockTargets(IReadOnlyList<Block> blocks) => _blocks = blocks;

        public int Count => _blocks.Count;

        public SnapTarget this[int index]
        {
            get
            {
                var block = _blocks[index];
                var area = block.Area;

                return new SnapTarget(new SnapRect(area.MinX, area.MinZ, area.MaxX, area.MaxZ), block.IsWall ? SnapKind.Solid : SnapKind.Piece);
            }
        }
    }

    /// <summary>The smallest shift along that axis that lines the box up with a wall or a nearby spot, within reach.</summary>
    private static EdgeHit? NearestEdge(FloorRect box, int axis, IReadOnlyList<Block> blocks)
    {
        EdgeHit? best = null;
        var lo = Lo(box, axis);
        var hi = Hi(box, axis);
        var across = (Lo(box, 1 - axis), Hi(box, 1 - axis));

        void Offer(double shift, double at, double from, double to)
        {
            if (Math.Abs(shift) > EdgeReach || (best is { } known && Math.Abs(known.Shift) <= Math.Abs(shift))) return;

            best = new EdgeHit(shift, axis == 0 ? new GuideLine(at, from, at, to) : new GuideLine(from, at, to, at));
        }

        foreach (var block in blocks)
        {
            var otherLo = Lo(block.Area, axis);
            var otherHi = Hi(block.Area, axis);
            var otherAcross = (Lo(block.Area, 1 - axis), Hi(block.Area, 1 - axis));
            var facing = Overlap(across, otherAcross);

            if (block.IsWall)
            {
                if (facing < MinFacing) continue;

                // The face of the wall on the box's side: the box goes flush with it from where it is.
                var mid = (lo + hi) / 2;
                var face = otherLo >= mid ? otherLo : otherHi <= mid ? otherHi : double.NaN;

                if (double.IsNaN(face)) continue;

                var shift = face == otherLo ? face - hi : face - lo;

                Offer(shift, face, across.Item1 - GuideOverhang, across.Item2 + GuideOverhang);

                continue;
            }

            if (Distance(box, block.Area) > NearSpots) continue;

            var from = Math.Min(across.Item1, otherAcross.Item1);
            var to = Math.Max(across.Item2, otherAcross.Item2);

            Offer(otherLo - lo, otherLo, from, to);
            Offer(otherHi - hi, otherHi, from, to);

            if (facing > Tolerance)
            {
                Offer(otherHi + SpotGap - lo, otherHi + SpotGap, from, to);
                Offer(otherLo - SpotGap - hi, otherLo - SpotGap, from, to);
            }
        }

        return best;
    }

    private static GuideLine WallGuide(FloorRect box, AxisWay way, double face)
    {
        var from = Lo(box, 1 - way.Axis) - GuideOverhang;
        var to = Hi(box, 1 - way.Axis) + GuideOverhang;

        return way.Axis == 0 ? new GuideLine(face, from, face, to) : new GuideLine(from, face, to, face);
    }

    /// <summary>How far apart two rectangles are, 0 when they touch or overlap.</summary>
    public static double Distance(FloorRect a, FloorRect b)
    {
        var dx = Math.Max(0, Math.Max(b.MinX - a.MaxX, a.MinX - b.MaxX));
        var dz = Math.Max(0, Math.Max(b.MinZ - a.MaxZ, a.MinZ - b.MaxZ));

        return Math.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>How far two rectangles reach into each other along each axis, both positive when they overlap.</summary>
    public static (double X, double Z) Overlaps(FloorRect a, FloorRect b) =>
        (Math.Min(a.MaxX, b.MaxX) - Math.Max(a.MinX, b.MinX), Math.Min(a.MaxZ, b.MaxZ) - Math.Max(a.MinZ, b.MinZ));

    public static double Lo(FloorRect r, int axis) => axis == 0 ? r.MinX : r.MinZ;

    public static double Hi(FloorRect r, int axis) => axis == 0 ? r.MaxX : r.MaxZ;

    /// <summary>The box's side facing that way, measured along it (so larger is further that way).</summary>
    private static double Front(FloorRect r, AxisWay way) => way.Sign > 0 ? Hi(r, way.Axis) : -Lo(r, way.Axis);

    /// <summary>The block's side facing back against that way, measured along it.</summary>
    private static double Back(FloorRect r, AxisWay way) => way.Sign > 0 ? Lo(r, way.Axis) : -Hi(r, way.Axis);

    private static double Overlap((double From, double To) a, (double From, double To) b) => Math.Min(a.To, b.To) - Math.Max(a.From, b.From);
}
