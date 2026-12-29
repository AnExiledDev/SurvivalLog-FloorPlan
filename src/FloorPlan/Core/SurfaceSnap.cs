using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// A flat rectangle on a surface. On a wall u runs along it and v is the height; on the floor u is x and v is z.
/// </summary>
public readonly record struct SnapRect(double MinU, double MinV, double MaxU, double MaxV)
{
    public double Width => MaxU - MinU;

    public double Height => MaxV - MinV;

    public static SnapRect Centered(double u, double v, double width, double height) =>
        new(u - width / 2, v - height / 2, u + width / 2, v + height / 2);

    public SnapRect Moved(double du, double dv) => new(MinU + du, MinV + dv, MaxU + du, MaxV + dv);

    public double Lo(int axis) => axis == 0 ? MinU : MinV;

    public double Hi(int axis) => axis == 0 ? MaxU : MaxV;

    /// <summary>How far apart two rectangles are, 0 when they touch or overlap.</summary>
    public double DistanceTo(SnapRect other)
    {
        var du = Math.Max(0, Math.Max(other.MinU - MaxU, MinU - other.MaxU));
        var dv = Math.Max(0, Math.Max(other.MinV - MaxV, MinV - other.MaxV));

        return Math.Sqrt(du * du + dv * dv);
    }

    /// <summary>How far the two reach into each other along that axis; more than 0 when they overlap on it.</summary>
    public double OverlapOn(int axis, SnapRect other) => Math.Min(Hi(axis), other.Hi(axis)) - Math.Max(Lo(axis), other.Lo(axis));
}

public enum SnapKind
{
    /// <summary>Another piece or spot: edges, middles and sides line up with it. Side by side they touch on a wall and keep a tiny gap on the floor.</summary>
    Piece,

    /// <summary>A door or window: lined up with like a piece, and never covered.</summary>
    Opening,

    /// <summary>A wall seen from the floor: a piece goes flush against either side of it.</summary>
    Solid,

    /// <summary>The surface's own edges, such as a wall's ends, bottom and top: a piece lines up with them from inside.</summary>
    Bounds,
}

public readonly record struct SnapTarget(SnapRect Rect, SnapKind Kind);

/// <summary>
/// How near an edge has to come to catch, and how far it may then go before it lets go, in meters. Holding further than
/// catching stops a piece from flicking on and off a line when the mouse rests near the edge of the catch.
/// </summary>
public readonly record struct SnapSettings(double Catch, double Hold)
{
    public static readonly SnapSettings Default = new(0.12, 0.18);
}

/// <summary>
/// A line one axis is held to: where the line is, and which point of the piece sits on it, as a distance from the
/// piece's low edge.
/// </summary>
public readonly record struct AxisHold(bool IsOn, double Line, double Edge);

/// <summary>
/// What the snapper is holding on to. Pass the one a snap gave back into the next, every frame of a drag; start a drag,
/// and turn snapping back on, with <see cref="None"/>.
/// </summary>
public readonly record struct SnapHold(AxisHold U, AxisHold V)
{
    public static readonly SnapHold None = default;
}

/// <summary>What one axis lined up with: the line on that axis, and the neighbor that gave it, for drawing a guide.</summary>
public readonly record struct SnapMatch(double Line, SnapTarget With);

/// <summary>
/// A snap's result: where the piece goes, what each axis lined up with (null for none), whether it would cover a door or
/// window, and the hold to pass in next time.
/// </summary>
public readonly record struct SnapResult(SnapRect Rect, SnapMatch? U, SnapMatch? V, bool CoversOpening, SnapHold Hold);

/// <summary>Something that hands out snap targets by number. A struct, so a call through it makes nothing new.</summary>
internal interface ISnapTargets
{
    int Count { get; }

    SnapTarget this[int index] { get; }
}

/// <summary>
/// One snapper for every surface. Each axis snaps on its own to the nearest match within the catch distance. Along u:
/// left to left, right to right, side by side and middle to middle. Along v the same on the floor; on a wall (upright)
/// top to top, bottom to bottom, bottom on a neighbor's top and middle to middle, since nothing sits under another
/// piece's bottom on a wall. Run it on the raw place under the mouse each frame, with the hold it last gave back.
/// </summary>
public static class SurfaceSnap
{
    /// <summary>Only neighbors this close are lined up with edge to edge or middle to middle.</summary>
    public const double Near = 3.0;

    /// <summary>A wall must face a piece along at least this much to take it flush.</summary>
    public const double MinFacing = 0.2;

    public static SnapResult Snap(SnapRect raw, IReadOnlyList<SnapTarget> targets, SnapSettings settings, SnapHold hold, bool upright) =>
        Snap(raw, new ListTargets(targets), settings, hold, upright, true, true, 0);

