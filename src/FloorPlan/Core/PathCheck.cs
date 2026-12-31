using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>Where the draft puts one obstacle of a piece of furniture.</summary>
/// <param name="Spot">The spot the furniture stands on, or null when it stands on none of the floor's spots.</param>
/// <param name="At">Where the obstacle goes. Meaningless when <paramref name="IsGone"/>.</param>
/// <param name="IsGone">The draft deletes the spot, so the furniture and its obstacle leave the floor.</param>
public readonly record struct PathPlace(string? Spot, Pose At, bool IsGone);

/// <summary>
/// Which pieces of a draft nobody can walk up to, and which doors or stairs it cuts off, asked of the game's
/// pathfinder on a copy of the floor. The rules follow how the game picks where a character stands
/// (TransformComponent.GetValidMovePosition): any side of a floor piece counts when walkable floor joined to a door is
/// within 0.7 m of it, with nothing in the way between, and a wall piece is used from its stand point when there is
/// floor there. Doors and stairs that can't reach each other in the home as it stands are never reported.
/// </summary>
/// <remarks>
/// The check runs as a list of steps, one pathfinder question each, so the caller can spread it over frames. The last
/// step gives the report; every other step gives null.
/// </remarks>
public sealed class PathCheck
{
    /// <summary>How far from a piece a character may stand to use it (IsEntryApproachUsable).</summary>
    public const double Reach = 0.7;

    /// <summary>How far above or below a piece a character may stand to use it.</summary>
    public const double ReachHeight = 2.0;

    /// <summary>The height above the floor at which nothing may stand between the character and the piece.</summary>
    public const double SightHeight = 0.15;

    /// <summary>A wall piece's stand point is used when the walkable floor is this close to it.</summary>
    public const double StandReach = 0.5;

    /// <summary>A door or stairs counts when the walkable floor is this close to it.</summary>
    public const double AnchorReach = 1.0;

    /// <summary>The directions tried around a piece, 20 degrees apart, the way the game turns around it.</summary>
    public const int Turns = 18;

    /// <summary>Walkable floor this far above or below the floor belongs to another floor.</summary>
    public const double FloorBand = 1.0;

    /// <summary>Points this close are the same point.</summary>
    private const double SamePoint = 0.01;

    /// <summary>Furniture this close to a spot's place in the game stands on that spot.</summary>
    private const double OnSpot = 0.05;

    private readonly PathFloor _floor;
    private readonly IPathfinder _game;
    private readonly IPathfinder _draft;
    private readonly IReadOnlyList<PathBlocker> _blockers;
    private readonly List<Point3> _draftStarts = new();
    private readonly List<Point3> _gameStarts = new();
    private bool _reached;

    public PathCheck(PathFloor floor, IPathfinder game, IPathfinder draft, IReadOnlyList<PathBlocker> blockers)
    {
        _floor = floor;
        _game = game;
        _draft = draft;
        _blockers = blockers;
    }

    /// <summary>
    /// The boxes the copy needs for spots with no furniture, so each spot is checked as if the piece it is made for
    /// stood there. Only pieces in a character's way get one (<see cref="StandsInTheWay"/>).
    /// </summary>
    public static List<PathBlocker> StandIns(PathFloor floor)
    {
        var standIns = new List<PathBlocker>();

        foreach (var piece in floor.Pieces)
        {
            if (!piece.Filled && StandsInTheWay(piece) && !StandsOnFurniture(piece, floor.FloorY)) standIns.Add(new PathBlocker(piece.Spot, piece.Body));
        }

        return standIns;
    }

    /// <summary>
    /// Whether the piece is in a character's way. On the floor, furniture that stands there is, and so is a wall lamp put
    /// on the floor; a tabletop piece or a rug is not. A piece on a wall or the ceiling never is: the game cuts no floor
    /// away under one, so characters walk right under it.
    /// </summary>
    public static bool StandsInTheWay(PathPiece piece) =>
        SurfaceOf(piece) == Surface.Floor && (SlotTypes.StandsOnFloor(piece.Type) || piece.Type == SlotTypes.Wall);

    /// <summary>Whether the piece was placed up on other furniture, where it takes no floor and nobody has to walk up to it.</summary>
    public static bool StandsOnFurniture(PathPiece piece, double floorY) =>
        piece.Surface == Surface.Floor && FurnitureTops.IsRaised(piece.Body.Bottom, floorY);

