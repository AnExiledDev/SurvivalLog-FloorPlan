using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// The grid a package placed freely snaps to on one room or floor: turned Theta whole degrees (0 to 89) from the world's
/// axes, its lines OffsetU and OffsetV meters along its own two axes from the world's origin, one square Step meters wide.
/// </summary>
public readonly record struct FreeGridFrame(int Theta, double OffsetU, double OffsetV, double Step)
{
    /// <summary>A point of the floor along the grid's own axes: u = x cos t - z sin t, v = x sin t + z cos t.</summary>
    public (double U, double V) ToGrid(double x, double z)
    {
        var angle = Theta * Math.PI / 180.0;
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);

        return (x * cos - z * sin, x * sin + z * cos);
    }

    public (double X, double Z) ToWorld(double u, double v) => Footprint.ToWorld(new Pose(0, 0, 0, 0, Theta, 0), u, v);
}

/// <summary>
/// Free placement's grid. Every room is laid out on the squares of its own spots: the grid takes the turn most of a
/// room's floor spots share and lines up its squares on their edges, so a package placed freely sits in line with the
/// game's own furniture. A room with no spots of its own takes its floor's grid.
/// </summary>
public static class FreeGrid
{
    /// <summary>One square is the size of a small (1 x 1) spot.</summary>
    public const double DefaultStep = 1.0;

    public const double MinStep = 0.1;
    public const double MaxStep = 1.0;

    /// <summary>How far from the floor clicked a spot's own floor height may be and still be taken for it.</summary>
    public const double FloorReach = 0.3;

    /// <summary>
    /// The grid of that room of that floor, from the floor standing spots given (the game's own, as it made them), with
    /// squares step meters wide. footprintOf gives each type's box around its spot's point.
    /// </summary>
    public static FreeGridFrame Frame(IReadOnlyList<GameSpot> spots, int map, int room, double step, Func<int, Footprint?> footprintOf)
    {
        step = ClampStep(step);

        var inRoom = new List<GameSpot>();
        var onFloor = new List<GameSpot>();

        foreach (var spot in spots)
        {
            if (spot.Map != map || !SlotTypes.StandsOnFloor(spot.Type)) continue;

            onFloor.Add(spot);

            if (room > 0 && spot.Room == room) inRoom.Add(spot);
        }

        var sample = inRoom.Count > 0 ? inRoom : onFloor;
        var theta = ThetaOf(sample);
        var stepCm = Cm(step);
        var residuesU = new Dictionary<int, int>();
        var residuesV = new Dictionary<int, int>();
        var frame = new FreeGridFrame(theta, 0, 0, step);

        foreach (var spot in sample)
        {
            if (footprintOf(spot.Type) is not { } footprint) continue;
            if (Mod(Degrees(spot.Pose.Ry) - theta, 90) != 0) continue;

            var (u, v) = frame.ToGrid(spot.Pose.X, spot.Pose.Z);
            var extents = Extents(footprint, TurnOf(spot.Pose.Ry, theta));

            Count(residuesU, Mod(Cm(u + extents.MinU), stepCm));
            Count(residuesV, Mod(Cm(v + extents.MinV), stepCm));
        }

        return frame with { OffsetU = ModeOf(residuesU) / 100.0, OffsetV = ModeOf(residuesV) / 100.0 };
    }

    public static double ClampStep(double step) => double.IsNaN(step) ? DefaultStep : Math.Clamp(step, MinStep, MaxStep);

    /// <summary>
    /// A type's box around its spot's point when the game's own box can't be measured: the sizes measured in game for
    /// small, medium, large and bed spots, and one square for anything else.
    /// </summary>
    public static Footprint DefaultFootprint(int type) => type switch
    {
        SlotTypes.Medium => new Footprint(-1, -0.5, 1, 0.5),
        SlotTypes.Large => new Footprint(-1, -1, 1, 1),
        SlotTypes.Bed => new Footprint(-1, -1.5, 1, 1.5),
        _ => new Footprint(-0.5, -0.5, 0.5, 0.5),
    };

