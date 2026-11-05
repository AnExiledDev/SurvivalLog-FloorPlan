using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>Who a click on the Layout screen goes to while free placement is on.</summary>
public enum ClickRoute
{
    /// <summary>The game handles it as it always does.</summary>
    Game,

    /// <summary>Free placement takes it: the piece goes on the floor where the player clicked.</summary>
    Free,

    /// <summary>A spot of the game's that a piece placed freely now stands on or in front of: the click is refused.</summary>
    Blocked,
}

/// <summary>What one click hits on the Layout screen, nearest first along the mouse ray.</summary>
/// <param name="BoxType">The type of the game's spot box under the mouse, or null.</param>
/// <param name="IsBoxBlocked">Whether that spot is covered by a piece placed freely.</param>
/// <param name="FurnitureDistance">How far the nearest piece of furniture under the mouse is, or null.</param>
/// <param name="FloorDistance">How far the home's floor under the mouse is, or null.</param>
public readonly record struct ClickHits(int? BoxType, bool IsBoxBlocked, double? FurnitureDistance, double? FloorDistance);

/// <summary>Everything free placement knows about the floors of the home while a package or a move waits.</summary>
/// <param name="HomeKey">The home's key, which goes in a free spot's name.</param>
/// <param name="Type">The spot type the waiting piece needs.</param>
/// <param name="Self">The spot the piece being moved stands on now, or null for a package.</param>
/// <param name="Spots">The game's own spots as it made them: they give each room its grid and the click its room.</param>
/// <param name="Scene">What a piece must keep clear of.</param>
/// <param name="Walk">The walkable floor, or null when it can't be read.</param>
/// <param name="FootprintOf">Each spot type's box around its spot's point.</param>
/// <param name="StandOf">Where a character stands to use a piece of that type at that pose, or null when not known.</param>
/// <param name="IsRoomAllowed">Whether the waiting piece may go in that room, as the game's furniture rooms say; null lets it go anywhere.</param>
/// <param name="IsOpenAt">Whether that point (x, y, z) is in a part of the home that is open, as the game's unlock areas say; null takes every part as open.</param>
/// <param name="Shape">The home's own walls, props and floor, as its physics has them; null when they can't be read.</param>
/// <param name="Nudge">Whether a piece that does not fit where the mouse is moves one square over when it fits there.</param>
public sealed record FreeContext(
    string HomeKey,
    int Type,
    string? Self,
    IReadOnlyList<GameSpot> Spots,
    FreeScene Scene,
    IWalkMesh? Walk,
    Func<int, Footprint> FootprintOf,
    Func<int, Pose, FloorSpot?> StandOf,
    double Step,
    double AgentRadius,
    double MinGap,
    Func<int, bool>? IsRoomAllowed = null,
    Func<double, double, double, bool>? IsOpenAt = null,
    IHomeShape? Shape = null,
    bool Nudge = true);

/// <summary>Where a piece would go for a click, and whether it fits there.</summary>
public sealed record FreeAim(FreeSpot Spot, FreePiece Piece, FreeVerdict Verdict, FreeGridFrame Grid);

/// <summary>
/// One square of the grid drawn around the mouse: its point (the whole square's middle, turned with the grid), the box
/// around that point it covers (the whole square, or less where a wall cuts it off), and whether a piece may cover it.
/// </summary>
public sealed record FreeCell(Pose Pose, Footprint Box, FreeProblem Problem, string? With)
{
    public bool IsOk => Problem == FreeProblem.None;

    public FloorQuad Area => FloorQuad.Of(Box, Pose);
}

/// <summary>
/// Free placement on the Layout screen: with a package or a move waiting, a click on the floor puts the piece there,
/// snapped to the room's grid, as long as it fits. The game is then handed a spot made for that one piece and runs its
/// own install or move checks on it.
/// </summary>
public static class FreePlacement
{
    /// <summary>A spot made for a click stays this long before it may be taken out, so the game has time to aim at it.</summary>
    public const double GraceSeconds = 15;

