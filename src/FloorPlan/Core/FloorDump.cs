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

/// <summary>Something a new spot must keep clear of: a door, a tower, a place packages are put down, or a placed piece of furniture.</summary>
public sealed record DumpObstacle(string Name, string Kind, double Y, double[] Quad);

/// <summary>
/// The parts of a floor dump that need no game: which floor to look over, the floor a spot covers, and the JSON for
/// the spots and obstacles. A floor dump is a developer's tool for planning a home's spots from evidence; the game's
/// colliders, the walkable floor and the camera are added by the adapter.
/// </summary>
public static class FloorDump
{
    /// <summary>How far past the floor's outermost spots the dump looks, in meters.</summary>
    public const double Margin = 3.0;

    /// <summary>The size of a square the game's colliders are probed on, in meters.</summary>
    public const double CellStep = 0.25;

    /// <summary>How many dumps are kept; older ones are deleted.</summary>
    public const int Keep = 10;

    /// <summary>How far past a door's thin sides the floor is kept clear, in meters.</summary>
    public const double DoorClearance = 1.0;

    public const string Door = "Door";
    public const string Defense = "Defense";
    public const string Unload = "Unload";
    public const string Furniture = "Furniture";

    /// <summary>
    /// The floor a spot of that type covers around its point, on its own axes. Measured from the game's spot boxes:
    /// every box of a type is the same size, and a wall spot's box stands in front of its point.
    /// </summary>
    public static Footprint FootprintOf(int type) => type switch
    {
        SlotTypes.Small => new Footprint(-0.5, -0.5, 0.5, 0.5),
        SlotTypes.Medium => new Footprint(-1, -0.5, 1, 0.5),
        SlotTypes.Large => new Footprint(-1, -1, 1, 1),
        SlotTypes.Wall => new Footprint(-1, -0.15, 1, 0),
        SlotTypes.Tabletop => new Footprint(-0.25, -0.25, 0.25, 0.25),
        SlotTypes.Bed => new Footprint(-1, -1.5, 1, 1.5),
        SlotTypes.Door or SlotTypes.Window => new Footprint(-1, -0.5, 1, 0.5),
        SlotTypes.Defense => new Footprint(-0.35, -0.35, 0.35, 0.35),
        _ => new Footprint(-0.5, -0.5, 0.5, 0.5),
    };

    /// <summary>A door's box grown on its thin sides, so the way through it stays clear.</summary>
    public static Footprint DoorArea(Footprint door, double clearance)
    {
        var reach = double.IsNaN(clearance) ? 0 : Math.Max(0, clearance);

        return door.MaxZ - door.MinZ <= door.MaxX - door.MinX
            ? door with { MinZ = door.MinZ - reach, MaxZ = door.MaxZ + reach }
            : door with { MinX = door.MinX - reach, MaxX = door.MaxX + reach };
    }

    /// <summary>The four corners of a box at that pose, as x and z in order around it.</summary>
    public static double[] Quad(Footprint box, Pose pose)
    {
        var quad = new double[8];
        var corners = new[] { (box.MinX, box.MinZ), (box.MaxX, box.MinZ), (box.MaxX, box.MaxZ), (box.MinX, box.MaxZ) };

        for (var i = 0; i < 4; i++) (quad[i * 2], quad[i * 2 + 1]) = Footprint.ToWorld(pose, corners[i].Item1, corners[i].Item2);

        return quad;
    }

    /// <summary>A square of that half size around a point.</summary>
    public static double[] Square(double x, double z, double half) => new[] { x - half, z - half, x + half, z - half, x + half, z + half, x - half, z + half };

    /// <summary>One area for each known floor with spots: around all its spots, with the height its floor-standing spots stand at.</summary>
    public static List<DumpArea> Areas(IReadOnlyList<GameSpot> spots, double margin)
    {
        var areas = new List<DumpArea>();

        foreach (var floor in spots.Where(s => Floors.IsKnown(s.Map)).GroupBy(s => s.Map).OrderBy(g => g.Key))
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

    /// <summary>The doors and towers among the spots, as obstacles.</summary>
    public static List<DumpObstacle> SpotObstacles(IEnumerable<GameSpot> spots)
    {
        var obstacles = new List<DumpObstacle>();

        foreach (var spot in spots)
        {
            if (spot.Type == SlotTypes.Door) obstacles.Add(new DumpObstacle(spot.Name, Door, spot.Pose.Y, Quad(DoorArea(FootprintOf(SlotTypes.Door), DoorClearance), spot.Pose)));
            else if (spot.Type == SlotTypes.Defense) obstacles.Add(new DumpObstacle(spot.Name, Defense, spot.Pose.Y, Quad(FootprintOf(SlotTypes.Defense), spot.Pose)));
        }

        return obstacles;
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
    /// The game-free half of one floor's dump, as properties of an object already open: the area, the spots of that
    /// floor with the floor they cover, and the obstacles within a meter of its height.
    /// </summary>
    public static void WriteFloor(Utf8JsonWriter json, DumpArea area, IEnumerable<GameSpot> spots, IEnumerable<DumpObstacle> obstacles)
    {
        json.WriteNumber("map", area.Map);
        json.WriteString("label", Floors.Label(area.Map));
        Numbers(json, "area", area.MinX, area.MinZ, area.MaxX, area.MaxZ);
        Number(json, "floorY", area.FloorY);

        json.WriteStartArray("spots");

        foreach (var spot in spots.Where(s => s.Map == area.Map))
        {
            json.WriteStartObject();
            json.WriteString("n", spot.Name);
            json.WriteNumber("t", spot.Type);
            json.WriteNumber("room", spot.Room);
            Numbers(json, "p", spot.Pose.X, spot.Pose.Y, spot.Pose.Z, spot.Pose.Ry);
            Numbers(json, "q", Quad(FootprintOf(spot.Type), spot.Pose));
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("obstacles");

        foreach (var obstacle in obstacles.Where(o => Math.Abs(o.Y - area.FloorY) < 1.0))
        {
            json.WriteStartObject();
            json.WriteString("n", obstacle.Name);
            json.WriteString("k", obstacle.Kind);
            Number(json, "y", obstacle.Y);
            Numbers(json, "q", obstacle.Quad);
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

    public static double Round(double value) => double.IsFinite(value) ? Math.Round(value, 3) : 0;
}
