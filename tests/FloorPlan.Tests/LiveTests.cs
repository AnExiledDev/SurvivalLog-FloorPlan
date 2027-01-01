using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>Spots going live: their rows in the game's table, the points that follow a moved spot, and the furniture on them.</summary>
public class LiveRowsTests
{
    private static readonly Pose At = new(1, 0, 2, 0, 90, 0);

    private static SlotRow? Game(string name) => name switch
    {
        "HomeBuildingPos12" => new SlotRow(1012, name, SlotTypes.Small, Floors.Ground, 3),
        "HomeBuildingPos40" => new SlotRow(1040, name, SlotTypes.Wall, Floors.Ground, 3),
        "HomeBuildingPos99" => new SlotRow(1099, name, SlotTypes.Door, Floors.Ground, 3),
        _ => null,
    };

    [Fact]
    public void Only_spots_the_game_made_count_as_game_spots()
    {
        // Package Bank adds and removes its own spots where house furniture stood; a layout must never list, move or copy them.
        Assert.True(LiveRows.IsGameSpot("HomeBuildingPos12"));
        Assert.False(LiveRows.IsGameSpot("FloorPlan_wage-slave_01"));
        Assert.False(LiveRows.IsGameSpot("PackageBank_Fixture_1203"));
    }

    [Fact]
    public void New_spots_of_every_home_get_rows_with_ids_fixed_by_home_and_number()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var warehouse = new FloorLayout(Homes.WarehouseManager);

        wage.Add(SlotTypes.Large, Floors.Basement, 5, At);
        wage.Add(SlotTypes.Bed, Floors.Upstairs, 7, At);
        warehouse.Add(SlotTypes.Small, Floors.Ground, 2, At);

        var plan = LiveRows.Plan(new[] { wage, warehouse }, Game);