    /// <summary>The turn most of the spots share, as whole degrees past a quarter turn; ties go to the smaller, none to 0.</summary>
    public static int ThetaOf(IEnumerable<GameSpot> spots)
    {
        var counts = new Dictionary<int, int>();

        foreach (var spot in spots) Count(counts, Mod(Degrees(spot.Pose.Ry), 90));

        return ModeOf(counts);
    }

    /// <summary>
    /// Where a box of that footprint (around its point, along its own axes), turned that many quarter turns on the grid,
    /// covers whole squares nearest the point clicked: its point and turn, to the centimeter and the degree. A box that
    /// leaves less than a whole square between it and a wall face (or reaches into the wall) is put flush with that face,
    /// as no square fits in what is left; a face that is not a wall's (the side of furniture) pulls the box in from half
    /// a square, so a walkway beside furniture can be left. walls are the faces of walls among faces; null takes them all.
    /// </summary>
    public static Pose Snap(FreeGridFrame grid, Footprint footprint, int turn, double x, double y, double z, FreeFaces faces = default, FreeFaces? walls = null)
    {
        var (cu, cv) = grid.ToGrid(x, z);
        var extents = Extents(footprint, turn);
        var wall = walls ?? faces;
        var u = Axis(cu, extents.MinU, extents.MaxU, grid.OffsetU, grid.Step, Reach(faces.LowU, wall.LowU, grid.Step), Reach(faces.HighU, wall.HighU, grid.Step));
        var v = Axis(cv, extents.MinV, extents.MaxV, grid.OffsetV, grid.Step, Reach(faces.LowV, wall.LowV, grid.Step), Reach(faces.HighV, wall.HighV, grid.Step));
        var (wx, wz) = grid.ToWorld(u, v);

        return FreeSpotName.Rounded(new Pose(wx, y, wz, 0, grid.Theta + 90 * Mod(turn, 4), 0));
    }

    /// <summary>How far a box reaches from its point along the grid's axes, turned that many quarter turns on it.</summary>
    public static (double MinU, double MaxU, double MinV, double MaxV) Extents(Footprint f, int turn) => Mod(turn, 4) switch
    {
        0 => (f.MinX, f.MaxX, f.MinZ, f.MaxZ),
        1 => (f.MinZ, f.MaxZ, -f.MaxX, -f.MinX),
        2 => (-f.MaxX, -f.MinX, -f.MaxZ, -f.MinZ),
        _ => (-f.MaxZ, -f.MinZ, f.MinX, f.MaxX),
    };

    /// <summary>The quarter turns on the grid nearest a spot turned ry degrees.</summary>
    public static int TurnOf(double ry, int theta) => Mod((int)Math.Round(Pose.Angle(ry - theta) / 90.0, MidpointRounding.AwayFromZero), 4);

    /// <summary>The quarter turn that has a box's front (its own forward) face the camera looking along that floor direction.</summary>
    public static int FacingCamera(int theta, double forwardX, double forwardZ)
    {
        if (forwardX * forwardX + forwardZ * forwardZ < 1e-9) return 0;

        var toward = Math.Atan2(-forwardX, -forwardZ) * 180.0 / Math.PI;

        return TurnOf(toward, theta);
    }

    /// <summary>
    /// The outline of a square half meters each way from its point at that pose, as four strips width meters wide just
    /// inside its sides, so squares side by side show a line between them and squares that overlap show both.
    /// </summary>
    public static List<FloorQuad> Outline(Pose pose, double half, double width) => Outline(pose, new Footprint(-half, -half, half, half), width);

