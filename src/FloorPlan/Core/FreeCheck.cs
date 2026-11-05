using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>A point on the floor at a height, in world meters.</summary>
public readonly record struct FloorSpot(double X, double Y, double Z);

/// <summary>A turned rectangle on the floor: its four corners in order around it, in world x and z.</summary>
public readonly record struct FloorQuad((double X, double Z) A, (double X, double Z) B, (double X, double Z) C, (double X, double Z) D)
{
    /// <summary>The floor a box of that footprint covers with its spot at that pose.</summary>
    public static FloorQuad Of(Footprint f, Pose pose) => new(
        Footprint.ToWorld(pose, f.MinX, f.MinZ),
        Footprint.ToWorld(pose, f.MaxX, f.MinZ),
        Footprint.ToWorld(pose, f.MaxX, f.MaxZ),
        Footprint.ToWorld(pose, f.MinX, f.MaxZ));

    /// <summary>A square half meters each way from (x, z), turned ry degrees.</summary>
    public static FloorQuad Square(double x, double z, double half, double ry) => Of(new Footprint(-half, -half, half, half), new Pose(x, 0, z, 0, ry, 0));

    public (double X, double Z)[] Corners => new[] { A, B, C, D };

    public FloorRect Bounds
    {
        get
        {
            var corners = Corners;
            var rect = new FloorRect(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

            foreach (var (x, z) in corners) rect = new FloorRect(Math.Min(rect.MinX, x), Math.Min(rect.MinZ, z), Math.Max(rect.MaxX, x), Math.Max(rect.MaxZ, z));

            return rect;
        }
    }

    /// <summary>
    /// Whether the two cover the same floor by more than tolerance meters along every one of their sides. Boxes that
    /// only touch, or reach into each other by a hair from float rounding, do not overlap.
    /// </summary>
    public bool Overlaps(FloorQuad other, double tolerance)
    {
        foreach (var axis in new[] { Axis(A, B), Axis(B, C), Axis(other.A, other.B), Axis(other.B, other.C) })
        {
            if (axis is not { } direction) continue;

            var (minA, maxA) = Project(direction);
            var (minB, maxB) = other.Project(direction);

            if (Math.Min(maxA, maxB) - Math.Max(minA, minB) <= tolerance) return false;
        }

        return true;
    }

    /// <summary>Whether the point is inside by more than margin meters from every side.</summary>
    public bool Contains(double x, double z, double margin)
    {
        foreach (var axis in new[] { Axis(A, B), Axis(B, C) })
        {
            if (axis is not { } direction) continue;

            var (min, max) = Project(direction);
            var at = x * direction.X + z * direction.Z;

            if (at <= min + margin || at >= max - margin) return false;
        }

        return true;
    }

    private (double Min, double Max) Project((double X, double Z) axis)
    {
        var min = double.MaxValue;
        var max = double.MinValue;

        foreach (var (x, z) in Corners)
        {
            var at = x * axis.X + z * axis.Z;

            min = Math.Min(min, at);
            max = Math.Max(max, at);
        }

        return (min, max);
    }

    private static (double X, double Z)? Axis((double X, double Z) from, (double X, double Z) to)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;
        var length = Math.Sqrt(dx * dx + dz * dz);

        return length < 1e-9 ? null : (dx / length, dz / length);
    }
}

/// <summary>What a piece placed freely may not cover. Each kind has its own reason on screen.</summary>
public enum ObstacleKind
{
    /// <summary>A piece of furniture standing there, or one on its way there.</summary>
    Furniture,

    /// <summary>The floor in front of and behind a door, kept clear to walk through.</summary>
    Door,

    /// <summary>A defense's spot.</summary>
    Defense,

    /// <summary>Where packages are put down when they arrive.</summary>
    Unload,
}

/// <summary>Floor a piece placed freely may not cover, at the floor height it stands on.</summary>
public sealed record FreeObstacle(string Name, ObstacleKind Kind, double Y, FloorQuad Area);

/// <summary>Where a character stands to use a piece of furniture already there or on its way.</summary>
public readonly record struct StandPoint(string Name, double X, double Y, double Z);

/// <summary>Everything on a floor of the home that a piece placed freely must keep clear of.</summary>
public sealed record FreeScene(IReadOnlyList<FreeObstacle> Obstacles, IReadOnlyList<StandPoint> Stands)
{
    public static readonly FreeScene Empty = new(Array.Empty<FreeObstacle>(), Array.Empty<StandPoint>());
}

