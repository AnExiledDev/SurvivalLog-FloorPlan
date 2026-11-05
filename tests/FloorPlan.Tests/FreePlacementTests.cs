using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The walkable floor as rooms of walkable rectangles, each already kept a character's radius back from its walls, as
/// the game's NavMesh is. A straight walk is clear only inside one room: rooms are walled off from each other.
/// </summary>
internal sealed class FakeWalk : IWalkMesh
{
    private readonly List<(FloorRect Area, double Y)> _rooms = new();

    public FakeWalk Room(double minX, double minZ, double maxX, double maxZ, double y = 0)
    {
        _rooms.Add((new FloorRect(minX, minZ, maxX, maxZ), y));

        return this;
    }

    public FloorSpot? Nearest(double x, double y, double z, double reach)
    {
        FloorSpot? best = null;
        var bestDistance = double.MaxValue;

        foreach (var (area, roomY) in _rooms)
        {
            var px = Math.Clamp(x, area.MinX, area.MaxX);
            var pz = Math.Clamp(z, area.MinZ, area.MaxZ);
            var distance = Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z) + (roomY - y) * (roomY - y));

            if (distance <= reach && distance < bestDistance) (best, bestDistance) = (new FloorSpot(px, roomY, pz), distance);
        }

        return best;
    }

    public bool IsClear(FloorSpot from, FloorSpot to) => _rooms.Any(room => Inside(room, from) && Inside(room, to));

    private static bool Inside((FloorRect Area, double Y) room, FloorSpot p) =>
        Math.Abs(room.Y - p.Y) < 1e-6 && p.X >= room.Area.MinX - 1e-9 && p.X <= room.Area.MaxX + 1e-9 && p.Z >= room.Area.MinZ - 1e-9 && p.Z <= room.Area.MaxZ + 1e-9;
}

/// <summary>
/// A free spot's whole description is its name, since a save keeps only that: every free spot comes back from a save
/// exactly, and no other spot's name ever reads as one.
/// </summary>
public class FreeSpotNameTests
{
    [Fact]
    public void A_name_reads_back_as_the_same_spot_to_the_centimeter_and_degree()
    {
        var spot = new FreeSpot("wage-slave", SlotTypes.Medium, Floors.Upstairs, 4, new Pose(-26.66, 5.02, 10.2, 0, 270, 0));
        var name = FreeSpotName.Encode(spot);

        Assert.Equal("FloorPlan_wage-slave_f2_102_4_m2666_502_1020_270", name);
        Assert.True(FreeSpotName.TryParse(name, out var back));
        Assert.Equal(spot, back);
    }

    [Fact]
    public void The_editor_s_own_new_spots_and_the_game_s_spots_are_not_free_spots()
    {
        Assert.False(FreeSpotName.IsFree("FloorPlan_wage-slave_05"));
        Assert.False(FreeSpotName.IsFree("HomeBuildingPos12"));
        Assert.False(FreeSpotName.IsFree(null));
    }