        Assert.Equal(new[]
        {
            new SlotRow(9_001_001, "FloorPlan_wage-slave_01", SlotTypes.Large, Floors.Basement, 5),
            new SlotRow(9_001_002, "FloorPlan_wage-slave_02", SlotTypes.Bed, Floors.Upstairs, 7),
            new SlotRow(9_003_001, "FloorPlan_warehouse-manager_01", SlotTypes.Small, Floors.Ground, 2),
        }, plan.Added);
        Assert.Empty(plan.Changed);
    }

    [Fact]
    public void A_resized_game_spot_keeps_its_id_and_takes_the_new_size_floor_and_room()
    {
        var layout = new FloorLayout(Homes.WageSlave);

        layout.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Large, Floors.Basement, 9, At));

        var plan = LiveRows.Plan(new[] { layout }, Game);

        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Large, Floors.Basement, 9) }, plan.Changed);
    }

    [Fact]
    public void A_spot_name_the_lighthouse_shares_takes_only_the_loaded_home_s_change()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var lighthouse = new FloorLayout(Homes.Lighthouse);

        wage.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Large, Floors.Basement, 9, At));
        wage.Add(SlotTypes.Small, Floors.Ground, 1, At);
        lighthouse.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Small, Floors.Ground, 2, At));
        lighthouse.Add(SlotTypes.Small, Floors.LampRoom, 1, At);

        var layouts = new[] { wage, lighthouse };
        var there = LiveRows.Plan(layouts, Game, Homes.Lighthouse);
        var home = LiveRows.Plan(layouts, Game, Homes.WageSlave);

        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Small, Floors.Ground, 2) }, there.Changed);
        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Large, Floors.Basement, 9) }, home.Changed);
        Assert.Equal(home.Changed, LiveRows.Plan(layouts, Game).Changed);

        // New spots have names and ids of their own, so they are in whichever home is loaded.
        Assert.Equal(new[] { 9_001_001, 9_010_001 }, there.Added.Select(row => row.Id).ToArray());
        Assert.Equal(there.Added, home.Added);
    }

    [Fact]
    public void No_home_s_new_spots_reach_the_one_piece_spots_ids()
    {
        foreach (var home in Homes.All)
        {
            var last = LiveRows.IdOf(home, FloorLayout.NewNamePrefix + home.Key + "_" + FloorLayout.MaxNumber);

            Assert.NotNull(last);
            Assert.InRange(last!.Value, LiveRows.FirstId, FreeRows.FirstId - 1);
        }
    }

    [Fact]
    public void Furniture_on_another_home_s_new_spot_has_no_spot_here()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var lighthouse = new FloorLayout(Homes.Lighthouse);
        var name = wage.Add(SlotTypes.Small, Floors.Ground, 1, At)!;
        var own = lighthouse.Add(SlotTypes.Small, Floors.Ground, 1, At)!;

        Assert.True(LiveRows.IsElsewhere(name, lighthouse));
        Assert.False(LiveRows.IsElsewhere(name, wage));
        Assert.False(LiveRows.IsElsewhere(own, lighthouse));
        Assert.False(LiveRows.IsElsewhere("HomeBuildingPos12", lighthouse));
        Assert.False(LiveRows.IsElsewhere(name, null));
    }

    [Fact]
    public void Furniture_on_spots_from_before_the_home_had_its_own_layout_keeps_them()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var veteran = new FloorLayout(Homes.Veteran);
        var used = wage.Add(SlotTypes.Large, Floors.Ground, 4, At)!;
        var unused = wage.Add(SlotTypes.Small, Floors.Ground, 1, At)!;
        var own = veteran.Add(SlotTypes.Small, Floors.Ground, 1, At)!;
        var layouts = new[] { wage, veteran };
        var saved = new[] { used, null, used, own, "HomeBuildingPos12", "FloorPlan_student_05" };

        var strays = LiveRows.Strays(saved, veteran, layouts);

        Assert.Equal(new[] { wage.Find(used)! }, strays);

        veteran.Adopt(strays);

        Assert.False(LiveRows.IsElsewhere(used, veteran));
        Assert.True(LiveRows.IsElsewhere(unused, veteran));
        Assert.Empty(LiveRows.Strays(saved, veteran, layouts));
        Assert.Empty(LiveRows.Strays(saved, wage, new[] { wage }));

        // A spot in two layouts is one row.
        var ids = LiveRows.Plan(layouts, Game, Homes.Veteran).Added.Select(row => row.Id).ToArray();

        Assert.Equal(new[] { 9_001_001, 9_001_002, 9_004_001 }, ids);
    }

    [Fact]
    public void A_game_spot_takes_only_the_change_from_the_loaded_home_s_own_layout()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var veteran = new FloorLayout(Homes.Veteran);

        // Made in 0.8.5 by a Veteran living in the Wage Slave's home.
        veteran.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Large, Floors.Basement, 9, At));

        var layouts = new[] { wage, veteran };

        Assert.Empty(LiveRows.Plan(layouts, Game, Homes.WageSlave).Changed);

        wage.Put(new EditedSpot("HomeBuildingPos12", false, SlotTypes.Small, Floors.Ground, 2, At));

        Assert.Equal(new[] { new SlotRow(1012, "HomeBuildingPos12", SlotTypes.Small, Floors.Ground, 2) }, LiveRows.Plan(layouts, Game, Homes.WageSlave).Changed);
    }

    [Fact]
    public void A_save_s_spots_are_given_out_once_and_only_after_it_is_loaded()
    {
        var saved = new SavedSpots();

        saved.Read(new[] { "FloorPlan_veteran_03" });

        Assert.Empty(saved.Take());

        saved.Loaded();

        Assert.Equal(new[] { "FloorPlan_veteran_03" }, saved.Take());
        Assert.Empty(saved.Take());
    }

    [Fact]
    public void A_save_s_spots_never_reach_the_next_game()
    {
        var saved = new SavedSpots();

        saved.Read(new[] { "FloorPlan_veteran_03" });
        saved.Loaded();
        saved.Read(Array.Empty<string?>());
        saved.Loaded();

        Assert.Empty(saved.Take());

        saved.Read(new[] { "FloorPlan_veteran_03" });
        saved.Loaded();
        saved.Read(new[] { "FloorPlan_student_01" });

        Assert.Empty(saved.Take());

        saved.Loaded();

        Assert.Equal(new[] { "FloorPlan_student_01" }, saved.Take());
    }

    [Fact]
    public void An_adopted_spot_follows_the_loaded_home_and_outlives_the_layout_it_came_from()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var lighthouse = new FloorLayout(Homes.Lighthouse);
        var name = wage.Add(SlotTypes.Large, Floors.Ground, 4, At)!;

        lighthouse.Adopt(new[] { wage.Find(name)! });
        lighthouse.Put(wage.Find(name)! with { Type = SlotTypes.Small });

        var layouts = new[] { wage, lighthouse };

        Assert.Equal(SlotTypes.Small, Assert.Single(LiveRows.Plan(layouts, Game, Homes.Lighthouse).Added).Type);
        Assert.Equal(SlotTypes.Large, Assert.Single(LiveRows.Plan(layouts, Game, Homes.WageSlave).Added).Type);

        wage.Remove(name);

        Assert.Equal(9_001_001, Assert.Single(LiveRows.Plan(layouts, Game, Homes.Lighthouse).Added).Id);

        // And it is still there after the file is written and read back.
        Assert.Equal(name, Assert.Single(LayoutFile.Read(LayoutFile.Write(lighthouse)).Spots).Name);
    }

    [Fact]
    public void Undo_never_takes_an_adopted_spot_out()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var lighthouse = new FloorLayout(Homes.Lighthouse);
        var name = wage.Add(SlotTypes.Large, Floors.Ground, 4, At)!;

        lighthouse.Add(SlotTypes.Small, Floors.Ground, 1, At);
        lighthouse.Adopt(new[] { wage.Find(name)! });

        Assert.False(lighthouse.Undo());
        Assert.NotNull(lighthouse.Find(name));
    }

    [Fact]
    public void Only_sizes_change_type_and_doors_or_vanished_spots_are_never_written()
    {
        var layout = new FloorLayout(Homes.WageSlave);

        layout.Put(new EditedSpot("HomeBuildingPos40", false, SlotTypes.Large, Floors.Ground, 3, At));
        layout.Put(new EditedSpot("HomeBuildingPos99", false, SlotTypes.Door, Floors.Ground, 3, At));
        layout.Put(new EditedSpot("HomeBuildingPos77", false, SlotTypes.Small, Floors.Ground, 3, At));

        var plan = LiveRows.Plan(new[] { layout }, Game);

        Assert.Equal(new[] { new SlotRow(1040, "HomeBuildingPos40", SlotTypes.Wall, Floors.Ground, 3) }, plan.Changed);
    }

    [Theory]
    [InlineData("FloorPlan_student_07", 9_002_007)]
    [InlineData("FloorPlan_student_999", 9_002_999)]
    public void A_new_spot_s_id_comes_from_its_name(string name, int id) => Assert.Equal(id, LiveRows.IdOf(Homes.Student, name));

    [Fact]
    public void The_Veteran_s_new_spots_get_ids_of_their_own()
    {
        // His ids sit above the Warehouse Manager's and below Package Bank's (9_500_000 and up).
        Assert.Equal(9_004_001, LiveRows.IdOf(Homes.Veteran, "FloorPlan_veteran_1"));
        Assert.Equal(9_004_999, LiveRows.IdOf(Homes.Veteran, "FloorPlan_veteran_999"));
        Assert.Null(LiveRows.IdOf(Homes.Veteran, "Veterans1FPos26"));
        Assert.Null(LiveRows.IdOf(Homes.Veteran, "FloorPlan_warehouse-manager_01"));
    }

    [Theory]
    [InlineData("FloorPlan_wage-slave_07")]
    [InlineData("FloorPlan_student_x1")]
    [InlineData("FloorPlan_student_1000")]
    [InlineData("NeighborGirlBuildingPos3")]
    public void Names_of_another_home_or_shape_get_no_id(string name) => Assert.Null(LiveRows.IdOf(Homes.Student, name));
}