/// <summary>
/// The piece being placed: the spot of its own it is moving off (null for a package), its pose and box, and where a
/// character would stand to use it (null when not known).
/// </summary>
public sealed record FreePiece(string? Self, Pose Pose, Footprint Box, FloorSpot? Stand)
{
    public FloorQuad Area => FloorQuad.Of(Box, Pose);
}

/// <summary>
/// The walkable floor of the home, as the game's characters find their way on it (the NavMesh). Nearest gives the
/// walkable point nearest a point within reach meters, or null; IsClear says whether a character walks straight from one
/// walkable point to the other without a wall between.
/// </summary>
public interface IWalkMesh
{
    FloorSpot? Nearest(double x, double y, double z, double reach);

    bool IsClear(FloorSpot from, FloorSpot to);
}

/// <summary>Why a piece can't go where the player clicked, or None.</summary>
public enum FreeProblem
{
    None,
    Overlap,
    Door,
    Defense,
    Unload,
    CoversStand,
    StandTaken,
    OffFloor,
    Wall,
    StandBlocked,
    Outside,

    /// <summary>The game's spots nearest the click are in a part of the home not open yet.</summary>
    Locked,

    /// <summary>The piece is one the game keeps out of the room clicked.</summary>
    Room,

    /// <summary>Something of the home's own stands there: a prop of the scene, a railing, a cabinet built in.</summary>
    Blocked,
}

/// <summary>
/// Whether a piece can go there, what is in the way (a spot name) when not, and the floor too narrow to walk around it.
/// At is where a character stands that is in question, when that is the problem (CoversStand, StandTaken).
/// </summary>
public sealed record FreeVerdict(FreeProblem Problem, string? With, FloorQuad Area, IReadOnlyList<NarrowGap> Gaps, FloorSpot? At = null)
{
    public bool IsOk => Problem == FreeProblem.None;
}

/// <summary>
/// Whether a piece of furniture placed freely fits where it was put. The game checks nothing of the kind for a spot it
/// did not make itself, and its characters walk through furniture on a NavMesh furniture leaves alone, so these checks
/// are what keep a home usable: no piece in another, the floor in front of doors clear, and the place a character
/// stands to use each piece free of furniture. The walkable floor checks are kept but not run (see Check).
/// </summary>
public static class FreeCheck
{
    /// <summary>Boxes may reach into each other by a centimeter, as the game's own spots sometimes do.</summary>
    public const double OverlapTolerance = 0.01;

    /// <summary>
    /// Furniture may reach into another piece's box by this many meters. The boxes are the game's spot boxes and measured
    /// outlines, a little bigger than what stands there, and a grid lined up on the walls rarely meets their edges, so a
    /// few centimeters of box under a square must not refuse the whole square.
    /// </summary>
    public const double FurnitureSlack = 0.1;

    /// <summary>Other things count when their floor is within this many meters of the piece's: the same floor, not the one above.</summary>
    public const double SameFloor = 1.0;

    /// <summary>How far apart along each side of the box the floor under it is tried for a wall.</summary>
    public const double WallStep = 0.25;

    /// <summary>How far in from its sides the box is tried, so a box flush with a wall is not taken to be in it.</summary>
    public const double WallInset = 0.1;

    /// <summary>A walkable point this many meters above or below the floor tried belongs to another floor.</summary>
    public const double WalkHeight = 0.5;

    /// <summary>How far a stand point may be from the walkable floor; the game itself pulls a stand point in from 0.3 m.</summary>
    public const double StandReach = 0.5;

    /// <summary>The walkable floor stops this far from a wall: the radius of the game's characters.</summary>
    public const double DefaultAgentRadius = 0.5;

    public const double MinAgentRadius = 0.1;
    public const double MaxAgentRadius = 0.6;

    /// <summary>A walkable point found this much farther than the agent radius from the floor tried means the floor tried is not walkable.</summary>
    public const double WallSlack = 0.15;

    /// <summary>The spots looked at to find the room clicked: the nearest few of the floor.</summary>
    public const int RoomCandidates = 8;

    /// <summary>
    /// When the home's own floor can't be told, a piece is inside the home when its middle is within this many meters of
    /// one of the game's own floor spots of that floor. The game's rooms are lined with spots and the yard has none.
    /// </summary>
    public const double HomeReach = 4.0;