    [Fact]
    public void Only_a_name_written_exactly_as_the_mod_writes_it_reads_back()
    {
        Assert.True(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_100_0_m50_0"));
        Assert.False(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_0100_0_m50_0"));
        Assert.False(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_100_0_m0_0"));
        Assert.False(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_100_0_m50_360"));
        Assert.False(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_100_0_-50_0"));
        Assert.False(FreeSpotName.IsFree("FloorPlan_student_f1_1_2_100_0_m50_0_extra"));
    }

    [Fact]
    public void A_spot_on_a_free_piece_belongs_to_the_free_spot_before_its_separator()
    {
        Assert.Equal("FloorPlan_student_f3_1_2_100_0_m50_0", FreeSpotName.Root("FloorPlan_student_f3_1_2_100_0_m50_0/Tabletop_1"));
        Assert.Equal("HomeBuildingPos12", FreeSpotName.Root("HomeBuildingPos12"));
    }
}

/// <summary>Free spots live only as long as something refers to them, and a name keeps its row id for the whole game session.</summary>
public class FreeSpotsTests
{
    private static FreeSpot At(double x, string home = "student") => new(home, SlotTypes.Small, Floors.Ground, 1, new Pose(x, 0, 0, 0, 0, 0));

    [Fact]
    public void A_spot_taken_out_and_made_again_gets_its_old_row_id_back()
    {
        var spots = new FreeSpots();
        var first = spots.Add(At(1), 0);
        var second = spots.Add(At(2), 0);

        Assert.True(spots.Remove(first.Name));
        Assert.Equal(first.Id, spots.Add(At(1), 5).Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.True(first.Id >= FreeSpots.FirstId);
    }

    [Fact]
    public void Unused_spots_are_those_of_that_home_nothing_refers_to_past_their_grace_time()
    {
        var spots = new FreeSpots();
        var standing = spots.Add(At(1), 0);
        var forgotten = spots.Add(At(2), 0);
        var fresh = spots.Add(At(3), 95);
        var otherHome = spots.Add(At(4, "wage-slave"), 0);

        var unused = spots.Unused("student", new HashSet<string> { standing.Name }, 100, FreePlacement.GraceSeconds);

        Assert.Equal(new[] { forgotten.Name }, unused);
        Assert.Contains(otherHome, spots.All);
        Assert.Contains(fresh, spots.All);
    }

    [Fact]
    public void A_name_found_on_furniture_is_adopted_once_and_other_names_are_not()
    {
        var spots = new FreeSpots();
        var name = FreeSpotName.Encode(At(1));

        Assert.True(spots.Adopt(name, 0));
        Assert.False(spots.Adopt(name, 0));
        Assert.False(spots.Adopt("HomeBuildingPos12", 0));
        Assert.Equal(1, spots.Count);
    }
}

/// <summary>
/// The grid lines up with the game's own spots of the room, so a piece placed freely sits square with the furniture
/// already there and each piece covers whole squares.
/// </summary>
public class FreeGridTests
{
    private static Footprint Box(int type) => FreeGrid.DefaultFootprint(type);

    private static GameSpot Spot(string name, int type, double x, double z, double ry = 0, int room = 1, int map = Floors.Ground) =>
        new(name, type, map, room, new Pose(x, 0, z, 0, ry, 0));

    [Fact]
    public void Squares_line_up_on_the_edges_of_the_room_s_spots()
    {
        // A small spot at 0.3: its box runs from -0.2 to 0.8, so the lines fall at 0.8 + whole meters.
        var grid = FreeGrid.Frame(new[] { Spot("a", SlotTypes.Small, 0.3, 0.6) }, Floors.Ground, 1, 1.0, t => Box(t));

        Assert.Equal(0, grid.Theta);
        Assert.Equal(0.8, grid.OffsetU, 6);
        Assert.Equal(0.1, grid.OffsetV, 6);
    }

    [Fact]
    public void A_small_piece_fills_the_square_clicked()
    {
        var grid = new FreeGridFrame(0, 0, 0, 1.0);
        var pose = FreeGrid.Snap(grid, Box(SlotTypes.Small), 0, 3.9, 0, -0.2);

        Assert.Equal((3.5, -0.5), (pose.X, pose.Z));
    }

    [Fact]
    public void A_large_piece_covers_the_two_by_two_squares_nearest_the_click()
    {
        var grid = new FreeGridFrame(0, 0, 0, 1.0);
        var pose = FreeGrid.Snap(grid, Box(SlotTypes.Large), 0, 3.9, 0, -0.2);
        var area = Box(SlotTypes.Large).Around(pose);

        Assert.Equal(new FloorRect(3, -1, 5, 1), area);
    }

    [Fact]
    public void A_medium_piece_turned_a_quarter_covers_one_square_across_and_two_along()
    {
        var grid = new FreeGridFrame(0, 0, 0, 1.0);
        var pose = FreeGrid.Snap(grid, Box(SlotTypes.Medium), 1, 0.4, 0, 0.4);
        var area = Box(SlotTypes.Medium).Around(pose);

        Assert.Equal(90, pose.Ry);
        Assert.Equal(new FloorRect(0, -1, 1, 1), new FloorRect(Math.Round(area.MinX, 6), Math.Round(area.MinZ, 6), Math.Round(area.MaxX, 6), Math.Round(area.MaxZ, 6)));
    }

    [Fact]
    public void A_room_built_at_an_angle_gets_a_grid_at_that_angle()
    {
        var spots = new[] { Spot("a", SlotTypes.Small, 0, 0, 30), Spot("b", SlotTypes.Small, 2, 0, 120), Spot("c", SlotTypes.Small, 4, 0, 0, room: 2) };
        var grid = FreeGrid.Frame(spots, Floors.Ground, 1, 1.0, t => Box(t));
        var pose = FreeGrid.Snap(grid, Box(SlotTypes.Small), 3, 1, 0, 1);

        Assert.Equal(30, grid.Theta);
        Assert.Equal(300, pose.Ry);
    }

    [Fact]
    public void A_room_with_no_spots_of_its_own_takes_its_floor_s_grid()
    {
        var spots = new[] { Spot("a", SlotTypes.Small, 0, 0, 45, room: 2), Spot("b", SlotTypes.Small, 0, 0, 45, room: 3), Spot("up", SlotTypes.Small, 0, 0, 10, map: Floors.Upstairs) };

        Assert.Equal(45, FreeGrid.Frame(spots, Floors.Ground, 9, 1.0, t => Box(t)).Theta);
        Assert.Equal(0, FreeGrid.Frame(spots, Floors.Basement, 9, 1.0, t => Box(t)).Theta);
    }

    [Fact]
    public void Smaller_squares_snap_finer()
    {
        var grid = new FreeGridFrame(0, 0, 0, 0.1);
        var pose = FreeGrid.Snap(grid, Box(SlotTypes.Small), 0, 3.93, 0, -0.27);

        Assert.Equal((3.9, -0.3), (pose.X, pose.Z));
    }

    [Fact]
    public void A_new_package_faces_the_camera()
    {
        // The camera looks along +z, so the piece's front (its own +z) turns to -z: half a turn.
        Assert.Equal(2, FreeGrid.FacingCamera(0, 0, 1));
        Assert.Equal(1, FreeGrid.FacingCamera(0, -1, 0));
        Assert.Equal(0, FreeGrid.FacingCamera(0, 0.1, -1));
    }

    [Fact]
    public void A_moved_piece_starts_at_its_own_turn_and_a_new_one_at_the_last_turn_picked()
    {
        Assert.Equal(3, FreePlacement.StartTurn(0, new Pose(0, 0, 0, 0, 268, 0), 1, 0, 1));
        Assert.Equal(1, FreePlacement.StartTurn(0, null, 1, 0, 1));
        Assert.Equal(2, FreePlacement.StartTurn(0, null, null, 0, 1));
        Assert.Equal(0, FreePlacement.Turned(3, 1));
        Assert.Equal(3, FreePlacement.Turned(0, -1));
    }

    [Fact]
    public void A_piece_stands_at_the_floor_height_of_the_spots_near_it()
    {
        var spots = new[] { new GameSpot("a", SlotTypes.Small, Floors.Ground, 1, new Pose(1, 0.05, 1, 0, 0, 0)), new GameSpot("b", SlotTypes.Small, Floors.Ground, 1, new Pose(2, 3.2, 2, 0, 0, 0)) };

        Assert.Equal(0.05, FreeGrid.FloorY(2, 0.01, 2, spots, Floors.Ground));
        Assert.Equal(1.5, FreeGrid.FloorY(2, 1.5, 2, spots, Floors.Ground));
    }
}

/// <summary>
/// The checks that keep a home usable once pieces go anywhere: nothing in another piece, a doorway or a wall, and the
/// place a character stands to use each piece free and reachable.
/// </summary>
public class FreeCheckTests
{
    private static readonly Footprint Small = FreeGrid.DefaultFootprint(SlotTypes.Small);

    private static FreeObstacle Thing(string name, double x, double z, ObstacleKind kind = ObstacleKind.Furniture, double half = 0.5, double y = 0) =>
        new(name, kind, y, FloorQuad.Square(x, z, half, 0));

    private static FreePiece Piece(double x, double z, FloorSpot? stand = null, string? self = null, double ry = 0) =>
        new(self, new Pose(x, 0, z, 0, ry, 0), Small, stand);

    private static FreeVerdict Check(FreePiece piece, FreeScene scene, IWalkMesh? walk = null) => FreeCheck.Check(piece, scene, walk, 0.5, 0.5);

    private static FreeScene Scene(params FreeObstacle[] obstacles) => new(obstacles, Array.Empty<StandPoint>());

    [Fact]
    public void A_piece_overlapping_furniture_does_not_fit_but_one_touching_it_does()
    {
        var scene = Scene(Thing("bed", 0, 0));

        Assert.Equal(FreeProblem.Overlap, Check(Piece(0.5, 0), scene).Problem);
        Assert.Equal("bed", Check(Piece(0.5, 0), scene).With);
        Assert.True(Check(Piece(1, 0), scene).IsOk);
        Assert.True(Check(Piece(1 - FreeCheck.OverlapTolerance / 2, 0), scene).IsOk);
    }

    [Fact]
    public void A_turned_box_overlaps_only_where_it_really_covers()
    {
        // A square turned 45 degrees reaches 0.707 m from its middle along x, so it clears a box 1.2 m away but reaches
        // 16 cm into one 1.05 m away, more than the slack furniture is given; unturned it would not reach that one at all.
        var diamond = new FreeObstacle("d", ObstacleKind.Furniture, 0, FloorQuad.Square(0, 0, 0.5, 45));
        var square = new FreeObstacle("s", ObstacleKind.Furniture, 0, FloorQuad.Square(0, 0, 0.5, 0));

        Assert.True(Check(Piece(1.21, 0), Scene(diamond)).IsOk);
        Assert.False(Check(Piece(1.05, 0), Scene(diamond)).IsOk);
        Assert.True(Check(Piece(1.05, 0), Scene(square)).IsOk);
    }

    [Fact]
    public void The_piece_being_moved_is_not_in_its_own_way_and_another_floor_does_not_count()
    {
        var scene = Scene(Thing("mine", 0, 0), Thing("upstairs", 0, 0, y: 3));

        Assert.True(Check(Piece(0.2, 0, self: "mine"), scene).IsOk);
    }

    [Fact]
    public void Doors_defenses_and_the_package_drop_each_say_why()
    {
        Assert.Equal(FreeProblem.Door, Check(Piece(0, 0), Scene(Thing("door", 1, 0, ObstacleKind.Door, half: 1))).Problem);
        Assert.Equal(FreeProblem.Defense, Check(Piece(0, 0), Scene(Thing("d", 0, 0, ObstacleKind.Defense))).Problem);
        Assert.Equal(FreeProblem.Unload, Check(Piece(0, 0), Scene(Thing("u", 0, 0, ObstacleKind.Unload))).Problem);
    }

    [Fact]
    public void A_piece_may_not_cover_where_a_character_stands_to_use_other_furniture()
    {
        var scene = new FreeScene(Array.Empty<FreeObstacle>(), new[] { new StandPoint("fridge", 0.2, 0, 0.1) });

        Assert.Equal(FreeProblem.CoversStand, Check(Piece(0, 0), scene).Problem);
        Assert.Equal(new FloorSpot(0.2, 0, 0.1), Check(Piece(0, 0), scene).At);
        Assert.True(Check(Piece(0, 0, self: "fridge"), scene).IsOk);
    }

    [Fact]
    public void A_piece_needs_free_floor_where_its_user_stands()
    {
        var scene = Scene(Thing("sofa", 0, 1.5));

        Assert.Equal(FreeProblem.StandTaken, Check(Piece(0, 0, stand: new FloorSpot(0, 0, 1.2)), scene).Problem);
        Assert.Equal(new FloorSpot(0, 0, 1.2), Check(Piece(0, 0, stand: new FloorSpot(0, 0, 1.2)), scene).At);
        Assert.True(Check(Piece(0, 0, stand: new FloorSpot(0, 0, 0.9)), scene).IsOk);
    }

    // The walkable floor checks are unhooked from Check but kept, so they are tested on their own.
    private static FreeProblem WalkChecks(FreePiece piece, IWalkMesh walk) => FreeCheck.WalkChecks(piece, walk, 0.5);

    [Fact]
    public void A_piece_flush_with_a_wall_fits_but_one_pushed_into_it_does_not()
    {
        // One room from 0 to 5, its walkable floor 0.5 back from the walls, and the next room past a 20 cm wall.
        var walk = new FakeWalk().Room(0.5, 0.5, 4.5, 4.5).Room(5.7, 0.5, 9.5, 4.5);

        Assert.Equal(FreeProblem.None, WalkChecks(Piece(4.5, 2), walk));
        Assert.Equal(FreeProblem.Wall, WalkChecks(Piece(5.0, 2), walk));
    }

    [Fact]
    public void A_piece_past_the_edge_of_the_home_is_off_the_floor()
    {
        var walk = new FakeWalk().Room(0.5, 0.5, 4.5, 4.5);

        Assert.Equal(FreeProblem.OffFloor, WalkChecks(Piece(5.2, 2), walk));
        Assert.Equal(FreeProblem.OffFloor, WalkChecks(Piece(2, 2), new FakeWalk().Room(0.5, 0.5, 4.5, 4.5, y: 3)));
    }

    [Fact]
    public void A_piece_whose_front_faces_into_a_wall_can_t_be_used()
    {
        var walk = new FakeWalk().Room(0.5, 0.5, 4.5, 4.5).Room(5.7, 0.5, 9.5, 4.5);

        Assert.Equal(FreeProblem.StandBlocked, WalkChecks(Piece(4.5, 2, stand: new FloorSpot(5.5, 0, 2)), walk));
        Assert.Equal(FreeProblem.None, WalkChecks(Piece(4.5, 2, stand: new FloorSpot(3.6, 0, 2)), walk));
    }

    [Fact]
    public void Walls_and_the_edge_of_the_walkable_floor_refuse_nothing_while_the_walk_checks_are_unhooked()
    {
        var walk = new FakeWalk().Room(0.5, 0.5, 4.5, 4.5).Room(5.7, 0.5, 9.5, 4.5);

        Assert.True(Check(Piece(5.0, 2), Scene(), walk).IsOk);
        Assert.True(Check(Piece(20, 20), Scene(), walk).IsOk);
        Assert.True(Check(Piece(4.5, 2, stand: new FloorSpot(5.5, 0, 2)), Scene(), walk).IsOk);
    }

    [Fact]
    public void Without_the_walkable_floor_only_the_furniture_checks_run()
    {
        Assert.True(Check(Piece(50, 50), Scene(), null).IsOk);
    }

    [Fact]
    public void Narrow_floor_beside_the_piece_is_a_warning_not_a_refusal()
    {
        var verdict = Check(Piece(0, 0), Scene(Thing("chair", 1.3, 0)));

        Assert.True(verdict.IsOk);
        Assert.Single(verdict.Gaps);
    }

    [Fact]
    public void The_room_clicked_is_the_nearest_spot_s_that_is_not_behind_a_wall()
    {
        var walk = new FakeWalk().Room(0.5, 0.5, 4.5, 4.5).Room(5.7, 0.5, 9.5, 4.5);
        var spots = new[]
        {
            new GameSpot("near-but-next-door", SlotTypes.Small, Floors.Ground, 2, new Pose(6, 0, 2, 0, 0, 0)),
            new GameSpot("same-room", SlotTypes.Small, Floors.Ground, 1, new Pose(1, 0, 2, 0, 0, 0)),
        };

        Assert.Equal(1, FreeCheck.RoomAt(4.4, 0, 2, spots, Floors.Ground, walk));
        Assert.Equal(2, FreeCheck.RoomAt(4.4, 0, 2, spots, Floors.Ground, null));
        Assert.Equal(0, FreeCheck.RoomAt(4.4, 0, 2, spots, Floors.Upstairs, walk));
    }
}

/// <summary>
/// Clicks keep going to the game where the game does something with them; the floor between spots becomes free
/// placement's, and a game spot a free piece has taken over is refused.
/// </summary>
public class FreeRouteTests
{
    [Fact]
    public void A_click_on_a_game_spot_of_the_waiting_type_goes_to_the_game()
    {
        Assert.Equal(ClickRoute.Game, FreePlacement.Route(SlotTypes.Small, new ClickHits(SlotTypes.Small, false, null, 10)));
        Assert.Equal(ClickRoute.Blocked, FreePlacement.Route(SlotTypes.Small, new ClickHits(SlotTypes.Small, true, null, 10)));
    }

    [Fact]
    public void A_click_on_another_type_s_spot_or_bare_floor_places_freely()
    {
        Assert.Equal(ClickRoute.Free, FreePlacement.Route(SlotTypes.Large, new ClickHits(SlotTypes.Small, false, null, 10)));
        Assert.Equal(ClickRoute.Free, FreePlacement.Route(SlotTypes.Large, new ClickHits(null, false, 12, 10)));
    }

    [Fact]
    public void Furniture_in_front_of_the_floor_and_clicks_off_the_floor_stay_the_game_s()
    {
        Assert.Equal(ClickRoute.Game, FreePlacement.Route(SlotTypes.Large, new ClickHits(null, false, 8, 10)));
        Assert.Equal(ClickRoute.Game, FreePlacement.Route(SlotTypes.Large, new ClickHits(null, false, null, null)));
    }

    [Fact]
    public void A_game_spot_under_a_free_piece_or_its_stand_point_is_blocked()
    {
        var free = new[] { new FreeObstacle("f", ObstacleKind.Furniture, 0, FloorQuad.Square(0, 0, 0.5, 0)) };
        var stands = new[] { new StandPoint("f", 3, 0, 0) };

        Assert.True(FreePlacement.IsBlockedByFree(FloorQuad.Square(0.6, 0, 0.5, 0), 0, free, stands));
        Assert.True(FreePlacement.IsBlockedByFree(FloorQuad.Square(3, 0.2, 0.5, 0), 0, free, stands));
        Assert.False(FreePlacement.IsBlockedByFree(FloorQuad.Square(1.5, 0, 0.5, 0), 0, free, stands));
        Assert.False(FreePlacement.IsBlockedByFree(FloorQuad.Square(0, 0, 0.5, 0), 3, free, stands));
    }

    [Fact]
    public void A_game_spot_whose_stand_point_a_free_piece_covers_is_blocked()
    {
        var free = new[] { new FreeObstacle("f", ObstacleKind.Furniture, 0, FloorQuad.Square(0, 0, 0.5, 0)) };
        var none = Array.Empty<StandPoint>();
        var spot = FloorQuad.Square(0, 1.5, 0.5, 0);

        // The spot itself is clear of the piece; only where its user would stand is under it.
        Assert.False(FreePlacement.IsBlockedByFree(spot, 0, free, none));
        Assert.True(FreePlacement.IsBlockedByFree(spot, 0, free, none, new FloorSpot(0, 0, 0.2)));
        Assert.False(FreePlacement.IsBlockedByFree(spot, 0, free, none, new FloorSpot(0, 0, 0.8)));
        Assert.False(FreePlacement.IsBlockedByFree(spot, 0, free, none, new FloorSpot(0, 3, 0.2)));
    }
}

/// <summary>One click from start to finish: the room, the grid, the snap, the spot's name and the checks.</summary>
public class FreeAimTests
{
    [Fact]
    public void A_click_beside_the_room_s_furniture_gives_a_spot_that_fits_and_names_itself()
    {
        // The room's small spot has its box from 1 to 2 each way, so the room's squares start on whole meters.
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1.5, 0.02, 1.5, 0, 0, 0)) };
        var walk = new FakeWalk().Room(0.5, 0.5, 6.5, 6.5, y: 0.02);
        var scene = new FreeScene(new[] { new FreeObstacle("Map1_Small_1", ObstacleKind.Furniture, 0.02, FloorQuad.Square(1.5, 1.5, 0.5, 0)) }, Array.Empty<StandPoint>());
        var context = new FreeContext("student", SlotTypes.Large, null, spots, scene, walk, FreeGrid.DefaultFootprint,
            (type, pose) => new FloorSpot(pose.X, pose.Y, pose.Z - 1.4), 1.0, 0.5, 0.5);

        var aim = FreePlacement.Aim(context, Floors.Ground, 3.6, 0, 3.7, 0);

        Assert.True(aim.Verdict.IsOk, aim.Verdict.Problem.ToString());
        Assert.Equal(new Pose(4, 0.02, 4, 0, 0, 0), aim.Spot.Pose);
        Assert.Equal(3, aim.Spot.Room);
        Assert.Equal("FloorPlan_student_f3_1_3_400_2_400_0", FreeSpotName.Encode(aim.Spot));
    }

    [Fact]
    public void A_click_on_furniture_already_there_says_it_overlaps()
    {
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1, 0, 1, 0, 0, 0)) };
        var scene = new FreeScene(new[] { new FreeObstacle("Map1_Small_1", ObstacleKind.Furniture, 0, FloorQuad.Square(1, 1, 0.5, 0)) }, Array.Empty<StandPoint>());
        var context = new FreeContext("student", SlotTypes.Small, null, spots, scene, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5, Nudge: false);

        Assert.Equal(FreeProblem.Overlap, FreePlacement.Aim(context, Floors.Ground, 1.2, 0, 0.9, 0).Verdict.Problem);
    }