public class SpotMathTests
{
    private static void Near(Pose expected, Pose actual) => Assert.True(SpotMath.IsSame(expected, actual, 1e-6, 1e-4), $"expected {expected}, got {actual}");

    [Fact]
    public void Euler_angles_come_back_as_they_went_in()
    {
        foreach (var (rx, ry, rz) in new[] { (0.0, 0.0, 0.0), (10.0, 20.0, 30.0), (0.0, 270.0, 0.0), (350.0, 45.0, 5.0) })
        {
            var back = Quat.FromEuler(rx, ry, rz).ToEuler();

            Assert.Equal(rx, back.Rx, 6);
            Assert.Equal(ry, back.Ry, 6);
            Assert.Equal(rz, back.Rz, 6);
        }
    }

    [Fact]
    public void Turning_y_by_90_turns_forward_into_right_as_Unity_does()
    {
        var (x, y, z) = Quat.FromEuler(0, 90, 0).Rotate(0, 0, 1);

        Assert.Equal(1, x, 9);
        Assert.Equal(0, y, 9);
        Assert.Equal(0, z, 9);
    }

    [Fact]
    public void Unity_applies_z_then_x_then_y()
    {
        // z 90 takes x to y; x 90 then takes y to z; y 90 then takes z to x.
        var (x, y, z) = Quat.FromEuler(90, 90, 90).Rotate(1, 0, 0);

        Assert.Equal(1, x, 9);
        Assert.Equal(0, y, 9);
        Assert.Equal(0, z, 9);
    }

