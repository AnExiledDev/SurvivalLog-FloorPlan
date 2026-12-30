using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>
/// One spot of the draft: a game spot or a layout spot (Surface null, it goes by its type), or a spot made for one
/// piece placed freely, which says what it is on.
/// </summary>
public sealed record DraftSpot(string Name, int Type, int Map, Pose Pose, Surface? Surface = null)
{
    public static DraftSpot From(EditedSpot spot) => new(spot.Name, spot.Type, spot.Map, spot.Pose);

    public static DraftSpot From(string name, FreeSpot spot) => new(name, spot.Type, spot.Map, spot.Pose, spot.Surface);
}

/// <summary>
/// A piece of furniture standing in the home, by the spot it stands on: where it stands, and its own size, unturned,
/// when it is known.
/// </summary>
public sealed record HomePiece(string Spot, Pose Pose, PieceSize? Size);

/// <summary>Turns the editor's draft into what the path check takes, and its report into the Check button's problems.</summary>
public static class PathDraft
{
    /// <summary>The walkable floor is drawn this far around the floor's spots.</summary>
    public const double AreaMargin = 1.0;

    /// <summary>
    /// One floor (map) of the draft, at that height. Every spot of the draft on that floor that the editor can move is
    /// a piece, an empty one too, as if the piece it is made for stood there: the furniture standing on it, at its own
    /// size when known, else a piece the size its type is made for.
    /// </summary>
    /// <param name="spots">Every spot of the draft, on every floor, so furniture whose spot is gone is found.</param>
    /// <param name="standing">The furniture standing in the home, by its spot's name.</param>
    /// <param name="standPoints">Where a character stands to use a spot, by the spot's name, for the spots that have one.</param>
    /// <param name="walls">The home's walls on that floor.</param>
    /// <param name="anchors">The floor's stairs and other ways onto it besides its doors, which come from the door spots.</param>
    public static PathFloor Build(
        int map,
        double floorY,
        IReadOnlyList<DraftSpot> spots,
        IReadOnlyDictionary<string, HomePiece> standing,
        IReadOnlyDictionary<string, Point3> standPoints,
        IReadOnlyList<WallBox> walls,
        IReadOnlyList<PathAnchor> anchors)
    {
        var pieces = new List<PathPiece>();
        var entries = new List<PathAnchor>();
        var names = new HashSet<string>();

        foreach (var spot in spots)
        {
            names.Add(spot.Name);

            if (spot.Map != map) continue;

            if (spot.Type == SlotTypes.Door) entries.Add(new PathAnchor(spot.Name, new Point3(spot.Pose.X, spot.Pose.Y, spot.Pose.Z)));
            else if (SlotTypes.IsEditable(spot.Type)) pieces.Add(PieceOf(spot, standing, standPoints));
        }

        entries.AddRange(anchors);

        return new PathFloor(map, floorY, AreaOf(pieces, entries), pieces, OnFloor(entries, floorY))
        {
            Gone = GoneOf(standing, names, floorY),
            Walls = WallsOf(walls, floorY),
        };
    }

    /// <summary>
    /// What the Check button steps through, from a report on that floor: each spot nobody can walk up to, then each
    /// door or stairs the draft cuts off. Null when the report is missing or not available, so the plain floor check
    /// is used instead.
    /// </summary>
    public static List<Problem>? Problems(PathReport? report, PathFloor floor)
    {
        if (report is not { Available: true }) return null;

        var types = new Dictionary<string, int>();

        foreach (var piece in floor.Pieces) types[piece.Spot] = piece.Type;

        var problems = new List<Problem>();

        foreach (var spot in report.Unusable) problems.Add(new Problem(ProblemKind.Unreachable, spot, types.TryGetValue(spot, out var type) ? type : 0));
        foreach (var anchor in report.CutOffAnchors) problems.Add(new Problem(ProblemKind.CutOff, anchor, SlotTypes.Door));

        return problems;
    }

    /// <summary>
    /// Whether the floor in view shows the path check: only for a report that is ready and is about that floor. Else
    /// the plain floor check and its red gaps show, as while the check waits, isn't available or failed.
    /// </summary>
    public static bool ShowsPaths(PathReport? report, PathFloor? floor, int viewFloor) =>
        report is { Available: true } && floor != null && floor.Map == viewFloor;