    /// <summary>What the piece is placed on: as given, or by its type for one of the game's spots.</summary>
    public static Surface SurfaceOf(PathPiece piece) =>
        piece.Surface ?? (piece.Type is SlotTypes.Wall or SlotTypes.Window ? Surface.Wall : Surface.Floor);

    /// <summary>
    /// Where an obstacle of a piece of furniture goes in the draft. The furniture stands at <paramref name="owner"/> in
    /// the game; an obstacle of it at <paramref name="obstacle"/> follows the spot it stands on, so nothing is left at the
    /// old place when the draft moves the spot.
    /// </summary>
    public static PathPlace Place(Pose owner, Pose obstacle, PathFloor floor)
    {
        foreach (var piece in floor.Pieces)
        {
            if (piece.GamePose is { } game && piece.Filled && IsAt(owner, game)) return new PathPlace(piece.Spot, SpotMath.Follow(game, piece.Pose, obstacle), false);
        }

        foreach (var gone in floor.Gone)
        {
            if (IsAt(owner, gone)) return new PathPlace(null, obstacle, true);
        }

        return new PathPlace(null, obstacle, false);
    }

    /// <summary>Runs the whole check at once.</summary>
    public PathReport RunAll()
    {
        foreach (var step in Run())
        {
            if (step != null) return step;
        }

        return PathReport.NotAvailable("the check ended with no result");
    }

    /// <summary>The check, one pathfinder question per step. The last step is the report.</summary>
    public IEnumerable<PathReport?> Run()
    {
        var anchors = _floor.Anchors;

        if (anchors.Count == 0)
        {
            yield return PathReport.NotAvailable("this floor has no door or stairs");

            yield break;
        }

        var gamePoints = new Point3?[anchors.Count];
        var draftPoints = new Point3?[anchors.Count];

        for (var i = 0; i < anchors.Count; i++)
        {
            gamePoints[i] = _game.Sample(anchors[i].Point, AnchorReach);

            yield return null;

            draftPoints[i] = _draft.Sample(anchors[i].Point, AnchorReach);

            yield return null;
        }

        if (Array.TrueForAll(gamePoints, p => p == null))
        {
            yield return PathReport.NotAvailable("no door or stairs of this floor is on the walkable floor");

            yield break;
        }

        var gameGroups = new Groups(anchors.Count);
        var draftGroups = new Groups(anchors.Count);

        foreach (var step in Join(_game, gamePoints, gameGroups)) yield return step;
        foreach (var step in Join(_draft, draftPoints, draftGroups)) yield return step;

        var cutOffAnchors = CutOffAnchors(gamePoints, draftPoints, gameGroups, draftGroups);

        StartsOf(draftPoints, draftGroups, _draftStarts);
        StartsOf(gamePoints, gameGroups, _gameStarts);

        var unusable = new List<string>();

        foreach (var piece in _floor.Pieces)
        {
            foreach (var step in CheckPiece(piece)) yield return step;

            if (!_reached) unusable.Add(piece.Spot);
        }

        var joined = new List<Point3>();
        var cutOff = new List<Point3>();

        foreach (var step in CheckFloor(joined, cutOff)) yield return step;

        yield return new PathReport(true, null, unusable, cutOffAnchors, joined, cutOff);
    }

    /// <summary>Joins the anchors a complete path links. A pair already joined is not asked again.</summary>
    private static IEnumerable<PathReport?> Join(IPathfinder finder, Point3?[] points, Groups groups)
    {
        for (var i = 0; i < points.Length; i++)
        {
            for (var j = i + 1; j < points.Length; j++)
            {
                if (points[i] is not { } from || points[j] is not { } to || groups.AreJoined(i, j)) continue;

                var walk = finder.Walk(from, to);

                yield return null;

                if (walk is { Complete: true }) groups.Join(i, j);
            }
        }
    }