    [Fact]
    public void A_moved_spot_carries_its_stand_point_along()
    {
        var from = new Pose(0, 0, 0, 0, 0, 0);
        var stand = new Pose(0, 0, 1, 0, 180, 0);

        Near(new Pose(5, 0, 1, 0, 180, 0), SpotMath.Follow(from, from.Moved(5, 0, 0), stand));
    }

    [Fact]
    public void A_turned_spot_swings_its_stand_point_around_it()
    {
        var from = new Pose(2, 0, 3, 0, 0, 0);
        var stand = new Pose(2, 0, 4, 0, 180, 0);

        // Turning 90 to the right swings the point in front (+z) round to the right (+x), and turns it with the spot.
        Near(new Pose(3, 0, 3, 0, 270, 0), SpotMath.Follow(from, from.Turned(90), stand));
    }

    [Fact]
    public void A_point_where_the_spot_is_ends_where_the_spot_goes()
    {
        var from = new Pose(1, 2, 3, 0, 30, 0);
        var to = new Pose(-4, 2, 8, 0, 200, 0);

        Near(to, SpotMath.Follow(from, to, from));
    }
}

public class DisplacementTests
{
    private sealed class Targets : IDisplaceTargets
    {
        public bool HasBank { get; init; }
        public bool Bank { get; init; }
        public bool Yard { get; init; }
        public bool Bags { get; init; }
        public bool Backpack { get; init; }
        public bool Floor { get; init; } = true;
        public List<string> Tried { get; } = new();

        public bool ToBank(int furnitureConfigId, int dye) => Try("bank", Bank);
        public bool ToYard(int furnitureConfigId, int dye) => Try("yard", Yard);
        public bool ToShoppingBag(int packageItemId) => Try("bags", Bags);
        public bool ToBackpack(int packageItemId) => Try("backpack", Backpack);
        public bool ToFloor(int packageItemId) => Try("floor", Floor);

        private bool Try(string where, bool takes)
        {
            Tried.Add(where);

            return takes;
        }
    }

    [Fact]
    public void Package_Bank_takes_it_first_when_installed()
    {
        var targets = new Targets { HasBank = true, Bank = true, Yard = true };

        Assert.Equal(Destination.Bank, Displacement.Deliver(targets, 10, 0, 20));
        Assert.Equal(new[] { "bank" }, targets.Tried);
    }

    [Fact]
    public void Without_the_bank_it_goes_to_the_yard()
    {
        var targets = new Targets { Yard = true };

        Assert.Equal(Destination.Yard, Displacement.Deliver(targets, 10, 0, 20));
        Assert.Equal(new[] { "yard" }, targets.Tried);
    }

    [Fact]
    public void A_full_yard_sends_it_to_the_shopping_bags_then_the_backpack_then_the_floor()
    {
        var bags = new Targets { Bags = true };
        var backpack = new Targets { Backpack = true };
        var floor = new Targets();

        Assert.Equal(Destination.ShoppingBag, Displacement.Deliver(bags, 10, 0, 20));
        Assert.Equal(Destination.Backpack, Displacement.Deliver(backpack, 10, 0, 20));
        Assert.Equal(Destination.Floor, Displacement.Deliver(floor, 10, 0, 20));
        Assert.Equal(new[] { "yard", "bags", "backpack", "floor" }, floor.Tried);
    }

    [Fact]
    public void Furniture_with_no_package_item_stays_when_the_bank_and_yard_refuse()
    {
        var targets = new Targets { HasBank = true };

        Assert.Equal(Destination.Kept, Displacement.Deliver(targets, 10, 0, 0));
        Assert.Equal(new[] { "bank", "yard" }, targets.Tried);
    }

    [Fact]
    public void The_package_item_keeps_the_color_or_falls_back_to_the_plain_one()
    {
        var ids = new[] { 500, 501, 502 };
        int DyeOf(int id) => id - 500;

        Assert.Equal(502, Displacement.ItemFor(ids, DyeOf, 2));
        Assert.Equal(500, Displacement.ItemFor(ids, DyeOf, 7));
        Assert.Equal(0, Displacement.ItemFor(Array.Empty<int>(), DyeOf, 0));
    }
}

public class FurnitureFixesTests
{
    private static readonly Pose Spot = new(1, 0, 1, 0, 90, 0);

    private static PlacedFurniture On(string slot, bool fits = true, bool exists = true, Pose? at = null, int slotType = SlotTypes.Medium) =>
        new(7, slot, slotType, exists, fits, at ?? Spot, Spot);