    private static readonly GameSpot[] TwoRooms =
    {
        new("open-room", SlotTypes.Small, Floors.Ground, 3, new Pose(1, 0, 1, 0, 0, 0)),
        new("shut-room", SlotTypes.Small, Floors.Ground, 4, new Pose(9, 0, 1, 0, 0, 0)),
    };

    private static FreeContext Rooms(Func<int, bool>? isAllowed, Func<double, double, double, bool>? isOpenAt) =>
        new("student", SlotTypes.Small, null, TwoRooms, FreeScene.Empty, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5, isAllowed, isOpenAt);

    [Fact]
    public void Floor_in_a_part_of_the_home_not_open_yet_is_refused_by_where_it_is_not_by_the_spot_nearest_it()
    {
        // Only the floor past x 7 is shut. The point at 6.2 is nearest the spot in the shut part and is still open floor,
        // the way the game's own spots each wait on an unlock of their own while the floor around them is open.
        var context = Rooms(null, (x, _, _) => x < 7);
        var shut = FreePlacement.Aim(context, Floors.Ground, 8.2, 0, 1.1, 0).Verdict;

        Assert.Equal(FreeProblem.Locked, shut.Problem);
        Assert.True(FreePlacement.Aim(context, Floors.Ground, 6.2, 0, 1.1, 0).Verdict.IsOk);
        Assert.True(FreePlacement.Aim(context, Floors.Ground, 2.2, 0, 1.1, 0).Verdict.IsOk);
        Assert.NotEqual("", Texts.FreeProblemText(FreeProblem.Locked, false));
    }