    /// <summary>
    /// The game's own spot boxes of the waiting type still work as they always did, unless a piece placed freely is in
    /// their way. Furniture nearer than the floor keeps its own clicks. Anything else on the floor is a free click.
    /// </summary>
    public static ClickRoute Route(int waitingType, ClickHits hits)
    {
        if (hits.BoxType == waitingType) return hits.IsBoxBlocked ? ClickRoute.Blocked : ClickRoute.Game;

        if (hits.FloorDistance is not { } floor) return ClickRoute.Game;

        if (hits.FurnitureDistance is { } furniture && furniture < floor) return ClickRoute.Game;

        return ClickRoute.Free;
    }

    /// <summary>How far around the mouse the grid's squares are drawn, and at most this many squares out each way.</summary>
    public const double CellReach = 4.0;

    public const int MaxCellRings = 7;

    /// <summary>
    /// Where a piece goes for a click at (x, y, z) on that floor, turned that many quarter turns on the room's grid,
    /// and whether it fits. The grid lines up on the room's low wall each way, and a piece near a wall goes flush with
    /// it. When it does not fit there it moves one square over, to the nearest place it fits that still covers
    /// the floor near the click. The game reads whether a spot is open and which furniture its room takes off the
    /// spot's own row, and a free spot's row has neither, so both are checked here against the game's spot nearest the
    /// piece.
    /// </summary>
    public static FreeAim Aim(FreeContext context, int map, double x, double y, double z, int turn)
    {
        var room = FreeCheck.RoomAt(x, y, z, context.Spots, map, context.Walk);
        var floorY = FreeGrid.FloorY(x, y, z, context.Spots, map);
        var frame = FreeGrid.Frame(context.Spots, map, room, context.Step, type => context.FootprintOf(type));
        var faces = WallsOf(context, map, floorY, frame.Theta)?.FacesAt(x, z) ?? default;
        var grid = FreeWalls.Align(frame, faces);
        var box = context.FootprintOf(context.Type);
        var first = AimAt(context, map, room, grid, box, SnapBeside(context, grid, box, turn, x, floorY, z, faces));

        if (first.Verdict.IsOk || !context.Nudge || first.Verdict.Problem is FreeProblem.Locked or FreeProblem.Room) return first;

        var (cu, cv) = grid.ToGrid(x, z);
        var tried = new HashSet<Pose> { first.Spot.Pose };
        var near = new List<(double Distance, Pose Pose)>();

        foreach (var (du, dv) in Neighbors)
        {
            var (sx, sz) = grid.ToWorld(cu + du * grid.Step, cv + dv * grid.Step);
            var pose = SnapBeside(context, grid, box, turn, sx, floorY, sz, faces);

            if (!tried.Add(pose) || !FloorQuad.Of(box, pose).Contains(x, z, -(grid.Step / 2 - 1e-6))) continue;

            var (px, pz) = Footprint.ToWorld(pose, (box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2);

            near.Add(((px - x) * (px - x) + (pz - z) * (pz - z), pose));
        }

        foreach (var (_, pose) in near.OrderBy(n => n.Distance))
        {
            var aim = AimAt(context, map, room, grid, box, pose);

            if (aim.Verdict.IsOk) return aim;
        }

        return first;
    }

    /// <summary>
    /// The squares of the grid around (x, y, z) on that floor, with whether a piece may cover each: what the player sees
    /// of the grid. All of them sit on the grid given, the one the piece under the mouse was put on (FreeAim.Grid), so
    /// the piece's edges and the squares' lines meet and the rows never overlap. A square a wall runs across is split at
    /// the wall into the part on each side, so the strip the grid leaves by a wall shows as the floor it is, not as a
    /// square in the wall.
    /// Squares outside the home are left out.
    /// </summary>
    public static List<FreeCell> Cells(FreeContext context, int map, FreeGridFrame here, double x, double y, double z)
    {
        var cells = new List<FreeCell>();
        var floorY = FreeGrid.FloorY(x, y, z, context.Spots, map);
        var step = here.Step;
        var half = step / 2;
        var square = new Footprint(-half, -half, half, half);
        var (cu, cv) = here.ToGrid(x, z);
        var middleU = here.OffsetU + (Math.Floor((cu - here.OffsetU) / step) + 0.5) * step;
        var middleV = here.OffsetV + (Math.Floor((cv - here.OffsetV) / step) + 0.5) * step;
        var rings = Math.Min(MaxCellRings, (int)Math.Floor(CellReach / step + 1e-9));
        var walls = WallsOf(context, map, floorY, here.Theta);

        for (var i = -rings; i <= rings; i++)
        {
            for (var j = -rings; j <= rings; j++)
            {
                var (px, pz) = here.ToWorld(middleU + i * step, middleV + j * step);
                var pose = FreeGrid.Snap(here, square, 0, px, floorY, pz);

                foreach (var box in PartsOf(walls, here, pose, square))
                {
                    var verdict = Judge(context, map, 0, new FreePiece(context.Self, pose, box, null), false);

                    if (verdict.Problem != FreeProblem.Outside) cells.Add(new FreeCell(pose, box, verdict.Problem, verdict.With));
                }
            }
        }

        return cells;
    }

    /// <summary>The parts of a square at that pose the walls leave, as boxes around its point; the whole square when none cuts it.</summary>
    private static IEnumerable<Footprint> PartsOf(FreeWallSet? walls, FreeGridFrame grid, Pose pose, Footprint square)
    {
        if (walls == null)
        {
            yield return square;
            yield break;
        }

        var (pu, pv) = grid.ToGrid(pose.X, pose.Z);
        var parts = walls.Cut(pu + square.MinX, pu + square.MaxX, pv + square.MinZ, pv + square.MaxZ);

        if (parts.Count == 1 && parts[0] == (pu + square.MinX, pu + square.MaxX, pv + square.MinZ, pv + square.MaxZ))
        {
            yield return square;
            yield break;
        }

        foreach (var (u0, u1, v0, v1) in parts) yield return new Footprint(u0 - pu, v0 - pv, u1 - pu, v1 - pv);
    }

    /// <summary>
    /// The snap, then flush with furniture beside the piece: a piece that comes within half a square of the side of a
    /// piece of furniture next to it (or a little into it) goes flush with that side, as it does with a wall. The
    /// nearer of a wall's face and a piece's side on each side wins.
    /// </summary>
    private static Pose SnapBeside(FreeContext context, FreeGridFrame grid, Footprint box, int turn, double x, double floorY, double z, FreeFaces walls)
    {
        var pose = FreeGrid.Snap(grid, box, turn, x, floorY, z, walls);
        var faces = FacesBeside(context, grid, FloorQuad.Of(box, pose), floorY, walls);

        return faces == walls ? pose : FreeGrid.Snap(grid, box, turn, x, floorY, z, faces, walls);
    }

    /// <summary>
    /// The wall faces given, with the sides of the furniture beside that area put in where they are nearer: furniture
    /// on the same floor, turned with the grid, that runs alongside the area by more than FurnitureSlack and has its
    /// middle on the far side of the area's middle.
    /// </summary>
    public static FreeFaces FacesBeside(FreeContext context, FreeGridFrame grid, FloorQuad area, double floorY, FreeFaces walls)
    {
        var piece = Span(grid, area);
        var (lowU, highU, lowV, highV) = (walls.LowU, walls.HighU, walls.LowV, walls.HighV);

        foreach (var obstacle in context.Scene.Obstacles)
        {
            if (obstacle.Kind != ObstacleKind.Furniture || obstacle.Name == context.Self || Math.Abs(obstacle.Y - floorY) > FreeCheck.SameFloor) continue;
            if (!IsAlong(grid, obstacle.Area)) continue;

            var other = Span(grid, obstacle.Area);

            if (Math.Min(piece.MaxV, other.MaxV) - Math.Max(piece.MinV, other.MinV) > FreeCheck.FurnitureSlack)
            {
                if (other.MaxU < piece.MidU) lowU = Max(lowU, other.MaxU);
                else if (other.MinU > piece.MidU) highU = Min(highU, other.MinU);
            }

            if (Math.Min(piece.MaxU, other.MaxU) - Math.Max(piece.MinU, other.MinU) > FreeCheck.FurnitureSlack)
            {
                if (other.MaxV < piece.MidV) lowV = Max(lowV, other.MaxV);
                else if (other.MinV > piece.MidV) highV = Min(highV, other.MinV);
            }
        }

        return new FreeFaces(lowU, highU, lowV, highV);
    }

    private readonly record struct GridSpan(double MinU, double MaxU, double MinV, double MaxV)
    {
        public double MidU => (MinU + MaxU) / 2;

        public double MidV => (MinV + MaxV) / 2;
    }

    private static GridSpan Span(FreeGridFrame grid, FloorQuad area)
    {
        var span = new GridSpan(double.MaxValue, double.MinValue, double.MaxValue, double.MinValue);

        foreach (var (x, z) in area.Corners)
        {
            var (u, v) = grid.ToGrid(x, z);

            span = new GridSpan(Math.Min(span.MinU, u), Math.Max(span.MaxU, u), Math.Min(span.MinV, v), Math.Max(span.MaxV, v));
        }

        return span;
    }

    /// <summary>Whether the area's sides run along the grid's axes, within FreeWalls.AngleSlack.</summary>
    private static bool IsAlong(FreeGridFrame grid, FloorQuad area)
    {
        var (au, av) = grid.ToGrid(area.A.X, area.A.Z);
        var (bu, bv) = grid.ToGrid(area.B.X, area.B.Z);

        if (Math.Abs(bu - au) + Math.Abs(bv - av) < 1e-9) return false;

        var angle = Math.Abs(Math.Atan2(bv - av, bu - au) * 180.0 / Math.PI) % 90.0;

        return Math.Min(angle, 90.0 - angle) <= FreeWalls.AngleSlack;
    }

    private static double Max(double? face, double side) => face is { } f && f > side ? f : side;

    private static double Min(double? face, double side) => face is { } f && f < side ? f : side;

    /// <summary>The eight squares around one, the four beside it first.</summary>
    private static readonly (int U, int V)[] Neighbors = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) };

    /// <summary>The walls last looked at: the mouse stays on one floor and one grid turn for a while.</summary>
    [ThreadStatic]
    private static (IHomeShape Shape, int Map, long FloorCm, int Theta, FreeWallSet Walls)? _lastWalls;

    private static FreeWallSet? WallsOf(FreeContext context, int map, double floorY, int theta)
    {
        if (context.Shape is not { } shape) return null;

        var floorCm = (long)Math.Round(floorY * 100);

        if (_lastWalls is { } last && ReferenceEquals(last.Shape, shape) && last.Map == map && last.FloorCm == floorCm && last.Theta == theta) return last.Walls;

        var walls = new FreeWallSet(shape.Boxes(map, floorY), floorY, theta);

        _lastWalls = (shape, map, floorCm, theta, walls);

        return walls;
    }

    private static FreeAim AimAt(FreeContext context, int map, int room, FreeGridFrame grid, Footprint box, Pose pose)
    {
        var piece = new FreePiece(context.Self, pose, box, context.StandOf(context.Type, pose));
        var spot = new FreeSpot(context.HomeKey, context.Type, map, room, pose);

        return new FreeAim(spot, piece, Judge(context, map, room, piece, true), grid);
    }

    /// <summary>
    /// Every check on a piece in turn: inside the home, clear of furniture and what is kept clear, clear of the home's
    /// own walls and props, in a part of the home that is open and (when isRoomChecked) in a room it may go in.
    /// </summary>
    private static FreeVerdict Judge(FreeContext context, int map, int room, FreePiece piece, bool isRoomChecked)
    {
        var box = piece.Box;
        var floorY = piece.Pose.Y;
        var (cx, cz) = Footprint.ToWorld(piece.Pose, (box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2);
        var isInside = (context.Shape is { } shape ? FreeCheck.IsOnHomeFloor(piece, shape, map) : null) ?? FreeCheck.IsNearHome(cx, floorY, cz, context.Spots, map);

        if (!isInside) return new FreeVerdict(FreeProblem.Outside, null, piece.Area, Array.Empty<NarrowGap>());

        var verdict = FreeCheck.Check(piece, context.Scene, context.Walk, context.AgentRadius, context.MinGap);

        if (verdict.IsOk && context.Shape is { } home)
        {
            if (FreeCheck.Blocker(piece, home, context.Scene) is { } blocker)
            {
                verdict = verdict with { Problem = blocker.Problem, With = blocker.Name };
            }
            else if (piece.Stand is { } stand && StandBlocker(stand, home, context.Scene) is { } name)
            {
                verdict = verdict with { Problem = FreeProblem.StandTaken, With = name, At = stand };
            }
        }

        // The game checks the spot made for the piece by where it is, not by the spots near it: a spot of the game's own
        // that waits on an unlock of its own says nothing about the open floor around it.
        if (context.IsOpenAt is { } isOpenAt && !isOpenAt(piece.Pose.X, floorY, piece.Pose.Z))
        {
            verdict = verdict with { Problem = FreeProblem.Locked, With = null };
        }
        else if (isRoomChecked && context.IsRoomAllowed is { } isAllowed && room > 0 && !isAllowed(room))
        {
            verdict = verdict with { Problem = FreeProblem.Room, With = null };
        }

        return verdict;
    }

    /// <summary>Half the square of floor a character's feet take, tried for what stands where they stand.</summary>
    public const double StandFeet = 0.05;

    /// <summary>
    /// What stands where a character would stand to use the piece, or null: a prop of the home or furniture with no spot
    /// of its own. A wall there is left to the game, which pulls a stand point in off a wall itself.
    /// </summary>
    private static string? StandBlocker(FloorSpot stand, IHomeShape shape, FreeScene scene)
    {
        var half = FreeCheck.BlockerInset + StandFeet;
        var point = new FreePiece(null, new Pose(stand.X, stand.Y, stand.Z, 0, 0, 0), new Footprint(-half, -half, half, half), null);

        return FreeCheck.Blocker(point, shape, scene) is { Problem: FreeProblem.Blocked } blocker ? blocker.Name : null;
    }

    /// <summary>The turn of the grid of the room clicked, for the quarter turn a new piece starts at.</summary>
    public static int ThetaAt(FreeContext context, int map, double x, double y, double z) =>
        FreeGrid.Frame(context.Spots, map, FreeCheck.RoomAt(x, y, z, context.Spots, map, context.Walk), context.Step, type => context.FootprintOf(type)).Theta;

    /// <summary>
    /// Whether a game spot of that pose and footprint is in the way of a piece placed freely: it overlaps one's box, or
    /// covers where a character stands to use one, or a piece placed freely covers where a character would stand to use
    /// the spot (stand, when known).
    /// </summary>
    public static bool IsBlockedByFree(FloorQuad area, double y, IEnumerable<FreeObstacle> free, IEnumerable<StandPoint> freeStands, FloorSpot? stand = null)
    {
        foreach (var obstacle in free)
        {
            if (Math.Abs(obstacle.Y - y) <= FreeCheck.SameFloor && area.Overlaps(obstacle.Area, FreeCheck.OverlapTolerance)) return true;

            if (stand is { } own && Math.Abs(obstacle.Y - own.Y) <= FreeCheck.SameFloor && obstacle.Area.Contains(own.X, own.Z, FreeCheck.OverlapTolerance)) return true;
        }

        foreach (var user in freeStands)
        {
            if (Math.Abs(user.Y - y) <= FreeCheck.SameFloor && area.Contains(user.X, user.Z, FreeCheck.OverlapTolerance)) return true;
        }

        return false;
    }

    /// <summary>The quarter turn a piece starts at: the one it stands at for a move, else the last one picked, else facing the camera.</summary>
    public static int StartTurn(int theta, Pose? moving, int? lastPicked, double cameraX, double cameraZ)
    {
        if (moving is { } pose) return FreeGrid.TurnOf(pose.Ry, theta);

        if (lastPicked is { } picked) return ((picked % 4) + 4) % 4;

        return FreeGrid.FacingCamera(theta, cameraX, cameraZ);
    }

    public static int Turned(int turn, int direction) => (((turn + Math.Sign(direction)) % 4) + 4) % 4;
}
