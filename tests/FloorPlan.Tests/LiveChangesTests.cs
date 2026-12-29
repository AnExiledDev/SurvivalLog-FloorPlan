using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Going live with only what changed: one moved spot touches its own row and spot, and the one-piece spots come and go
/// without disturbing each other or the layouts.
/// </summary>
public class LiveChangesTests
{
    private static readonly Pose At = new(1, 0, 2, 0, 90, 0);

    private static SlotRow? Game(string name) => name switch
    {
        "HomeBuildingPos12" => new SlotRow(1012, name, SlotTypes.Small, Floors.Ground, 3),
        "HomeBuildingPos13" => new SlotRow(1013, name, SlotTypes.Medium, Floors.Ground, 3),
        "HomeBuildingPos40" => new SlotRow(1040, name, SlotTypes.Wall, Floors.Ground, 3),
        _ => null,
    };

    private static FloorLayout Layout()
    {
        var layout = new FloorLayout(Homes.WageSlave);

        layout.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Small, Floors.Ground, 3, At));
        layout.Put(new EditedSpot("HomeBuildingPos13", false, SlotTypes.Medium, Floors.Ground, 3, At));
        layout.Put(new EditedSpot("HomeBuildingPos40", false, SlotTypes.Wall, Floors.Ground, 3, At));
        layout.Add(SlotTypes.Large, Floors.Ground, 2, At);
        layout.Add(SlotTypes.Bed, Floors.Upstairs, 4, At);

        return layout;
    }

    private static RowPlan Plan(FloorLayout layout) => LiveRows.Plan(new[] { layout }, Game);

    private static Dictionary<string, EditedSpot> Placed(FloorLayout layout) => layout.Spots.ToDictionary(s => s.Name);

    [Fact]
    public void One_resized_spot_touches_one_row()
    {
        var layout = Layout();
        var before = Plan(layout);

        layout.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Large, Floors.Ground, 3, At));

        var diff = LiveChanges.Rows(before, Plan(layout));

        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Large, Floors.Ground, 3) }, diff.Write);
        Assert.Empty(diff.Restore);
        Assert.Empty(diff.Remove);
        Assert.Empty(diff.Add);
    }

    [Fact]
    public void One_resized_new_spot_writes_its_own_row_again()
    {
        var layout = Layout();
        var before = Plan(layout);

        layout.Put(layout.Find("FloorPlan_wage-slave_01")! with { Type = SlotTypes.Small });

        var diff = LiveChanges.Rows(before, Plan(layout));

        Assert.Equal(new[] { new SlotRow(9_001_001, "FloorPlan_wage-slave_01", SlotTypes.Small, Floors.Ground, 2) }, diff.Write);
        Assert.Empty(diff.Restore);
        Assert.Empty(diff.Remove);
        Assert.Empty(diff.Add);
    }

    [Fact]
    public void A_spot_moved_on_its_floor_touches_no_row_and_one_spot()
    {
        var layout = Layout();
        var rows = Plan(layout);
        var placed = Placed(layout);
        var moved = layout.Find("FloorPlan_wage-slave_01")! with { Pose = new Pose(3, 0, 4, 0, 180, 0) };

        layout.Put(moved);

        Assert.True(LiveChanges.Rows(rows, Plan(layout)).IsEmpty);

        var spots = LiveChanges.Spots(placed, layout.Spots);

        Assert.Equal(new[] { moved }, spots.Placed);
        Assert.Empty(spots.Gone);
    }

    [Fact]
    public void Taking_a_spot_out_puts_back_only_that_one()
    {
        var layout = Layout();
        var rows = Plan(layout);
        var placed = Placed(layout);

        layout.Remove("HomeBuildingPos13");
        layout.Remove("FloorPlan_wage-slave_02");

        var diff = LiveChanges.Rows(rows, Plan(layout));
        var spots = LiveChanges.Spots(placed, layout.Spots);

        Assert.Equal(new[] { "HomeBuildingPos13" }, diff.Restore);
        Assert.Equal(new[] { 9_001_002 }, diff.Remove.Select(r => r.Id));
        Assert.Empty(diff.Write);
        Assert.Empty(diff.Add);
        Assert.Equal(new[] { "FloorPlan_wage-slave_02", "HomeBuildingPos13" }, spots.Gone);
        Assert.Empty(spots.Placed);
    }

    [Fact]
    public void A_new_spot_adds_only_its_row()
    {
        var layout = Layout();
        var rows = Plan(layout);

        layout.Add(SlotTypes.Small, Floors.Basement, 1, At);

        var diff = LiveChanges.Rows(rows, Plan(layout));

        Assert.Equal(new[] { new SlotRow(9_001_003, "FloorPlan_wage-slave_03", SlotTypes.Small, Floors.Basement, 1) }, diff.Add);
        Assert.Empty(diff.Write);
        Assert.Empty(diff.Restore);
        Assert.Empty(diff.Remove);
    }

    [Fact]
    public void A_fresh_table_gets_every_row_of_the_plan()
    {
        var plan = Plan(Layout());
        var empty = new RowPlan(new List<SlotRow>(), new List<SlotRow>());
        var diff = LiveChanges.Rows(empty, plan);

        Assert.Equal(plan.Added, diff.Add);
        Assert.Equal(plan.Changed, diff.Write);
    }

    [Fact]
    public void Spots_saved_before_the_update_read_back_with_the_same_rows_and_places()
    {
        // A file as the last release wrote it: one changed game spot and one new spot.
        const string saved = """
            {
              "format": 1,
              "home": "wage-slave",
              "playerSelectId": 1,
              "highestNumber": 1,
              "spots": [
                { "name": "HomeBuildingPos12", "original": "HomeBuildingPos12", "type": 2, "map": 1, "room": 3, "position": [1.25, 0, -2.5], "rotation": [0, 90, 0] },
                { "name": "FloorPlan_wage-slave_01", "type": 3, "map": 101, "room": 0, "position": [4, -38.65, 7.5], "rotation": [0, 180, 0] }
              ]
            }
            """;
        var read = LayoutFile.Read(saved);
        var layout = new FloorLayout(Homes.WageSlave, read.Spots, read.HighestNumber);
        var plan = Plan(layout);

        Assert.Null(read.Error);
        Assert.Equal(new[] { new SlotRow(9_001_001, "FloorPlan_wage-slave_01", SlotTypes.Large, Floors.Basement, 0) }, plan.Added);
        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Medium, Floors.Ground, 3) }, plan.Changed);
        Assert.Equal(new Pose(1.25, 0, -2.5, 0, 90, 0), layout.Find("HomeBuildingPos12")!.Pose);
        Assert.Equal(new Pose(4, -38.65, 7.5, 0, 180, 0), layout.Find("FloorPlan_wage-slave_01")!.Pose);
        Assert.True(LiveChanges.Spots(Placed(layout), layout.Spots).IsEmpty);
    }

    private static FreeSpot Free(double x, Surface surface = Surface.Wall, int type = SlotTypes.Small) =>
        new(Homes.Veteran.Key, type, Floors.Ground, surface, new Pose(x, 1.5, 2, 0, 90, 0));

    [Fact]
    public void Adding_and_removing_a_one_piece_spot_leaves_the_others_alone()
    {
        var rows = new FreeRows();
        var first = rows.Add("a", Free(1), _ => false)!;
        var second = rows.Add("b", Free(2), _ => false)!;
        var third = rows.Add("c", Free(3), _ => false)!;

        Assert.Equal(second, rows.Remove("b"));
        Assert.Equal(new[] { first, third }, rows.Rows.OrderBy(r => r.Id));

        var fourth = rows.Add("d", Free(4), _ => false)!;

        Assert.Equal(new[] { first, third, fourth }, rows.Rows.OrderBy(r => r.Id));
        Assert.Null(rows.Remove("b"));
    }

    [Fact]
    public void One_piece_spot_ids_clash_with_nothing()
    {
        var rows = new FreeRows();
        var taken = new HashSet<int> { FreeRows.FirstId, FreeRows.FirstId + 1 };
        var row = rows.Add("a", Free(1), taken.Contains)!;

        Assert.Equal(FreeRows.FirstId + 2, row.Id);
        Assert.True(row.Id > LiveRows.IdOf(Homes.Veteran, "FloorPlan_veteran_999"));
        Assert.True(FreeRows.LastId < 9_500_000);
        Assert.Null(rows.Add("a", Free(5), _ => false));
    }

    [Fact]
    public void One_piece_rows_hang_on_walls_and_ceilings_as_wall_rows_in_any_room()
    {
        var rows = new FreeRows();

        Assert.Equal(new SlotRow(FreeRows.FirstId, "w", SlotTypes.Wall, Floors.Ground, 0), rows.Add("w", Free(1, Surface.Wall, SlotTypes.Medium), _ => false));
        Assert.Equal(SlotTypes.Wall, rows.Add("c", Free(1, Surface.Ceiling, SlotTypes.Small), _ => false)!.Type);
        Assert.Equal(SlotTypes.Large, rows.Add("f", Free(1, Surface.Floor, SlotTypes.Large), _ => false)!.Type);
    }

    [Fact]
    public void One_piece_spots_are_not_game_spots()
    {
        var name = FreeSpotName.Write(Free(1));

        Assert.False(LiveRows.IsGameSpot(name));
        Assert.False(LiveRows.IsOurs(name));
        Assert.Null(LiveRows.IdOf(Homes.Veteran, name));
    }
}
