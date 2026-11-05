using System;
using System.Collections.Generic;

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
/// <param name="IsOpen">Whether the game's spot of that name is in a part of the home that is open; null takes every part as open.</param>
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
    Func<string, bool>? IsOpen = null);

/// <summary>Where a piece would go for a click, and whether it fits there.</summary>
public sealed record FreeAim(FreeSpot Spot, FreePiece Piece, FreeVerdict Verdict, FreeGridFrame Grid);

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

    /// <summary>
    /// Where a piece goes for a click at (x, y, z) on that floor, turned that many quarter turns on the room's grid,
    /// and whether it fits. The game reads whether a spot is open and which furniture its room takes off the spot's own
    /// row, and a free spot's row has neither, so both are checked here against the game's spot nearest the piece.
    /// </summary>
    public static FreeAim Aim(FreeContext context, int map, double x, double y, double z, int turn)
    {
        var room = FreeCheck.RoomAt(x, y, z, context.Spots, map, context.Walk);
        var floorY = FreeGrid.FloorY(x, y, z, context.Spots, map);
        var grid = FreeGrid.Frame(context.Spots, map, room, context.Step, type => context.FootprintOf(type));
        var box = context.FootprintOf(context.Type);
        var pose = FreeGrid.Snap(grid, box, turn, x, floorY, z);
        var piece = new FreePiece(context.Self, pose, box, context.StandOf(context.Type, pose));
        var spot = new FreeSpot(context.HomeKey, context.Type, map, room, pose);
        var (cx, cz) = Footprint.ToWorld(pose, (box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2);

        if (!FreeCheck.IsNearHome(cx, floorY, cz, context.Spots, map)) return new FreeAim(spot, piece, new FreeVerdict(FreeProblem.Outside, null, piece.Area, Array.Empty<NarrowGap>()), grid);

        var verdict = FreeCheck.Check(piece, context.Scene, context.Walk, context.AgentRadius, context.MinGap);

        if (context.IsOpen is { } isOpen && FreeCheck.NearestSpot(cx, floorY, cz, context.Spots, map, room) is { } nearest && !isOpen(nearest.Name))
        {
            verdict = verdict with { Problem = FreeProblem.Locked, With = nearest.Name };
        }
        else if (context.IsRoomAllowed is { } isAllowed && room > 0 && !isAllowed(room))
        {
            verdict = verdict with { Problem = FreeProblem.Room, With = null };
        }

        return new FreeAim(spot, piece, verdict, grid);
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
