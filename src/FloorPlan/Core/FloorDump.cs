using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace FloorPlan.Core;

/// <summary>A rectangle of one floor to look over for a floor dump, and the height of that floor.</summary>
public readonly record struct DumpArea(int Map, double MinX, double MinZ, double MaxX, double MaxZ, double FloorY)
{
    public int Columns(double step) => (int)Math.Floor((MaxX - MinX) / step) + 1;

    public int Rows(double step) => (int)Math.Floor((MaxZ - MinZ) / step) + 1;

    /// <summary>The centers of the squares of that size covering the area, row by row from its low corner.</summary>
    public IEnumerable<(double X, double Z)> Cells(double step)
    {
        var columns = Columns(step);
        var rows = Rows(step);

        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns; c++) yield return (MinX + (c + 0.5) * step, MinZ + (r + 0.5) * step);
        }
    }
}

/// <summary>Where free placement would put a piece aimed at that turn, its verdict, and what the unhooked walk checks would say (null without a walkable floor).</summary>
public sealed record DumpAim(int Turn, FreeAim Aim, FreeProblem? Walk);

/// <summary>
/// The parts of a floor dump that need no game: which floor to look over, every place free placement would put a
/// piece there with its verdict, and the JSON for them. A floor dump is a developer's tool for lining the grid up with
/// the rooms from evidence; the game's colliders, the walkable floor and the camera are added by the adapter.
/// </summary>
public static class FloorDump
{
    /// <summary>How far past the floor's outermost spots the dump looks, in meters.</summary>
    public const double Margin = 3.0;

    /// <summary>The size of a square the game's colliders are probed on, in meters.</summary>
    public const double CellStep = 0.25;

    /// <summary>How many dumps are kept; older ones are deleted.</summary>
    public const int Keep = 10;

    /// <summary>One area for each floor with spots: around all its spots, with the height its floor-standing spots stand at.</summary>
    public static List<DumpArea> Areas(IReadOnlyList<GameSpot> spots, double margin)
    {
        var areas = new List<DumpArea>();

        foreach (var floor in spots.GroupBy(s => s.Map).OrderBy(g => g.Key))
        {
            var all = floor.ToList();
            var standing = all.Where(s => SlotTypes.StandsOnFloor(s.Type)).ToList();
            var heights = (standing.Count > 0 ? standing : all).Select(s => s.Pose.Y).OrderBy(y => y).ToList();

            areas.Add(new DumpArea(
                floor.Key,
                all.Min(s => s.Pose.X) - margin,
                all.Min(s => s.Pose.Z) - margin,
                all.Max(s => s.Pose.X) + margin,
                all.Max(s => s.Pose.Z) + margin,
                heights[heights.Count / 2]));
        }

        return areas;
    }

    /// <summary>
    /// Free placement aimed at every square of the area at each of the four turns, once for each place a piece snaps
    /// to. Aims are half a grid square apart, so each square of every room's grid is aimed at. Nothing is moved over to a
    /// square next to it, so each square shows its own answer.
    /// </summary>
    public static List<DumpAim> Aims(FreeContext context, DumpArea area)
    {
        context = context with { Nudge = false };

        var step = Math.Max(0.05, context.Step / 2);
        var seen = new HashSet<(int, long, long)>();
        var aims = new List<DumpAim>();

        foreach (var (x, z) in area.Cells(step))
        {
            for (var turn = 0; turn < 4; turn++)
            {
                var aim = FreePlacement.Aim(context, area.Map, x, area.FloorY, z, turn);
                var pose = aim.Spot.Pose;

                if (!seen.Add((turn, (long)Math.Round(pose.X * 1000), (long)Math.Round(pose.Z * 1000)))) continue;

                var walk = context.Walk is { } mesh && aim.Verdict.Problem != FreeProblem.Outside ? FreeCheck.WalkChecks(aim.Piece, mesh, context.AgentRadius) : (FreeProblem?)null;

                aims.Add(new DumpAim(turn, aim, walk));
            }
        }

        return aims;
    }

    /// <summary>The dumps to delete so the newest keep stay. A dump's name is the time it was made, so names sort by age.</summary>
    public static List<string> ToDelete(IEnumerable<string> names, int keep)
    {
        var sorted = names.Distinct().OrderByDescending(n => n, StringComparer.Ordinal).ToList();

        return sorted.Skip(Math.Max(0, keep)).ToList();
    }