    /// <summary>
    /// What of the home's own a piece may reach into before it counts as in the way: the game's own spots reach a few
    /// centimeters into walls and railings.
    /// </summary>
    public const double BlockerInset = 0.08;

    /// <summary>The home's floor is tried this far in from the box's corners, so a box flush with the floor's edge is on it.</summary>
    public const double HomeFloorInset = 0.1;

    /// <summary>
    /// Something whose bottom is this high over the floor or higher hangs over it (a torch or a lamp on a wall) and
    /// leaves the floor under it free. A wall or railing counts however high its box starts.
    /// </summary>
    public const double HangsAbove = 0.5;

    /// <summary>
    /// Furniture placed in the home counts as the spot it stands on when the middle of its box is this close to that
    /// spot's box or inside it. Any other placed furniture (a piece the game put down with no spot of its own) is in
    /// the way where it stands.
    /// </summary>
    public const double OnSpotReach = 0.05;

    /// <summary>
    /// What of the home is in the way of the piece, or null: a wall (counted as one by FreeWalls), anything else the home
    /// has standing there, or furniture placed in the home that no spot in the scene accounts for. What hangs high over
    /// the floor does not count, and neither does furniture on a spot, which the scene checks already.
    /// </summary>
    public static (FreeProblem Problem, string Name)? Blocker(FreePiece piece, IHomeShape shape, FreeScene scene)
    {
        var floorY = piece.Pose.Y;

        foreach (var box in shape.BlockersAt(FloorQuad.Of(Inset(piece.Box, BlockerInset), piece.Pose), floorY))
        {
            var isWall = FreeWalls.IsWall(box, floorY);

            if (!isWall && box.MinY >= floorY + HangsAbove || box.IsPlaced && IsOnSpot(box, floorY, scene)) continue;

            return (isWall ? FreeProblem.Wall : FreeProblem.Blocked, box.Name);
        }

        return null;
    }