    [Fact]
    public void A_piece_the_game_keeps_out_of_a_room_can_t_go_on_that_room_s_floor()
    {
        var context = Rooms(room => room != 4, null);

        Assert.Equal(FreeProblem.Room, FreePlacement.Aim(context, Floors.Ground, 8.2, 0, 1.1, 0).Verdict.Problem);
        Assert.True(FreePlacement.Aim(context, Floors.Ground, 2.2, 0, 1.1, 0).Verdict.IsOk);
        Assert.NotEqual("", Texts.FreeProblemText(FreeProblem.Room, true));
    }

    [Fact]
    public void A_shut_part_of_the_home_says_so_before_the_room_does_and_the_red_gaps_still_show()
    {
        var spots = new[] { new GameSpot("shut-room", SlotTypes.Small, Floors.Ground, 4, new Pose(1, 0, 1, 0, 0, 0)) };
        // The piece snaps to the square from 0.5 to 1.5 each way; the table beside it is turned off the grid, so the piece
        // does not go flush with it, and its nearest corner is about 0.2 m away.
        var scene = new FreeScene(new[] { new FreeObstacle("table", ObstacleKind.Furniture, 0, FloorQuad.Square(2.3, 1, 0.5, 10)) }, Array.Empty<StandPoint>());
        var context = new FreeContext("student", SlotTypes.Small, null, spots, scene, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5, _ => false, (_, _, _) => false);
        var verdict = FreePlacement.Aim(context, Floors.Ground, 1.2, 0, 0.8, 0).Verdict;

        Assert.Equal(FreeProblem.Locked, verdict.Problem);
        Assert.Single(verdict.Gaps);
    }
}

