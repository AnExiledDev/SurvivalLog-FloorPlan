using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>A point in the game's world coordinates, in meters.</summary>
public readonly record struct Point3(double X, double Y, double Z)
{
    /// <summary>The flat distance between two points, ignoring height.</summary>
    public double FlatDistanceTo(Point3 other)
    {
        var dx = X - other.X;
        var dz = Z - other.Z;

        return Math.Sqrt(dx * dx + dz * dz);
    }
}

/// <summary>Where one path query ended: at the point asked for, or as close to it as the character can get.</summary>
public readonly record struct PathEnd(bool Complete, Point3 End);

/// <summary>
/// The questions the check asks the game's pathfinder, for the character's walkable floor. The home as it stands and the
/// draft each answer them.
/// </summary>
public interface IPathfinder
{
    /// <summary>The walkable floor closest to a point, within that many meters, or null when there is none.</summary>
    Point3? Sample(Point3 near, double radius);

    /// <summary>
    /// One path from one point on the walkable floor to another. Complete when it gets there; otherwise its end is the
    /// last point the character can reach on the way. Null when no path can start at all.
    /// </summary>
    PathEnd? Walk(Point3 from, Point3 to);
}

/// <summary>
/// A box that may be turned about the vertical axis by <see cref="Ry"/> degrees, the way a spot turns. X, Y and Z are
/// its middle; the half sizes run along its own axes before it is turned.
/// </summary>
public readonly record struct TurnedBox(double X, double Y, double Z, double HalfX, double HalfY, double HalfZ, double Ry)
{
    /// <summary>A line passing this close to a side still counts as passing outside, so boxes that only touch don't block.</summary>
    private const double Touch = 0.001;

    public double Bottom => Y - HalfY;

    public double Top => Y + HalfY;

    /// <summary>A spot's box with the spot at that pose, from the given height up.</summary>
    public static TurnedBox Of(Footprint footprint, Pose pose, double bottom, double height)
    {
        var (x, z) = Footprint.ToWorld(pose, (footprint.MinX + footprint.MaxX) / 2, (footprint.MinZ + footprint.MaxZ) / 2);

        return new TurnedBox(x, bottom + height / 2, z, (footprint.MaxX - footprint.MinX) / 2, height / 2, (footprint.MaxZ - footprint.MinZ) / 2, pose.Ry);
    }

    /// <summary>A box that is not turned, over a flat rectangle, from one height to another.</summary>
    public static TurnedBox Of(FloorRect rect, double bottom, double top) =>
        new((rect.MinX + rect.MaxX) / 2, (bottom + top) / 2, (rect.MinZ + rect.MaxZ) / 2, (rect.MaxX - rect.MinX) / 2, (top - bottom) / 2, (rect.MaxZ - rect.MinZ) / 2, 0);

    /// <summary>How far a point is from the box on the floor, ignoring height; 0 inside it.</summary>
    public double FlatDistance(double x, double z)
    {
        var (lx, lz) = ToLocal(x, z);
        var ex = Math.Max(Math.Abs(lx) - HalfX, 0);
        var ez = Math.Max(Math.Abs(lz) - HalfZ, 0);

        return Math.Sqrt(ex * ex + ez * ez);
    }

    /// <summary>The point of the box closest to a point on the floor, ignoring height.</summary>
    public (double X, double Z) Closest(double x, double z)
    {
        var (lx, lz) = ToLocal(x, z);

        return ToWorld(Math.Clamp(lx, -HalfX, HalfX), Math.Clamp(lz, -HalfZ, HalfZ));
    }

    /// <summary>Where a line from the middle of the box in that direction on the floor leaves the box.</summary>
    public (double X, double Z) Edge(double directionX, double directionZ)
    {
        var (cos, sin) = Turn();
        var lx = directionX * cos - directionZ * sin;
        var lz = directionX * sin + directionZ * cos;
        var tx = Math.Abs(lx) > 1e-12 ? HalfX / Math.Abs(lx) : double.MaxValue;
        var tz = Math.Abs(lz) > 1e-12 ? HalfZ / Math.Abs(lz) : double.MaxValue;
        var t = Math.Min(tx, tz);

        return ToWorld(lx * t, lz * t);
    }

    /// <summary>
    /// Whether a flat line at that height passes through the box. A line that only runs along a side or ends on it
    /// does not.
    /// </summary>
    public bool Crosses(double fromX, double fromZ, double toX, double toZ, double height)
    {
        if (height < Bottom || height > Top) return false;

        var (ax, az) = ToLocal(fromX, fromZ);
        var (bx, bz) = ToLocal(toX, toZ);
        var low = 0.0;
        var high = 1.0;

        return Clip(ax, bx - ax, HalfX - Touch, ref low, ref high) && Clip(az, bz - az, HalfZ - Touch, ref low, ref high) && low < high;
    }

    public TurnedBox Moved(double dx, double dy, double dz) => this with { X = X + dx, Y = Y + dy, Z = Z + dz };

    /// <summary>The four corners of the box on the floor, in order round it.</summary>
    public (double X, double Z)[] Corners() =>
        new[] { ToWorld(-HalfX, -HalfZ), ToWorld(-HalfX, HalfZ), ToWorld(HalfX, HalfZ), ToWorld(HalfX, -HalfZ) };

    /// <summary>Keeps the part of the line from start + low * step to start + high * step that is within half of 0.</summary>
    private static bool Clip(double start, double step, double half, ref double low, ref double high)
    {
        if (half <= 0) return false;

        if (Math.Abs(step) < 1e-12) return Math.Abs(start) < half;

        var t1 = (-half - start) / step;
        var t2 = (half - start) / step;

        if (t1 > t2) (t1, t2) = (t2, t1);

        low = Math.Max(low, t1);
        high = Math.Min(high, t2);

        return low < high;
    }

    private (double Cos, double Sin) Turn()
    {
        var angle = Ry * Math.PI / 180.0;

        return (Math.Cos(angle), Math.Sin(angle));
    }

    // The same turn as Footprint.ToWorld, and its reverse.
    private (double X, double Z) ToLocal(double x, double z)
    {
        var (cos, sin) = Turn();
        var dx = x - X;
        var dz = z - Z;

        return (dx * cos - dz * sin, dx * sin + dz * cos);
    }

    private (double X, double Z) ToWorld(double x, double z)
    {
        var (cos, sin) = Turn();

        return (X + x * cos + z * sin, Z - x * sin + z * cos);
    }
}

