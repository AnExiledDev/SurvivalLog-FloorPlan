using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

public enum ProblemKind
{
    /// <summary>The spot's box reaches into another spot's.</summary>
    Overlap,

    /// <summary>The spot's box reaches into a wall.</summary>
    InWall,

    /// <summary>The spot stands in the way through a door.</summary>
    Doorway,

    /// <summary>No way leads from the rest of the floor to the spot's front.</summary>
    Unreachable,

    /// <summary>The floor between the spot and another is too narrow to walk through.</summary>
    Narrow,

    /// <summary>
    /// The door or stairs (Spot is its name) can't be reached any more from the other doors and stairs it was joined
    /// to. Only the path check finds it.
    /// </summary>
    CutOff,
}

/// <summary>One problem Check floor found, about one spot the editor can select (Spot), of that type.</summary>
public sealed record Problem(ProblemKind Kind, string Spot, int Type);

/// <summary>
/// What the editor sees of a floor besides its spots: the box each type covers, and the home's walls on each floor
/// (map). Plain has the measured boxes and no walls, for when the game's walls can't be read.
/// </summary>
public sealed record Surroundings(Func<int, Footprint> FootprintOf, Func<int, IReadOnlyList<FloorRect>> WallsOf)
{
    /// <summary>The walls of a floor for pointing at, or null when only the floor can be pointed at.</summary>
    public Func<int, WallSet>? WallSetOf { get; init; }

    public static readonly Surroundings Plain = new(FloorDump.FootprintOf, _ => Array.Empty<FloorRect>());
}

/// <summary>
/// The Check floor button: every problem on one floor that the player's own changes are part of, worst first. The game's
/// spots overlap, stand in walls and leave narrow gaps all over its homes, so one the player hasn't changed is never
/// called a problem. Overlaps, boxes in a wall and spots in a doorway
/// come from the boxes alone. A spot's front is unreachable when no walkable floor touches it from the floor's
/// doors, or, on a floor with no door, from its largest open area: the floor is walked in 10 cm squares, keeping half
/// the walk gap clear of every box and wall.
/// </summary>
public static class FloorCheck
{
    public const double Cell = 0.1;

    /// <summary>How far past the floor's spots the walk looks.</summary>
    public const double Margin = 1.0;

    /// <summary>A box reaching less than this into another or into a wall is not called an overlap.</summary>
    public const double Slack = 0.02;

    /// <summary>The front is looked for from just past the box to this far in front of it.</summary>
    public const double FrontReach = 0.3;

    /// <summary>A character uses a wall spot from further out, so its front is looked for this far.</summary>
    public const double WallFrontReach = 1.5;

    /// <summary>The narrowest body the walk keeps room for when the red gaps are off.</summary>
    public const double MinBody = 0.3;