/// <summary>The floor by a door stays clear, the grid shows around the mouse, and the yard is not part of the home.</summary>
public class FreeAreaTests
{
    [Fact]
    public void A_door_keeps_the_floor_clear_across_its_doorway_and_not_along_the_wall()
    {
        var door = new Footprint(-0.5, -0.1, 0.5, 0.1);
        var facingZ = FreeCheck.DoorArea(door, new Pose(0, 0, 0, 0, 0, 0), 1.0);
        var facingX = FreeCheck.DoorArea(door, new Pose(0, 0, 0, 0, 90, 0), 1.0);

        Assert.True(facingZ.Contains(0, 1.05, 0));
        Assert.True(facingZ.Contains(0, -1.05, 0));
        Assert.False(facingZ.Contains(0, 1.15, 0));
        Assert.False(facingZ.Contains(0.6, 0, 0));
        Assert.True(facingX.Contains(1.05, 0, 0));
        Assert.False(facingX.Contains(0, 1.05, 0));
    }

    [Fact]
    public void A_door_with_no_clearance_keeps_only_its_own_box()
    {
        var area = FreeCheck.DoorArea(new Footprint(-0.5, -0.1, 0.5, 0.1), new Pose(0, 0, 0, 0, 0, 0), -2);

        Assert.True(area.Contains(0, 0.05, 0));
        Assert.False(area.Contains(0, 0.15, 0));
    }