    /// <summary>The same for a box of any size around the point, as a square cut off at a wall is.</summary>
    public static List<FloorQuad> Outline(Pose pose, Footprint box, double width)
    {
        var quads = new List<FloorQuad>();
        var half = Math.Min(box.MaxX - box.MinX, box.MaxZ - box.MinZ) / 2;

        if (half <= 0 || width <= 0) return quads;

        var w = Math.Min(width, half);

        quads.Add(FloorQuad.Of(new Footprint(box.MinX, box.MinZ, box.MaxX, box.MinZ + w), pose));
        quads.Add(FloorQuad.Of(new Footprint(box.MinX, box.MaxZ - w, box.MaxX, box.MaxZ), pose));
        quads.Add(FloorQuad.Of(new Footprint(box.MinX, box.MinZ + w, box.MinX + w, box.MaxZ - w), pose));
        quads.Add(FloorQuad.Of(new Footprint(box.MaxX - w, box.MinZ + w, box.MaxX, box.MaxZ - w), pose));

        return quads;
    }

    /// <summary>
    /// The floor height a spot placed there stands at: the height of the nearest floor standing spot of that floor within
    /// FloorReach of the floor clicked, so it sits where the game's own furniture does; else the floor clicked.
    /// </summary>
    public static double FloorY(double hitX, double hitY, double hitZ, IReadOnlyList<GameSpot> spots, int map)
    {
        var best = double.MaxValue;
        var y = hitY;

        foreach (var spot in spots)
        {
            if (spot.Map != map || !SlotTypes.StandsOnFloor(spot.Type) || Math.Abs(spot.Pose.Y - hitY) > FloorReach) continue;

            var dx = spot.Pose.X - hitX;
            var dz = spot.Pose.Z - hitZ;
            var distance = dx * dx + dz * dz;

            if (distance < best) (best, y) = (distance, spot.Pose.Y);
        }

        return y;
    }

    /// <summary>
    /// One axis of the snap: the box takes as many whole squares as its width rounds to (at least one), its near edge on a
    /// grid line, centered on the click as near as the lines allow, and the point sits where it does in the box. Then a
    /// box within its reach of the face on the low side (or into it) goes flush with it, else the same for the high side.
    /// </summary>
    private static double Axis(double click, double min, double max, double offset, double step, (double Face, double Reach)? low, (double Face, double Reach)? high)
    {
        var squares = Math.Max(1, (int)Math.Round((max - min) / step, MidpointRounding.AwayFromZero));
        var span = squares * step;
        var edge = offset + Math.Floor((click - span / 2 - offset) / step + 0.5) * step;
        var width = max - min;
        var from = edge + (span - width) / 2;

        if (low is { } l && from < l.Face + l.Reach) from = l.Face;
        else if (high is { } h && from + width > h.Face - h.Reach) from = h.Face - width;

        return from - min;
    }

    /// <summary>A gap this much short of a whole square still counts as one, so a piece on the grid stays where it is.</summary>
    public const double WholeSquareSlack = 0.01;

    /// <summary>How far a face pulls a box in: a wall's from just under a whole square, anything else's from half a square.</summary>
    private static (double Face, double Reach)? Reach(double? face, double? wall, double step)
    {
        if (face is not { } f) return null;

        return (f, wall is { } w && Math.Abs(w - f) < 1e-9 ? step - WholeSquareSlack : step / 2);
    }

    private static int Degrees(double angle)
    {
        var degrees = (int)Math.Round(Pose.Angle(angle), MidpointRounding.AwayFromZero);

        return degrees >= 360 ? 0 : degrees;
    }

    private static int Cm(double meters) => (int)Math.Round(meters * 100.0, MidpointRounding.AwayFromZero);

    private static int Mod(int value, int by) => (value % by + by) % by;

    private static void Count(Dictionary<int, int> counts, int key) => counts[key] = (counts.TryGetValue(key, out var n) ? n : 0) + 1;

    /// <summary>The key counted most often; ties go to the smaller key, and nothing counted to 0.</summary>
    private static int ModeOf(Dictionary<int, int> counts)
    {
        var best = 0;
        var bestCount = 0;

        foreach (var (key, count) in counts)
        {
            if (count > bestCount || count == bestCount && key < best) (best, bestCount) = (key, count);
        }

        return best;
    }
}