    /// <summary>
    /// The anchors the draft cuts off. Of the anchors joined in the home as it stands, the draft keeps the group that
    /// still holds the most of them, the first listed on a tie; the rest are cut off. An anchor whose floor the draft
    /// covers is cut off too.
    /// </summary>
    private List<string> CutOffAnchors(Point3?[] gamePoints, Point3?[] draftPoints, Groups gameGroups, Groups draftGroups)
    {
        var cutOff = new List<string>();
        var seen = new bool[gamePoints.Length];

        for (var i = 0; i < gamePoints.Length; i++)
        {
            if (gamePoints[i] == null || seen[i]) continue;

            var members = new List<int>();

            for (var j = i; j < gamePoints.Length; j++)
            {
                if (gamePoints[j] == null || !gameGroups.AreJoined(i, j)) continue;

                members.Add(j);
                seen[j] = true;
            }

            var kept = KeptMember(members, draftPoints, draftGroups);

            foreach (var member in members)
            {
                if (kept < 0 || draftPoints[member] == null || !draftGroups.AreJoined(member, kept)) cutOff.Add(_floor.Anchors[member].Name);
            }
        }

        return cutOff;
    }

    /// <summary>A member of the draft group that holds the most of these anchors, or -1 when none is on the draft's floor.</summary>
    private static int KeptMember(List<int> members, Point3?[] draftPoints, Groups draftGroups)
    {
        var kept = -1;
        var keptCount = 0;

        foreach (var member in members)
        {
            if (draftPoints[member] == null) continue;

            var count = 0;

            foreach (var other in members)
            {
                if (draftPoints[other] != null && draftGroups.AreJoined(member, other)) count++;
            }

            if (count > keptCount)
            {
                kept = member;
                keptCount = count;
            }
        }

        return kept;
    }

    /// <summary>One point for each group of joined anchors, the biggest group first, so most questions need one path.</summary>
    private static void StartsOf(Point3?[] points, Groups groups, List<Point3> starts)
    {
        var firsts = new List<(int Index, int Size)>();

        for (var i = 0; i < points.Length; i++)
        {
            if (points[i] == null) continue;

            var isFirst = true;
            var size = 0;

            for (var j = 0; j < points.Length; j++)
            {
                if (points[j] == null || !groups.AreJoined(i, j)) continue;

                size++;

                if (j < i) isFirst = false;
            }

            if (isFirst) firsts.Add((i, size));
        }

        firsts.Sort((a, b) => b.Size != a.Size ? b.Size.CompareTo(a.Size) : a.Index.CompareTo(b.Index));
        starts.Clear();

        foreach (var (index, _) in firsts) starts.Add(points[index]!.Value);
    }

    /// <summary>Sets whether a character can walk up to the piece. Pieces nobody walks up to on their own are let through.</summary>
    private IEnumerable<PathReport?> CheckPiece(PathPiece piece)
    {
        _reached = true;

        if (StandsOnFurniture(piece, _floor.FloorY)) yield break;

        // A floor piece hung on a wall or the ceiling is used the way a wall piece is, from the floor below it.
        if (piece.Type == SlotTypes.Wall || (SlotTypes.StandsOnFloor(piece.Type) && SurfaceOf(piece) != Surface.Floor))
        {
            if (piece.StandPoint is { } stand)
            {
                var standing = _draft.Sample(stand, StandReach);

                yield return null;

                if (standing is { } at)
                {
                    foreach (var step in Reaches(_draft, _draftStarts, at, null, piece.Spot)) yield return step;

                    yield break;
                }
            }

            // With no stand point on the floor, the game works out where to stand the way it does for a floor piece,
            // below the wall piece.
            var body = piece.Body;

            foreach (var step in ReachesAround(body.Moved(0, _floor.FloorY - body.Bottom, 0), piece.Spot)) yield return step;

            yield break;
        }

        if (!SlotTypes.StandsOnFloor(piece.Type)) yield break;

        foreach (var step in ReachesAround(piece.Body, piece.Spot)) yield return step;
    }

    /// <summary>Sets whether walkable floor around the box, joined to an anchor, is close enough to use the piece from.</summary>
    private IEnumerable<PathReport?> ReachesAround(TurnedBox target, string spot)
    {
        var tried = new List<Point3>();

        _reached = false;

        for (var turn = 0; turn < Turns; turn++)
        {
            var angle = (target.Ry + turn * 360.0 / Turns) * Math.PI / 180.0;
            var (x, z) = target.Edge(Math.Sin(angle), Math.Cos(angle));
            var near = _draft.Sample(new Point3(x, target.Bottom, z), Reach);

            yield return null;

            if (near is not { } point || IsTried(tried, point)) continue;

            tried.Add(point);

            if (!CanUseFrom(point, target, spot)) continue;

            foreach (var step in Reaches(_draft, _draftStarts, point, target, spot)) yield return step;

            if (_reached) yield break;
        }
    }