    [Fact]
    public void A_click_far_from_every_spot_of_the_floor_is_outside_the_home()
    {
        var spots = new[] { new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 3, new Pose(1, 0, 1, 0, 0, 0)) };
        var context = new FreeContext("student", SlotTypes.Small, null, spots, FreeScene.Empty, null, FreeGrid.DefaultFootprint, (_, _) => null, 1.0, 0.5, 0.5);

        Assert.Equal(FreeProblem.Outside, FreePlacement.Aim(context, Floors.Ground, 9.2, 0, 1.1, 0).Verdict.Problem);
        Assert.True(FreePlacement.Aim(context, Floors.Ground, 3.2, 0, 1.1, 0).Verdict.IsOk);
        Assert.Equal(FreeProblem.Outside, FreePlacement.Aim(context, Floors.Upstairs, 3.2, 0, 1.1, 0).Verdict.Problem);
        Assert.NotEqual("", Texts.FreeProblemText(FreeProblem.Outside, true));
    }
}

/// <summary>The panel shows free placement's part only while a piece waits and the spot editor is closed.</summary>
public class FreeViewTests
{
    private static JsonElement Root(EditorScreen screen) => JsonDocument.Parse(EditorView.Json(screen)).RootElement;

    [Fact]
    public void A_piece_that_does_not_fit_says_why_and_red_gaps_warn()
    {
        var root = Root(new EditorScreen(Homes.WageSlave, null, "", "x", false, Free: new FreeView(FreeProblem.Wall, 2)));
        var free = root.GetProperty("free");

        Assert.False(free.GetProperty("ok").GetBoolean());
        Assert.Equal("It goes into a wall.", free.GetProperty("problem").GetString());
        Assert.True(free.TryGetProperty("gapNote", out _));
    }