    /// <summary>Whether the middle of a placed box is on the box of a piece of furniture in the scene, the piece being moved included.</summary>
    private static bool IsOnSpot(SceneBox box, double floorY, FreeScene scene)
    {
        var bounds = box.Area.Bounds;
        var (x, z) = ((bounds.MinX + bounds.MaxX) / 2, (bounds.MinZ + bounds.MaxZ) / 2);

        foreach (var obstacle in scene.Obstacles)
        {
            if (obstacle.Kind != ObstacleKind.Furniture || Math.Abs(obstacle.Y - floorY) > SameFloor) continue;

            if (obstacle.Area.Contains(x, z, -OnSpotReach)) return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the piece stands on the home's own floor: its middle and its corners, a little in, all over it. Null when
    /// the home's floor on that floor can't be told.
    /// </summary>
    public static bool? IsOnHomeFloor(FreePiece piece, IHomeShape shape, int map)
    {
        var box = Inset(piece.Box, HomeFloorInset);
        var points = new[]
        {
            ((box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2),
            (box.MinX, box.MinZ),
            (box.MaxX, box.MinZ),
            (box.MaxX, box.MaxZ),
            (box.MinX, box.MaxZ),
        };

        foreach (var (px, pz) in points)
        {
            var (x, z) = Footprint.ToWorld(piece.Pose, px, pz);

            switch (shape.IsHomeFloor(map, x, z, piece.Pose.Y))
            {
                case null: return null;
                case false: return false;
            }
        }

        return true;
    }

    /// <summary>The box by meters in from every side, or its middle line where it is narrower than that.</summary>
    public static Footprint Inset(Footprint box, double by)
    {
        var (minX, maxX) = box.MaxX - box.MinX > 2 * by ? (box.MinX + by, box.MaxX - by) : ((box.MinX + box.MaxX) / 2, (box.MinX + box.MaxX) / 2);
        var (minZ, maxZ) = box.MaxZ - box.MinZ > 2 * by ? (box.MinZ + by, box.MaxZ - by) : ((box.MinZ + box.MaxZ) / 2, (box.MinZ + box.MaxZ) / 2);

        return new Footprint(minX, minZ, maxX, maxZ);
    }

    public static FreeVerdict Check(FreePiece piece, FreeScene scene, IWalkMesh? walk, double agentRadius, double minGap)
    {
        var area = piece.Area;
        var gaps = Gaps(piece, area, scene, minGap);

        FreeVerdict Fail(FreeProblem problem, string? with, FloorSpot? at = null) => new(problem, with, area, gaps, at);

        foreach (var obstacle in scene.Obstacles)
        {
            if (obstacle.Name == piece.Self || Math.Abs(obstacle.Y - piece.Pose.Y) > SameFloor) continue;

            if (area.Overlaps(obstacle.Area, obstacle.Kind == ObstacleKind.Furniture ? FurnitureSlack : OverlapTolerance)) return Fail(ProblemOf(obstacle.Kind), obstacle.Name);
        }

        foreach (var stand in scene.Stands)
        {
            if (stand.Name == piece.Self || Math.Abs(stand.Y - piece.Pose.Y) > SameFloor) continue;

            if (area.Contains(stand.X, stand.Z, OverlapTolerance)) return Fail(FreeProblem.CoversStand, stand.Name, new FloorSpot(stand.X, stand.Y, stand.Z));
        }

        if (piece.Stand is { } own)
        {
            foreach (var obstacle in scene.Obstacles)
            {
                if (obstacle.Name == piece.Self || obstacle.Kind is not (ObstacleKind.Furniture or ObstacleKind.Defense)) continue;
                if (Math.Abs(obstacle.Y - own.Y) > SameFloor) continue;

                if (obstacle.Area.Contains(own.X, own.Z, OverlapTolerance)) return Fail(FreeProblem.StandTaken, obstacle.Name, own);
            }
        }

        // The walkable floor checks (WalkChecks: in a wall, off the floor, nowhere to stand) are unhooked on purpose. The
        // NavMesh stops short of walls and has gaps of its own, so they refused a lot of floor a piece fits on, and players
        // find out what blocks walking by moving things themselves. The code, its tests and the walk and agentRadius
        // parameters stay, so hooking them back is the one line below.
        // if (walk != null) return Fail(WalkChecks(piece, walk, agentRadius), null);

        return Fail(FreeProblem.None, null);
    }

    /// <summary>
    /// The room the floor clicked belongs to: the room of the nearest of the floor's spots with a room that a character
    /// walks to in a straight line from the click, so a spot behind a wall does not count; else of the nearest; else 0.
    /// </summary>
    public static int RoomAt(double x, double y, double z, IReadOnlyList<GameSpot> spots, int map, IWalkMesh? walk)
    {
        var near = new List<(double Distance, GameSpot Spot)>();

        foreach (var spot in spots)
        {
            if (spot.Map != map || spot.Room <= 0 || Math.Abs(spot.Pose.Y - y) > SameFloor) continue;

            var dx = spot.Pose.X - x;
            var dz = spot.Pose.Z - z;

            near.Add((dx * dx + dz * dz, spot));
        }

        if (near.Count == 0) return 0;

        near.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : string.CompareOrdinal(a.Spot.Name, b.Spot.Name));

        if (walk != null && walk.Nearest(x, y, z, 1.0) is { } from)
        {
            for (var i = 0; i < Math.Min(RoomCandidates, near.Count); i++)
            {
                var pose = near[i].Spot.Pose;

                if (walk.Nearest(pose.X, pose.Y, pose.Z, 1.0) is { } to && walk.IsClear(from, to)) return near[i].Spot.Room;
            }
        }

        return near[0].Spot.Room;
    }

    /// <summary>Whether a point of that floor is within HomeReach of one of the game's own floor standing spots there.</summary>
    public static bool IsNearHome(double x, double y, double z, IReadOnlyList<GameSpot> spots, int map)
    {
        foreach (var spot in spots)
        {
            if (spot.Map != map || !SlotTypes.StandsOnFloor(spot.Type) || Math.Abs(spot.Pose.Y - y) > SameFloor) continue;

            var dx = spot.Pose.X - x;
            var dz = spot.Pose.Z - z;

            if (dx * dx + dz * dz <= HomeReach * HomeReach) return true;
        }

        return false;
    }

    /// <summary>
    /// The floor kept clear at a door: its box reached out clearance meters both ways across the doorway (along its
    /// shorter side), so nothing is put right in front of or behind it.
    /// </summary>
    public static FloorQuad DoorArea(Footprint door, Pose pose, double clearance)
    {
        var reach = double.IsNaN(clearance) ? 0 : Math.Max(0, clearance);
        var isThinAlongZ = door.MaxZ - door.MinZ <= door.MaxX - door.MinX;
        var area = isThinAlongZ
            ? door with { MinZ = door.MinZ - reach, MaxZ = door.MaxZ + reach }
            : door with { MinX = door.MinX - reach, MaxX = door.MaxX + reach };

        return FloorQuad.Of(area, pose);
    }

    public static double ClampAgentRadius(double radius) => double.IsNaN(radius) || radius <= 0 ? DefaultAgentRadius : Math.Clamp(radius, MinAgentRadius, MaxAgentRadius);

    /// <summary>
    /// Whether the floor under the box is walkable floor of one room: the middle and points every WallStep meters across
    /// the box must each be on the walkable floor or within a character's radius of it (the walkable floor stops short
    /// of walls by that much), on the same floor, and reached from the middle in a straight line. Not run by Check for
    /// now; see the note there.
    /// </summary>
    public static FreeProblem WalkChecks(FreePiece piece, IWalkMesh walk, double agentRadius)
    {
        var box = piece.Box;
        var y = piece.Pose.Y;
        var reach = ClampAgentRadius(agentRadius) + WallSlack;
        var (cx, cz) = Footprint.ToWorld(piece.Pose, (box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2);

        if (OnFloor(walk, cx, y, cz, reach) is not { } middle) return FreeProblem.OffFloor;

        foreach (var (sx, sz) in Samples(box))
        {
            var (wx, wz) = Footprint.ToWorld(piece.Pose, sx, sz);

            if (OnFloor(walk, wx, y, wz, reach) is not { } point) return FreeProblem.OffFloor;
            if (!walk.IsClear(middle, point)) return FreeProblem.Wall;
        }

        if (piece.Stand is { } stand)
        {
            if (OnFloor(walk, stand.X, stand.Y, stand.Z, StandReach) is not { } standPoint || !walk.IsClear(middle, standPoint)) return FreeProblem.StandBlocked;
        }

        return FreeProblem.None;
    }

    private static FloorSpot? OnFloor(IWalkMesh walk, double x, double y, double z, double reach) =>
        walk.Nearest(x, y, z, reach) is { } point && Math.Abs(point.Y - y) <= WalkHeight ? point : null;

    /// <summary>Points across the box, inset from its sides, along its own x and z: a grid about WallStep apart.</summary>
    private static List<(double X, double Z)> Samples(Footprint box)
    {
        var points = new List<(double X, double Z)>();
        var xs = Spread(box.MinX + WallInset, box.MaxX - WallInset);
        var zs = Spread(box.MinZ + WallInset, box.MaxZ - WallInset);

        foreach (var x in xs)
        {
            foreach (var z in zs) points.Add((x, z));
        }

        return points;
    }

    private static List<double> Spread(double from, double to)
    {
        if (to <= from) return new List<double> { (from + to) / 2 };

        var count = Math.Max(1, (int)Math.Ceiling((to - from) / WallStep - 1e-9));
        var values = new List<double>();

        for (var i = 0; i <= count; i++) values.Add(from + (to - from) * i / count);

        return values;
    }

    /// <summary>The floor too narrow to walk between the piece and each piece of furniture near it on its floor.</summary>
    private static List<NarrowGap> Gaps(FreePiece piece, FloorQuad area, FreeScene scene, double minGap)
    {
        var gaps = new List<NarrowGap>();

        if (minGap <= 0) return gaps;

        var bounds = area.Bounds;

        foreach (var obstacle in scene.Obstacles)
        {
            if (obstacle.Name == piece.Self || obstacle.Kind != ObstacleKind.Furniture || Math.Abs(obstacle.Y - piece.Pose.Y) > SameFloor) continue;

            if (WalkGaps.Between(bounds, obstacle.Area.Bounds, minGap) is { } gap) gaps.Add(new NarrowGap(gap, Math.Min(obstacle.Y, piece.Pose.Y)));
        }

        return gaps;
    }

    private static FreeProblem ProblemOf(ObstacleKind kind) => kind switch
    {
        ObstacleKind.Door => FreeProblem.Door,
        ObstacleKind.Defense => FreeProblem.Defense,
        ObstacleKind.Unload => FreeProblem.Unload,
        _ => FreeProblem.Overlap,
    };
}