    /// <summary>The name of a dump made at that time.</summary>
    public static string Name(DateTime at) => at.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>
    /// The free placement half of one floor's dump, as properties of an object already open: the area, the spots with
    /// their boxes and stand points, what a piece must keep clear of, every room's grid, and every aim.
    /// </summary>
    public static void WriteFloor(Utf8JsonWriter json, FreeContext context, DumpArea area, IReadOnlyList<DumpAim> aims)
    {
        json.WriteNumber("map", area.Map);
        json.WriteString("label", Floors.Label(area.Map));
        Numbers(json, "area", area.MinX, area.MinZ, area.MaxX, area.MaxZ);
        Number(json, "floorY", area.FloorY);

        var box = context.FootprintOf(context.Type);

        json.WriteNumber("pieceType", context.Type);
        Numbers(json, "pieceBox", box.MinX, box.MinZ, box.MaxX, box.MaxZ);

        json.WriteStartArray("spots");

        foreach (var spot in context.Spots.Where(s => s.Map == area.Map))
        {
            json.WriteStartObject();
            json.WriteString("n", spot.Name);
            json.WriteNumber("t", spot.Type);
            json.WriteNumber("room", spot.Room);
            Numbers(json, "p", spot.Pose.X, spot.Pose.Y, spot.Pose.Z, spot.Pose.Ry);
            Quad(json, "q", FloorQuad.Of(context.FootprintOf(spot.Type), spot.Pose));

            if (context.StandOf(spot.Type, spot.Pose) is { } stand) Numbers(json, "s", stand.X, stand.Y, stand.Z);

            if (context.IsOpenAt != null) json.WriteBoolean("open", context.IsOpenAt(spot.Pose.X, spot.Pose.Y, spot.Pose.Z));

            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("obstacles");

        foreach (var obstacle in context.Scene.Obstacles.Where(o => Math.Abs(o.Y - area.FloorY) < 1.0))
        {
            json.WriteStartObject();
            json.WriteString("n", obstacle.Name);
            json.WriteString("k", obstacle.Kind.ToString());
            Number(json, "y", obstacle.Y);
            Quad(json, "q", obstacle.Area);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("stands");

        foreach (var stand in context.Scene.Stands.Where(s => Math.Abs(s.Y - area.FloorY) < 1.0))
        {
            json.WriteStartObject();
            json.WriteString("n", stand.Name);
            Numbers(json, "p", stand.X, stand.Y, stand.Z);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        var grids = new SortedDictionary<int, FreeGridFrame>();

        foreach (var room in context.Spots.Where(s => s.Map == area.Map).Select(s => s.Room).Distinct())
        {
            grids[room] = FreeGrid.Frame(context.Spots, area.Map, room, context.Step, type => context.FootprintOf(type));
        }

        foreach (var aim in aims) grids.TryAdd(aim.Aim.Spot.Room, aim.Aim.Grid);

        if (context.Shape is { } shape)
        {
            json.WriteStartArray("walls");

            foreach (var wall in shape.Boxes(area.Map, area.FloorY))
            {
                json.WriteStartObject();
                json.WriteString("n", wall.Name);
                json.WriteBoolean("wall", FreeWalls.IsWall(wall, area.FloorY));
                Numbers(json, "y", wall.MinY, wall.MaxY);
                Quad(json, "q", wall.Area);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        json.WriteStartArray("grids");

        foreach (var (room, grid) in grids)
        {
            json.WriteStartObject();
            json.WriteNumber("room", room);
            json.WriteNumber("theta", grid.Theta);
            Number(json, "u", grid.OffsetU);
            Number(json, "v", grid.OffsetV);
            Number(json, "step", grid.Step);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("aims");

        foreach (var (turn, aim, walk) in aims)
        {
            json.WriteStartObject();
            json.WriteNumber("turn", turn);
            json.WriteNumber("room", aim.Spot.Room);
            Numbers(json, "p", aim.Spot.Pose.X, aim.Spot.Pose.Y, aim.Spot.Pose.Z, aim.Spot.Pose.Ry);
            Quad(json, "q", aim.Verdict.Area);
            json.WriteString("problem", aim.Verdict.Problem.ToString());
            Numbers(json, "g", aim.Grid.OffsetU, aim.Grid.OffsetV);

            if (aim.Verdict.With is { } with) json.WriteString("with", with);

            if (aim.Verdict.Gaps.Count > 0) json.WriteNumber("gaps", aim.Verdict.Gaps.Count);

            if (aim.Piece.Stand is { } stand) Numbers(json, "s", stand.X, stand.Y, stand.Z);

            if (walk is { } w) json.WriteString("walk", w.ToString());

            json.WriteEndObject();
        }

        json.WriteEndArray();
    }

    /// <summary>A number to the millimeter, which is finer than anything the dump is read for.</summary>
    public static void Number(Utf8JsonWriter json, string name, double value) => json.WriteNumber(name, Round(value));

    public static void Numbers(Utf8JsonWriter json, string name, params double[] values)
    {
        json.WriteStartArray(name);

        foreach (var value in values) json.WriteNumberValue(Round(value));

        json.WriteEndArray();
    }

    /// <summary>A quad as its four corners' x and z, in order around it.</summary>
    public static void Quad(Utf8JsonWriter json, string name, FloorQuad quad) =>
        Numbers(json, name, quad.A.X, quad.A.Z, quad.B.X, quad.B.Z, quad.C.X, quad.C.Z, quad.D.X, quad.D.Z);

    public static double Round(double value) => double.IsFinite(value) ? Math.Round(value, 3) : 0;
}