    [Fact]
    public void The_editor_open_hides_free_placement_and_a_switched_off_editor_hides_its_button()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), Array.Empty<GameSpot>());

        Assert.False(Root(new EditorScreen(Homes.WageSlave, editor, "", "x", false, Free: new FreeView(FreeProblem.None, 0))).TryGetProperty("free", out _));
        Assert.False(Root(new EditorScreen(Homes.WageSlave, null, "", "x", true, Free: new FreeView(FreeProblem.None, 0), CanEdit: false)).GetProperty("edit").GetBoolean());
    }

    [Fact]
    public void The_turn_buttons_parse()
    {
        Assert.Equal(new PageCommand.FreeTurn(-1), PageCommand.Parse(PageCommand.Prefix + "freeturn|-1"));
        Assert.Equal(new PageCommand.FreeTurn(1), PageCommand.Parse(PageCommand.Prefix + "freeturn|1"));
        Assert.IsType<PageCommand.Unknown>(PageCommand.Parse(PageCommand.Prefix + "freeturn|2"));
    }

    [Fact]
    public void A_piece_on_a_free_spot_not_made_yet_is_never_displaced()
    {
        var pose = new Pose(1, 0, 1, 0, 0, 0);
        var free = new PlacedFurniture(7, "FloorPlan_student_f1_1_2_100_0_100_0", SlotTypes.Small, false, true, pose, pose);
        var deleted = new PlacedFurniture(8, "FloorPlan_student_03", SlotTypes.Small, false, true, pose, pose);

        Assert.Equal(new[] { 8L }, FurnitureFixes.Plan(new[] { free, deleted }, true).Select(fix => fix.Id));
    }
}