    [Fact]
    public void Furniture_that_no_longer_fits_its_spot_is_displaced_only_when_displacing_is_allowed()
    {
        var piece = On("HomeBuildingPos12", fits: false);

        Assert.Equal(new[] { new FurnitureFix(7, "HomeBuildingPos12", FixKind.Displace) }, FurnitureFixes.Plan(new[] { piece }, true));
        Assert.Empty(FurnitureFixes.Plan(new[] { piece }, false));
    }

    [Fact]
    public void Furniture_on_a_deleted_Floor_Plan_spot_is_displaced_but_unknown_game_spots_are_left_alone()
    {
        var ours = On("FloorPlan_student_03", exists: false);
        var someoneElses = On("OtherModPos1", exists: false);

        Assert.Equal(new[] { FixKind.Displace }, FurnitureFixes.Plan(new[] { ours, someoneElses }, true).Select(fix => fix.Kind));
    }

    [Fact]
    public void Furniture_away_from_its_moved_spot_is_relocated()
    {
        var moved = On("HomeBuildingPos12", at: Spot.Moved(0.5, 0, 0));
        var turned = On("HomeBuildingPos13", at: Spot.Turned(1));
        var close = On("HomeBuildingPos14", at: Spot.Moved(0.001, 0, 0));

        Assert.Equal(new[] { "HomeBuildingPos12", "HomeBuildingPos13" }, FurnitureFixes.Plan(new[] { moved, turned, close }, false).Select(fix => fix.Slot));
    }

    [Fact]
    public void Doors_windows_defenses_and_sub_spots_are_never_touched()
    {
        var pieces = new[]
        {
            On("HomeBuildingPos5", fits: false, slotType: SlotTypes.Door),
            On("HomeBuildingPos6", fits: false, slotType: SlotTypes.Window),
            On("TowerPos1", fits: false, slotType: SlotTypes.Defense),
            On("HomeBuildingPos7/Top1", fits: false),
            On("HomeBuildingPos8:2", fits: false),
        };

        Assert.Empty(FurnitureFixes.Plan(pieces, true));
    }
}

public class FixReportTests
{
    [Fact]
    public void The_message_says_what_moved_where_each_displaced_piece_went_and_what_stayed()
    {
        var tally = new FixTally();

        tally.Relocate();
        tally.Relocate();
        tally.Sent(Destination.Floor);
        tally.Sent(Destination.Bank);
        tally.Sent(Destination.Bank);
        tally.Sent(Destination.Kept);

        Assert.Equal(
            "2 piece(s) of furniture moved with their spots.\n" +
            "Furniture that no longer fits its spot: 2 into Package Bank, 1 on the floor by the door.\n" +
            "1 piece(s) of furniture couldn't be taken out and stayed where they were.",
            FixReport.Text(tally, false));
    }

    [Fact]
    public void Only_lines_with_something_to_say_are_written_and_Chinese_uses_its_own_comma()
    {
        var tally = new FixTally();

        tally.Sent(Destination.Yard);
        tally.Sent(Destination.Backpack);

        Assert.Equal("不再适合所在家具槽位的家具：1 件放到屋外空地，1 件放入背包。", FixReport.Text(tally, true));
        Assert.True(new FixTally().IsEmpty);
        Assert.False(tally.IsEmpty);
    }
}

/// <summary>The spots stop looking for a new map once all is in place, and look again when play starts.</summary>
public class CheckWindowTests
{
    [Fact]
    public void Checks_run_at_start_up_until_all_is_in_place_then_stop()
    {
        var window = new CheckWindow();

        Assert.True(window.IsOpen(1, true, () => true));
        Assert.True(window.IsOpen(CheckWindow.MinSeconds + 5, true, () => false));
        Assert.False(window.IsOpen(CheckWindow.MinSeconds + 6, true, () => true));
        Assert.False(window.IsOpen(CheckWindow.MinSeconds + 600, true, () => false));
    }

    [Fact]
    public void A_start_of_play_checks_again_for_a_while_even_when_all_looks_in_place()
    {
        // The game can still be making the new map right after the start, so the old one looks fine for a moment.
        var window = new CheckWindow();

        window.IsOpen(CheckWindow.MinSeconds, true, () => true);
        window.Open(100);

        Assert.True(window.IsOpen(100 + CheckWindow.MinSeconds - 1, true, () => true));
        Assert.False(window.IsOpen(100 + CheckWindow.MinSeconds, true, () => true));
    }

    [Fact]
    public void Without_the_start_hook_the_checks_never_stop()
    {
        var window = new CheckWindow();

        window.IsOpen(CheckWindow.MinSeconds, true, () => true);

        Assert.True(window.IsOpen(1000, false, () => true));
    }
}