    /// <summary>
    /// Every problem on that floor with a spot the player added or changed. With <paramref name="paths"/>, what the path check found stands in for the guesses
    /// about walking made from the boxes: doorways, fronts and narrow gaps.
    /// </summary>
    public static List<Problem> Find(Editor editor, int map, double minGap, IReadOnlyList<Problem>? paths = null)
    {
        var around = editor.Around;
        var spots = editor.AllSpots.Where(s => s.Map == map).ToList();
        var editable = spots.Where(s => SlotTypes.IsEditable(s.Type)).ToList();
        var standing = editable.Where(s => SlotTypes.StandsOnFloor(s.Type)).Select(s => (Spot: s, Box: around.FootprintOf(s.Type).Around(s.Pose))).ToList();
        var walls = around.WallsOf(map);
        var doors = spots.Where(s => s.Type == SlotTypes.Door).Select(s => FloorDump.DoorArea(around.FootprintOf(SlotTypes.Door), FloorDump.DoorClearance).Around(s.Pose)).ToList();
        var problems = new List<Problem>();
        var named = new HashSet<(ProblemKind, string)>();

        void Add(ProblemKind kind, EditedSpot spot)
        {
            if (named.Add((kind, spot.Name))) problems.Add(new Problem(kind, spot.Name, spot.Type));
        }

        // Of two spots in each other's way, the one the player changed is named.
        EditedSpot? Named(EditedSpot a, EditedSpot b) => !editor.IsUntouched(a.Name) ? a : !editor.IsUntouched(b.Name) ? b : null;

        for (var i = 0; i < standing.Count; i++)
        {
            for (var j = i + 1; j < standing.Count; j++)
            {
                if (Named(standing[i].Spot, standing[j].Spot) is not { } spot) continue;
                if (IsInto(standing[i].Box, standing[j].Box) && Math.Abs(standing[i].Spot.Pose.Y - standing[j].Spot.Pose.Y) < 0.5) Add(ProblemKind.Overlap, spot);
            }
        }

        foreach (var (spot, box) in standing)
        {
            if (!editor.IsUntouched(spot.Name) && walls.Any(w => IsInto(box, w))) Add(ProblemKind.InWall, spot);
        }

        if (paths != null)
        {
            problems.AddRange(paths.Where(p => p.Kind == ProblemKind.CutOff || !editor.IsUntouched(p.Spot)));

            return problems;
        }

        foreach (var (spot, box) in standing)
        {
            if (!editor.IsUntouched(spot.Name) && doors.Any(d => IsInto(box, d))) Add(ProblemKind.Doorway, spot);
        }

        var changed = editable.Where(s => !editor.IsUntouched(s.Name)).ToList();

        if (standing.Count > 0 && changed.Count > 0)
        {
            var body = minGap > 0 ? minGap : Math.Max(MinBody, WalkGaps.DefaultMinGap);

            foreach (var spot in Unreachable(changed, standing.Select(s => s.Box).ToList(), walls, doors, body, around)) Add(ProblemKind.Unreachable, spot);
        }

        if (minGap > 0)
        {
            var boxes = standing.Select(s => new WalkBox(s.Spot.Name, s.Spot.Pose.Y, s.Box)).ToList();

            for (var i = 0; i < boxes.Count; i++)
            {
                for (var j = i + 1; j < boxes.Count; j++)
                {
                    if (Named(standing[i].Spot, standing[j].Spot) is { } spot && WalkGaps.Between(boxes[i].Area, boxes[j].Area, minGap) != null) Add(ProblemKind.Narrow, spot);
                }
            }
        }

        return problems;
    }

    /// <summary>Whether two rectangles reach into each other by more than the slack both ways.</summary>
    public static bool IsInto(FloorRect a, FloorRect b)
    {
        var (x, z) = Align.Overlaps(a, b);

        return x > Slack && z > Slack;
    }

    /// <summary>The spots on the floor (tabletop ones aside) whose front no walk from the start reaches.</summary>
    private static List<EditedSpot> Unreachable(List<EditedSpot> spots, List<FloorRect> boxes, IReadOnlyList<FloorRect> walls, List<FloorRect> doors, double body, Surroundings around)
    {
        var minX = boxes.Min(b => b.MinX) - Margin;
        var minZ = boxes.Min(b => b.MinZ) - Margin;
        var maxX = boxes.Max(b => b.MaxX) + Margin;
        var maxZ = boxes.Max(b => b.MaxZ) + Margin;
        var walk = new WalkMap(minX, minZ, maxX, maxZ);
        var half = body / 2;

        foreach (var box in boxes) walk.Block(Grow(box, half));
        foreach (var wall in walls) walk.Block(Grow(wall, half));

        var start = doors.Count > 0 ? walk.FreeIn(doors) : walk.Largest();
        var reached = walk.Reach(start);
        var unreachable = new List<EditedSpot>();

        foreach (var spot in spots)
        {
            if (spot.Type == SlotTypes.Tabletop) continue;

            var footprint = around.FootprintOf(spot.Type);
            var reach = spot.Type == SlotTypes.Wall ? WallFrontReach : FrontReach;
            var isReached = false;

            for (var x = footprint.MinX; x <= footprint.MaxX + 1e-9 && !isReached; x += Cell)
            {
                for (var z = footprint.MinZ - half - Cell / 2; z >= footprint.MinZ - half - reach && !isReached; z -= Cell)
                {
                    var (wx, wz) = Footprint.ToWorld(spot.Pose, x, z);

                    isReached = walk.IndexOf(wx, wz) is { } index && reached[index];
                }
            }

            if (!isReached) unreachable.Add(spot);
        }

        return unreachable;
    }