    /// <summary>The boxes of the spots nobody can walk up to, to draw in red, without the ones left out.</summary>
    public static List<TurnedBox> UnusableBodies(PathReport report, PathFloor floor, Func<string, bool> isLeftOut)
    {
        var unusable = new HashSet<string>(report.Unusable);

        return floor.Pieces.Where(piece => unusable.Contains(piece.Spot) && !isLeftOut(piece.Spot)).Select(piece => piece.Body).ToList();
    }

    private static PathPiece PieceOf(DraftSpot spot, IReadOnlyDictionary<string, HomePiece> standing, IReadOnlyDictionary<string, Point3> standPoints)
    {
        var home = standing.TryGetValue(spot.Name, out var found) ? found : null;
        var size = (home?.Size ?? PieceSize.OfType(spot.Type)).Tilted(spot.Pose.Rx, spot.Pose.Rz);
        var body = TurnedBox.Of(size.Footprint, spot.Pose, spot.Pose.Y + size.MinY, size.Height);
        Point3? stand = standPoints.TryGetValue(spot.Name, out var point) ? point : null;

        return new PathPiece(spot.Name, spot.Type, spot.Pose, home?.Pose, body, stand, home != null) { Surface = spot.Surface };
    }

    /// <summary>Where the furniture stands whose spot the draft no longer has, on this floor.</summary>
    private static List<Pose> GoneOf(IReadOnlyDictionary<string, HomePiece> standing, HashSet<string> names, double floorY)
    {
        var gone = new List<Pose>();

        foreach (var piece in standing.Values)
        {
            if (!names.Contains(piece.Spot) && Math.Abs(piece.Pose.Y - floorY) <= PathCheck.FloorBand) gone.Add(piece.Pose);
        }

        return gone;
    }

    /// <summary>The walls standing on this floor, as boxes.</summary>
    private static List<TurnedBox> WallsOf(IReadOnlyList<WallBox> walls, double floorY)
    {
        var boxes = new List<TurnedBox>();

        foreach (var wall in walls)
        {
            if (!Walls.CrossesBand(wall.Bottom, wall.Top, floorY)) continue;

            var ry = Math.Atan2(-wall.AxisZ, wall.AxisX) * 180.0 / Math.PI;

            boxes.Add(new TurnedBox(wall.MiddleX, (wall.Bottom + wall.Top) / 2, wall.MiddleZ, wall.HalfA, (wall.Top - wall.Bottom) / 2, wall.HalfB, ry));
        }

        return boxes;
    }

    /// <summary>The doors and stairs at this floor's height. The other floors' are left out.</summary>
    private static List<PathAnchor> OnFloor(List<PathAnchor> anchors, double floorY) =>
        anchors.FindAll(anchor => Math.Abs(anchor.Point.Y - floorY) <= PathCheck.FloorBand);

    /// <summary>The floor around the pieces, or around the doors and stairs when the floor has no pieces.</summary>
    private static FloorRect AreaOf(List<PathPiece> pieces, List<PathAnchor> anchors)
    {
        var (minX, minZ, maxX, maxZ) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

        void Add(double x, double z, double reach)
        {
            (minX, maxX) = (Math.Min(minX, x - reach), Math.Max(maxX, x + reach));
            (minZ, maxZ) = (Math.Min(minZ, z - reach), Math.Max(maxZ, z + reach));
        }

        foreach (var piece in pieces) Add(piece.Body.X, piece.Body.Z, Math.Sqrt(piece.Body.HalfX * piece.Body.HalfX + piece.Body.HalfZ * piece.Body.HalfZ));

        if (pieces.Count == 0)
        {
            foreach (var anchor in anchors) Add(anchor.Point.X, anchor.Point.Z, 0);
        }

        if (minX > maxX) return new FloorRect(0, 0, 0, 0);

        return new FloorRect(minX - AreaMargin, minZ - AreaMargin, maxX + AreaMargin, maxZ + AreaMargin);
    }
}