/// <summary>
/// One spot of the draft on the floor being checked.
/// </summary>
/// <param name="Spot">The spot's name.</param>
/// <param name="Type">Its slot type (<see cref="SlotTypes"/>).</param>
/// <param name="Pose">Where the draft has it.</param>
/// <param name="GamePose">Where its furniture stands in the game, or null when none does.</param>
/// <param name="Body">The box of the piece it is made for, where the draft has it, at its own height.</param>
/// <param name="StandPoint">Where a character stands to use a wall piece, moved with the spot, or null when it has none.</param>
/// <param name="Filled">Whether furniture stands on the spot in the game now.</param>
public sealed record PathPiece(string Spot, int Type, Pose Pose, Pose? GamePose, TurnedBox Body, Point3? StandPoint, bool Filled)
{
    /// <summary>
    /// What the piece is placed on. Null for one of the game's spots, which go by their type: wall and window spots are
    /// on a wall, the rest on the floor.
    /// </summary>
    public Surface? Surface { get; init; }
}

/// <summary>A door or the end of a stairs: where a character comes onto the floor.</summary>
public sealed record PathAnchor(string Name, Point3 Point);

/// <summary>Something that stands in the way of a character, and the spot its furniture belongs to, if any.</summary>
public readonly record struct PathBlocker(string? Spot, TurnedBox Box);