    /// <summary>
    /// Sets whether a path from an anchor gets to the point. With a target, a path that stops short also counts when
    /// it stops close enough to use the piece from.
    /// </summary>
    private IEnumerable<PathReport?> Reaches(IPathfinder finder, List<Point3> starts, Point3 point, TurnedBox? target, string? spot)
    {
        _reached = false;

        foreach (var start in starts)
        {
            var walk = finder.Walk(start, point);

            yield return null;

            if (walk is not { } end) continue;

            if (end.Complete || target is { } box && CanUseFrom(end.End, box, spot))
            {
                _reached = true;

                yield break;
            }
        }
    }

    /// <summary>Whether a character standing at the point is close enough to the piece, with nothing in the way.</summary>
    private bool CanUseFrom(Point3 point, TurnedBox target, string? spot)
    {
        if (target.FlatDistance(point.X, point.Z) > Reach || Math.Abs(point.Y - target.Bottom) > ReachHeight) return false;

        var (x, z) = target.Closest(point.X, point.Z);
        var height = point.Y + SightHeight;

        foreach (var wall in _floor.Walls)
        {
            if (wall.Crosses(point.X, point.Z, x, z, height)) return false;
        }

        foreach (var blocker in _blockers)
        {
            if (blocker.Spot != null && blocker.Spot == spot) continue;
            if (blocker.Box.Crosses(point.X, point.Z, x, z, height)) return false;
        }

        return true;
    }

    /// <summary>
    /// Sorts the walkable floor over the area into points joined to an anchor and points the draft cuts off. Floor
    /// that no anchor reaches in the home as it stands either is in neither list.
    /// </summary>
    private IEnumerable<PathReport?> CheckFloor(List<Point3> joined, List<Point3> cutOff)
    {
        var area = _floor.Area;
        var step = _floor.GridStep;
        var columns = (int)Math.Floor((area.MaxX - area.MinX) / step);
        var rows = (int)Math.Floor((area.MaxZ - area.MinZ) / step);

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var cell = new Point3(area.MinX + (column + 0.5) * step, _floor.FloorY, area.MinZ + (row + 0.5) * step);
                var near = _draft.Sample(cell, step / 2);

                yield return null;

                if (near is not { } point || Math.Abs(point.Y - _floor.FloorY) > FloorBand) continue;

                foreach (var question in Reaches(_draft, _draftStarts, point, null, null)) yield return question;

                if (_reached)
                {
                    joined.Add(point);

                    continue;
                }

                var before = _game.Sample(cell, step / 2);

                yield return null;

                if (before is not { } gamePoint)
                {
                    cutOff.Add(point);

                    continue;
                }

                foreach (var question in Reaches(_game, _gameStarts, gamePoint, null, null)) yield return question;

                if (_reached) cutOff.Add(point);
            }
        }
    }

    private static bool IsTried(List<Point3> tried, Point3 point)
    {
        foreach (var other in tried)
        {
            if (other.FlatDistanceTo(point) < SamePoint && Math.Abs(other.Y - point.Y) < SamePoint) return true;
        }

        return false;
    }

    private static bool IsAt(Pose a, Pose b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;

        return dx * dx + dy * dy + dz * dz <= OnSpot * OnSpot;
    }

    /// <summary>Which anchors are joined to which, kept as a set of trees.</summary>
    private sealed class Groups
    {
        private readonly int[] _parent;

        public Groups(int count)
        {
            _parent = new int[count];

            for (var i = 0; i < count; i++) _parent[i] = i;
        }

        public bool AreJoined(int a, int b) => RootOf(a) == RootOf(b);

        public void Join(int a, int b) => _parent[RootOf(a)] = RootOf(b);

        private int RootOf(int a)
        {
            while (_parent[a] != a) a = _parent[a];

            return a;
        }
    }
}
