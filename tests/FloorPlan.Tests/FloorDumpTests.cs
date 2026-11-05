using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A floor dump is read on the box to line the grid up with the rooms, so it has to cover every spot of each floor and
/// say, for every place a piece snaps to, what refused it by name.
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
    public void Cells_cover_the_whole_area()
    {
        var cells = new DumpArea(Floors.Ground, 0, 0, 1, 0.5, 0).Cells(0.25).ToList();

        Assert.Equal(5 * 3, cells.Count);
        Assert.Equal((0.125, 0.125), cells[0]);
        Assert.True(cells.Max(c => c.X) >= 1.0 && cells.Max(c => c.Z) >= 0.5);
    }

    [Fact]
    public void Every_square_the_piece_snaps_to_is_aimed_at_once_per_turn_and_the_one_on_a_table_names_it()
    {
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1.5, 0, 1.5, 0, 0, 0)) };
        var scene = new FreeScene(new[] { new FreeObstacle("table", ObstacleKind.Furniture, 0, FloorQuad.Square(3.5, 1.5, 0.5, 0)) }, Array.Empty<StandPoint>());
        var context = new FreeContext("student", SlotTypes.Small, null, spots, scene, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5);
        var area = new DumpArea(Floors.Ground, 0, 0, 5, 3, 0);

        var aims = FloorDump.Aims(context, area);

        foreach (var turn in Enumerable.Range(0, 4))
        {
            var poses = aims.Where(a => a.Turn == turn).Select(a => (a.Aim.Spot.Pose.X, a.Aim.Spot.Pose.Z)).ToList();

            Assert.Equal(poses.Count, poses.Distinct().Count());
            // The squares of this room are whole meters, so their centers are at halves.
            Assert.Contains((2.5, 1.5), poses);
            Assert.Contains((4.5, 2.5), poses);
        }

        var onTable = aims.Single(a => a.Turn == 0 && a.Aim.Spot.Pose.X == 3.5 && a.Aim.Spot.Pose.Z == 1.5);

        Assert.Equal(FreeProblem.Overlap, onTable.Aim.Verdict.Problem);
        Assert.Equal("table", onTable.Aim.Verdict.With);
        Assert.True(aims.Single(a => a.Turn == 0 && a.Aim.Spot.Pose.X == 1.5 && a.Aim.Spot.Pose.Z == 2.5).Aim.Verdict.IsOk);
    }

    [Fact]
    public void The_walk_checks_free_placement_does_not_run_are_still_written_down()
    {
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1.5, 0, 1.5, 0, 0, 0)) };
        var walk = new FakeWalk().Room(0.5, 0.5, 2.5, 2.5);
        var context = new FreeContext("student", SlotTypes.Small, null, spots, FreeScene.Empty, walk, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5);

        var aims = FloorDump.Aims(context, new DumpArea(Floors.Ground, 0, 0, 5, 3, 0));
        var offTheFloor = aims.Single(a => a.Turn == 0 && a.Aim.Spot.Pose.X == 4.5 && a.Aim.Spot.Pose.Z == 1.5);

        Assert.True(offTheFloor.Aim.Verdict.IsOk);
        Assert.NotNull(offTheFloor.Walk);
        Assert.NotEqual(FreeProblem.None, offTheFloor.Walk);
    }

    [Fact]
    public void The_written_floor_carries_the_refusal_and_what_caused_it()
    {
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1.5, 0, 1.5, 0, 0, 0)) };
        var scene = new FreeScene(new[] { new FreeObstacle("table", ObstacleKind.Furniture, 0, FloorQuad.Square(3.5, 1.5, 0.5, 0)) }, Array.Empty<StandPoint>());
        var context = new FreeContext("student", SlotTypes.Small, null, spots, scene, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5);
        var area = new DumpArea(Floors.Ground, 0, 0, 5, 3, 0);
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            FloorDump.WriteFloor(json, context, area, FloorDump.Aims(context, area));
            json.WriteEndObject();
        }

        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()));
        var root = doc.RootElement;

        Assert.Equal("Map1_Small_1", root.GetProperty("spots")[0].GetProperty("n").GetString());
        Assert.Equal("table", root.GetProperty("obstacles")[0].GetProperty("n").GetString());
        Assert.Equal(3, root.GetProperty("grids")[0].GetProperty("room").GetInt32());
        Assert.Contains(root.GetProperty("aims").EnumerateArray(), a => a.GetProperty("problem").GetString() == "Overlap" && a.GetProperty("with").GetString() == "table");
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
