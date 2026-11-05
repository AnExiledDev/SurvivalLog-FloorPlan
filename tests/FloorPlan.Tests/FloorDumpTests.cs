using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A floor dump is read on the box to plan a home's spots, so it has to cover every spot of each floor, draw each spot
/// over the floor it really covers, and name what new spots must keep clear of.
/// </summary>
public class FloorDumpTests
{
    private static readonly GameSpot[] Home =
    {
        new("a", SlotTypes.Small, Floors.Ground, 3, new Pose(1, 0.02, 1, 0, 0, 0)),
        new("b", SlotTypes.Large, Floors.Ground, 3, new Pose(6, 0.02, 4, 0, 90, 0)),
        new("door", SlotTypes.Door, Floors.Ground, 3, new Pose(-2, 1.0, 2, 0, 0, 0)),
        new("up", SlotTypes.Small, Floors.Upstairs, 5, new Pose(2, 3.5, 2, 0, 0, 0)),
    };

    [Fact]
    public void Each_floor_gets_an_area_around_all_its_spots_at_the_height_its_furniture_stands_at()
    {
        var areas = FloorDump.Areas(Home, 3.0);

        Assert.Equal(new[] { Floors.Ground, Floors.Upstairs }, areas.Select(a => a.Map).ToArray());

        var ground = areas[0];

        Assert.Equal((-5.0, -2.0, 9.0, 7.0), (ground.MinX, ground.MinZ, ground.MaxX, ground.MaxZ));
        // The door sits up in its wall; the floor is where the furniture spots stand.
        Assert.Equal(0.02, ground.FloorY, 6);
        Assert.Equal(3.5, areas[1].FloorY, 6);
    }

    [Fact]
    public void Spots_on_a_floor_the_game_does_not_know_get_no_area()
    {
        var spots = Home.Append(new GameSpot("yard", SlotTypes.Small, 7, 0, new Pose(40, 0, 40, 0, 0, 0))).ToArray();

        Assert.DoesNotContain(FloorDump.Areas(spots, 3.0), a => a.Map == 7);
    }

    [Fact]
    public void Cells_cover_the_whole_area()
    {
        var cells = new DumpArea(Floors.Ground, 0, 0, 1, 0.5, 0).Cells(0.25).ToList();

        Assert.Equal(5 * 3, cells.Count);
        Assert.Equal((0.125, 0.125), cells[0]);
        Assert.True(cells.Max(c => c.X) >= 1.0 && cells.Max(c => c.Z) >= 0.5);
    }

    [Fact]
    public void A_turned_medium_spot_covers_two_meters_along_the_world_z()
    {
        // A medium spot is two meters along its own x; a quarter turn lays that along the world's z.
        var quad = FloorDump.Quad(FloorDump.FootprintOf(SlotTypes.Medium), new Pose(10, 0, 20, 0, 90, 0));
        var xs = new[] { quad[0], quad[2], quad[4], quad[6] };
        var zs = new[] { quad[1], quad[3], quad[5], quad[7] };

        Assert.Equal(1.0, xs.Max() - xs.Min(), 6);
        Assert.Equal(2.0, zs.Max() - zs.Min(), 6);
        Assert.Equal(10.0, xs.Average(), 6);
        Assert.Equal(20.0, zs.Average(), 6);
    }

    [Fact]
    public void A_doorway_is_kept_clear_a_meter_past_both_thin_sides_but_not_along_the_wall()
    {
        var door = FloorDump.SpotObstacles(Home).Single(o => o.Name == "door");
        var xs = new[] { door.Quad[0], door.Quad[2], door.Quad[4], door.Quad[6] };
        var zs = new[] { door.Quad[1], door.Quad[3], door.Quad[5], door.Quad[7] };

        Assert.Equal(FloorDump.Door, door.Kind);
        Assert.Equal(2.0, xs.Max() - xs.Min(), 6);
        Assert.Equal(3.0, zs.Max() - zs.Min(), 6);
    }

    [Fact]
    public void Only_doors_and_towers_among_the_spots_are_obstacles()
    {
        var spots = Home.Append(new GameSpot("tower", SlotTypes.Defense, Floors.Ground, 3, new Pose(0, 0, 0, 0, 0, 0))).ToArray();

        Assert.Equal(new[] { "door", "tower" }, FloorDump.SpotObstacles(spots).Select(o => o.Name).OrderBy(n => n).ToArray());
    }

    [Fact]
    public void The_written_floor_has_its_spots_and_only_the_obstacles_at_its_height()
    {
        var area = FloorDump.Areas(Home, 3.0)[0];
        var obstacles = new[]
        {
            new DumpObstacle("sofa", FloorDump.Furniture, 0.02, FloorDump.Square(1, 1, 0.5)),
            new DumpObstacle("upstairs bed", FloorDump.Furniture, 3.5, FloorDump.Square(2, 2, 0.5)),
        };
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            FloorDump.WriteFloor(json, area, Home, obstacles);
            json.WriteEndObject();
        }

        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        var root = doc.RootElement;

        Assert.Equal("1F", root.GetProperty("label").GetString());
        Assert.Equal(new[] { "a", "b", "door" }, root.GetProperty("spots").EnumerateArray().Select(s => s.GetProperty("n").GetString()).ToArray());
        Assert.Equal(8, root.GetProperty("spots")[1].GetProperty("q").GetArrayLength());
        Assert.Equal(new[] { "sofa" }, root.GetProperty("obstacles").EnumerateArray().Select(o => o.GetProperty("n").GetString()).ToArray());
        Assert.Equal("Furniture", root.GetProperty("obstacles")[0].GetProperty("k").GetString());
    }

    [Fact]
    public void Only_the_newest_dumps_are_kept()
    {
        var names = Enumerable.Range(1, 12).Select(d => FloorDump.Name(new DateTime(2026, 11, d, 8, 0, 0))).ToList();

        var gone = FloorDump.ToDelete(names, 10);

        Assert.Equal(new[] { "20261102-080000", "20261101-080000" }, gone.ToArray());
        Assert.Empty(FloorDump.ToDelete(names.Take(3), 10));
    }
}