    private static FloorRect Grow(FloorRect r, double by) => new(r.MinX - by, r.MinZ - by, r.MaxX + by, r.MaxZ + by);

    /// <summary>The floor in squares of Cell, each open or blocked.</summary>
    private sealed class WalkMap
    {
        private readonly double _minX;
        private readonly double _minZ;
        private readonly int _columns;
        private readonly int _rows;
        private readonly bool[] _blocked;

        public WalkMap(double minX, double minZ, double maxX, double maxZ)
        {
            _minX = minX;
            _minZ = minZ;
            _columns = Math.Max(1, (int)Math.Ceiling((maxX - minX) / Cell));
            _rows = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / Cell));
            _blocked = new bool[_columns * _rows];
        }

        /// <summary>Blocks every square whose middle lies in the rectangle.</summary>
        public void Block(FloorRect area)
        {
            foreach (var index in Squares(area)) _blocked[index] = true;
        }

        public int? IndexOf(double x, double z)
        {
            var c = (int)Math.Floor((x - _minX) / Cell);
            var r = (int)Math.Floor((z - _minZ) / Cell);

            return c < 0 || r < 0 || c >= _columns || r >= _rows ? null : r * _columns + c;
        }

        public List<int> FreeIn(IEnumerable<FloorRect> areas)
        {
            var free = new List<int>();

            foreach (var area in areas)
            {
                foreach (var index in Squares(area))
                {
                    if (!_blocked[index]) free.Add(index);
                }
            }

            return free;
        }

        /// <summary>The open squares of the biggest open area.</summary>
        public List<int> Largest()
        {
            var seen = new bool[_blocked.Length];
            var best = new List<int>();

            for (var i = 0; i < _blocked.Length; i++)
            {
                if (_blocked[i] || seen[i]) continue;

                var area = Fill(new[] { i }, seen);

                if (area.Count > best.Count) best = area;
            }

            return best;
        }

        public bool[] Reach(IEnumerable<int> start)
        {
            var seen = new bool[_blocked.Length];

            Fill(start, seen);

            return seen;
        }

        private List<int> Fill(IEnumerable<int> start, bool[] seen)
        {
            var filled = new List<int>();
            var queue = new Queue<int>();

            foreach (var index in start)
            {
                if (_blocked[index] || seen[index]) continue;

                seen[index] = true;
                queue.Enqueue(index);
            }

            while (queue.Count > 0)
            {
                var index = queue.Dequeue();
                var c = index % _columns;
                var r = index / _columns;

                filled.Add(index);

                if (c > 0) Visit(index - 1);
                if (c < _columns - 1) Visit(index + 1);
                if (r > 0) Visit(index - _columns);
                if (r < _rows - 1) Visit(index + _columns);
            }

            return filled;

            void Visit(int next)
            {
                if (_blocked[next] || seen[next]) return;

                seen[next] = true;
                queue.Enqueue(next);
            }
        }

        private IEnumerable<int> Squares(FloorRect area)
        {
            var c0 = Math.Max(0, (int)Math.Ceiling((area.MinX - _minX) / Cell - 0.5));
            var c1 = Math.Min(_columns - 1, (int)Math.Floor((area.MaxX - _minX) / Cell - 0.5));
            var r0 = Math.Max(0, (int)Math.Ceiling((area.MinZ - _minZ) / Cell - 0.5));
            var r1 = Math.Min(_rows - 1, (int)Math.Floor((area.MaxZ - _minZ) / Cell - 0.5));

            for (var r = r0; r <= r1; r++)
            {
                for (var c = c0; c <= c1; c++) yield return r * _columns + c;
            }
        }
    }
}