/// <summary>
/// One floor of the draft, as the check needs it.
/// </summary>
/// <param name="Map">The floor's map id.</param>
/// <param name="FloorY">The height of the floor.</param>
/// <param name="Area">The part of the floor whose walkable floor is drawn.</param>
/// <param name="Pieces">The floor's spots, as the draft has them.</param>
/// <param name="Anchors">The floor's doors and stairs.</param>
public sealed record PathFloor(int Map, double FloorY, FloorRect Area, IReadOnlyList<PathPiece> Pieces, IReadOnlyList<PathAnchor> Anchors)
{
    public const double DefaultGridStep = 0.5;

    /// <summary>Where furniture stands in the game whose spot the draft takes away. It leaves the floor.</summary>
    public IReadOnlyList<Pose> Gone { get; init; } = Array.Empty<Pose>();

    /// <summary>The home's walls on this floor. A character can't reach anything through them.</summary>
    public IReadOnlyList<TurnedBox> Walls { get; init; } = Array.Empty<TurnedBox>();

    /// <summary>How far apart the points of walkable floor drawn are.</summary>
    public double GridStep { get; init; } = DefaultGridStep;

    /// <summary>Whether two drafts of a floor are the same, so the same check need not run twice.</summary>
    public bool SameAs(PathFloor other) =>
        Map == other.Map && FloorY.Equals(other.FloorY) && Area == other.Area && GridStep.Equals(other.GridStep) && Same(Pieces, other.Pieces) &&
        Same(Anchors, other.Anchors) && Same(Gone, other.Gone) && Same(Walls, other.Walls);

    private static bool Same<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
    {
        if (a.Count != b.Count) return false;

        var equal = EqualityComparer<T>.Default;

        for (var i = 0; i < a.Count; i++)
        {
            if (!equal.Equals(a[i], b[i])) return false;
        }

        return true;
    }
}

/// <summary>
/// What a check found. When it is not available, nothing else in it means anything: the floor is not known to be clear.
/// </summary>
/// <param name="Available">Whether the check ran.</param>
/// <param name="Reason">Why it did not, for the log.</param>
/// <param name="Unusable">The spots nobody can walk up to.</param>
/// <param name="CutOffAnchors">The doors and stairs the draft cuts off from the others.</param>
/// <param name="Joined">Points of walkable floor a character can reach from a door or stairs.</param>
/// <param name="CutOff">Points of walkable floor the draft cuts off from every door and stairs.</param>
public sealed record PathReport(bool Available, string? Reason, IReadOnlyList<string> Unusable, IReadOnlyList<string> CutOffAnchors, IReadOnlyList<Point3> Joined, IReadOnlyList<Point3> CutOff)
{
    public static PathReport NotAvailable(string reason) => new(false, reason, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<Point3>(), Array.Empty<Point3>());
}

public enum PathSettle
{
    Waiting,
    Ready,
    Failed,
}

/// <summary>
/// A private copy of the home's walkable floor where the draft's pieces stand. The game's characters never use it.
/// </summary>
public interface IPathCopy
{
    /// <summary>The home as it stood when the copy was made, before the draft moved anything.</summary>
    IPathfinder Game { get; }

    /// <summary>The copy, with the pieces where the draft has them.</summary>
    IPathfinder Draft { get; }

    /// <summary>What stands on the floor in the copy, where the draft has it. Valid once <see cref="Settle"/> says ready.</summary>
    IReadOnlyList<PathBlocker> Blockers { get; }

    /// <summary>False once the home it was copied from is gone.</summary>
    bool IsAlive { get; }

    /// <summary>Puts the pieces where this draft has them.</summary>
    void Apply(PathFloor floor);

    /// <summary>Called once a frame after <see cref="Apply"/> until the copy is ready to ask, or it fails.</summary>
    PathSettle Settle();

    /// <summary>Removes the copy and everything put in it. Safe to call more than once.</summary>
    void Close();
}