    internal static SnapResult Snap<T>(SnapRect raw, T targets, SnapSettings settings, SnapHold hold, bool upright, bool snapU, bool snapV, double gap)
        where T : struct, ISnapTargets
    {
        var catchReach = Math.Max(0, settings.Catch);
        var holdReach = Math.Max(catchReach, settings.Hold);
        var u = new AxisPick(raw.MinU, catchReach, holdReach, hold.U);
        var v = new AxisPick(raw.MinV, catchReach, holdReach, hold.V);

        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];

            if (snapU) Offer(ref u, raw, 0, target, false, gap);
            if (snapV) Offer(ref v, raw, 1, target, upright, gap);
        }

        var rect = raw.Moved(u.Shift, v.Shift);

        return new SnapResult(rect, u.Match, v.Match, Covers(rect, targets), new SnapHold(u.Hold, v.Hold));
    }

    /// <summary>Every line this target offers the piece along one axis.</summary>
    private static void Offer(ref AxisPick pick, SnapRect raw, int axis, SnapTarget target, bool upright, double gap)
    {
        var other = target.Rect;
        var size = raw.Hi(axis) - raw.Lo(axis);
        var lo = other.Lo(axis);
        var hi = other.Hi(axis);
        var across = raw.OverlapOn(1 - axis, other);

        switch (target.Kind)
        {
            case SnapKind.Bounds:
                pick.Offer(lo, 0, target);
                pick.Offer(hi, size, target);

                return;
            case SnapKind.Solid:
                if (across < MinFacing) return;

                pick.Offer(hi, 0, target);
                pick.Offer(lo, size, target);

                return;
        }

        if (raw.DistanceTo(other) > Near) return;

        pick.Offer(lo, 0, target);
        pick.Offer(hi, size, target);
        pick.Offer((lo + hi) / 2, size / 2, target);

        if (across <= Align.Tolerance) return;

        pick.Offer(hi + gap, 0, target);

        if (!upright) pick.Offer(lo - gap, size, target);
    }

    private static bool Covers<T>(SnapRect rect, T targets)
        where T : struct, ISnapTargets
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];

            if (target.Kind != SnapKind.Opening) continue;
            if (rect.OverlapOn(0, target.Rect) > Align.Tolerance && rect.OverlapOn(1, target.Rect) > Align.Tolerance) return true;
        }

        return false;
    }

    /// <summary>
    /// The best line for one axis so far. The line held last time wins while it is within the hold distance, even when a
    /// new one is nearer; otherwise the nearest within the catch distance does.
    /// </summary>
    private struct AxisPick
    {
        private readonly double _lo;
        private readonly double _catch;
        private readonly double _hold;
        private readonly AxisHold _held;
        private SnapMatch? _nearest;
        private double _nearestShift;
        private double _nearestEdge;
        private SnapMatch? _kept;
        private double _keptShift;

        public AxisPick(double lo, double catchReach, double holdReach, AxisHold held)
        {
            _lo = lo;
            _catch = catchReach;
            _hold = holdReach;
            _held = held;
            _nearest = null;
            _nearestShift = 0;
            _nearestEdge = 0;
            _kept = null;
            _keptShift = 0;
        }

        public double Shift => _kept != null ? _keptShift : _nearest != null ? _nearestShift : 0;

        public SnapMatch? Match => _kept ?? _nearest;

        public AxisHold Hold => _kept != null
            ? _held
            : _nearest is { } nearest ? new AxisHold(true, nearest.Line, _nearestEdge) : default;

        /// <summary>A line, and the point of the piece (from its low edge) that would sit on it.</summary>
        public void Offer(double line, double edge, SnapTarget with)
        {
            var shift = line - (_lo + edge);
            var distance = Math.Abs(shift);

            if (_kept == null && _held.IsOn && IsSame(line, _held.Line) && IsSame(edge, _held.Edge) && distance <= _hold)
            {
                _kept = new SnapMatch(line, with);
                _keptShift = shift;
            }

            if (distance > _catch || (_nearest != null && distance >= Math.Abs(_nearestShift))) return;

            _nearest = new SnapMatch(line, with);
            _nearestShift = shift;
            _nearestEdge = edge;
        }

        private static bool IsSame(double a, double b) => Math.Abs(a - b) < 1e-6;
    }

    private readonly struct ListTargets : ISnapTargets
    {
        private readonly IReadOnlyList<SnapTarget> _list;

        public ListTargets(IReadOnlyList<SnapTarget> list) => _list = list;

        public int Count => _list.Count;

        public SnapTarget this[int index] => _list[index];
    }
}
