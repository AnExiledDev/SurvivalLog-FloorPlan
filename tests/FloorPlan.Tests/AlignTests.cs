using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The lining-up tools on flat boxes: a spot slides until it touches, a copy goes right beside it, and a spot dropped
/// near a wall or a neighbor lines up with it. Next to a wall a spot goes flush; next to another spot it keeps a tiny
/// gap (Align.SpotGap), so two boxes never share an edge.
/// </summary>
public class AlignTests
{
    private static readonly FloorRect SmallAtOrigin = new(-0.5, -0.5, 0.5, 0.5);
    private static readonly Footprint Small = FloorDump.FootprintOf(SlotTypes.Small);

    private static Block Spot(double minX, double minZ, double maxX, double maxZ) => new(new FloorRect(minX, minZ, maxX, maxZ), false);

    private static Block Wall(double minX, double minZ, double maxX, double maxZ) => new(new FloorRect(minX, minZ, maxX, maxZ), true);

    [Fact]
    public void A_slide_toward_another_spot_stops_a_tiny_gap_short_of_it()
    {
        var distance = Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Spot(2, -0.5, 3, 0.5) });

        Assert.Equal(1.5 - Align.SpotGap, distance!.Value, 9);
    }

    [Fact]
    public void A_slide_toward_a_wall_goes_flush_with_it()
    {
        var distance = Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Wall(2, -3, 2.2, 3) });

        Assert.Equal(1.5, distance!.Value, 9);
    }

    [Fact]
    public void A_slide_stops_at_the_nearest_thing_ahead_and_works_the_other_way_too()
    {
        Assert.Equal(1.5 - Align.SpotGap, Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Wall(4, -3, 4.2, 3), Spot(2, -0.5, 3, 0.5) })!.Value, 9);
        Assert.Equal(1.5 - Align.SpotGap, Align.Slide(SmallAtOrigin, new AxisWay(0, -1), new[] { Spot(-3, -0.5, -2, 0.5) })!.Value, 9);
        Assert.Equal(2.5, Align.Slide(SmallAtOrigin, new AxisWay(1, -1), new[] { Wall(-3, -3.2, 3, -3) })!.Value, 9);
    }

    [Fact]
    public void A_slide_ignores_what_is_off_to_the_side_or_already_overlapped_and_finds_nothing_ahead()
    {
        Assert.Null(Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Spot(2, 1, 3, 2) }));
        Assert.Null(Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Spot(0.3, -0.5, 1.3, 0.5) }));
        Assert.Null(Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Spot(-3, -0.5, -2, 0.5) }));
    }

    [Fact]
    public void A_spot_already_a_tiny_gap_from_its_neighbor_slides_nowhere()
    {
        Assert.Equal(0, Align.Slide(SmallAtOrigin, new AxisWay(0, 1), new[] { Spot(0.5 + Align.SpotGap, -0.5, 1.5, 0.5) })!.Value, 9);
    }

    [Fact]
    public void Camera_directions_turn_into_world_axes()
    {
        Assert.Equal(new AxisWay(0, 1), Align.Way(NudgeDirection.Right, 0, 1));
        Assert.Equal(new AxisWay(0, -1), Align.Way(NudgeDirection.Left, 0, 1));
        Assert.Equal(new AxisWay(1, 1), Align.Way(NudgeDirection.Forward, 0, 1));
        Assert.Equal(new AxisWay(0, 1), Align.Way(NudgeDirection.Forward, 1, 0));
        Assert.Null(Align.Way(NudgeDirection.Up, 0, 1));
    }

    [Fact]
    public void A_copy_beside_a_spot_goes_one_box_width_and_a_tiny_gap_over_measured_in_the_world()
    {
        var unturned = Align.Beside(new Pose(0, 0, 0, 0, 0, 0), Small, new AxisWay(0, 1));
        var medium = FloorDump.FootprintOf(SlotTypes.Medium);

        // A medium spot is 2 m wide and 1 m deep: turned a quarter, it is 1 m across the world's x.
        var turned = Align.Beside(new Pose(0, 0, 0, 0, 90, 0), medium, new AxisWay(0, 1));
        var along = Align.Beside(new Pose(0, 0, 0, 0, 0, 0), medium, new AxisWay(0, -1));

        Assert.Equal(1 + Align.SpotGap, unturned.X, 9);
        Assert.Equal(1 + Align.SpotGap, turned.X, 9);
        Assert.Equal(-(2 + Align.SpotGap), along.X, 9);
        Assert.Equal(90, turned.Ry);
    }

    [Fact]
    public void A_copy_in_front_leaves_the_walk_gap_between_its_back_and_the_spot_s_front()
    {
        var copy = Align.InFront(new Pose(0, 0, 3, 0, 0, 0), Small, 0.5);
        var turned = Align.InFront(new Pose(0, 0, 0, 0, 90, 0), Small, 0.5);

        Assert.Equal(1.5, copy.Z, 9);
        Assert.Equal(0, copy.X, 9);
        Assert.Equal(-1.5, turned.X, 9);
        Assert.Equal(0, turned.Z, 9);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, -1)]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    public void Back_toward_turns_the_spot_s_back_to_face_that_way(int axis, int sign)
    {
        var pose = new Pose(0, 0, 0, 0, Align.BackToward(new AxisWay(axis, sign)), 0);
        var (x, z) = Footprint.ToWorld(pose, 0, 1);

        Assert.Equal(axis == 0 ? sign : 0, x, 9);
        Assert.Equal(axis == 1 ? sign : 0, z, 9);
    }

    [Fact]
    public void Side_by_side_spots_line_up_their_backs_and_take_the_reference_s_turn()
    {
        var large = FloorDump.FootprintOf(SlotTypes.Large);
        var lined = Align.AlignTo(new Pose(4, 0.2, 0.3, 0, 30, 0), Small, new Pose(0, 0, 0, 0, 0, 0), large);

        Assert.Equal(4, lined.X, 9);
        Assert.Equal(0.5, lined.Z, 9);
        Assert.Equal(0.2, lined.Y, 9);
        Assert.Equal(0, lined.Ry);
    }

    [Fact]
    public void A_spot_in_front_of_another_lines_up_the_nearer_side()
    {
        var medium = FloorDump.FootprintOf(SlotTypes.Medium);
        var lined = Align.AlignTo(new Pose(-0.3, 0, -2, 0, 0, 0), Small, new Pose(0, 0, 0, 0, 0, 0), medium);
        var other = Align.AlignTo(new Pose(0.3, 0, -2, 0, 0, 0), Small, new Pose(0, 0, 0, 0, 0, 0), medium);

        Assert.Equal(-0.5, lined.X, 9);
        Assert.Equal(-2, lined.Z, 9);
        Assert.Equal(0.5, other.X, 9);
    }

    [Fact]
    public void Lining_up_with_a_turned_spot_works_along_that_spot_s_own_axes()
    {
        var reference = new Pose(0, 0, -3, 0, 90, 0);
        var lined = Align.AlignTo(new Pose(0.3, 0, 0.2, 0, 0, 0), Small, reference, Small);

        // Turned a quarter, the reference's back is its world +x side, at x 0.5: the moved spot's back meets it there.
        Assert.Equal(0, lined.X, 9);
        Assert.Equal(0.2, lined.Z, 9);
        Assert.Equal(90, lined.Ry);
    }

    [Fact]
    public void A_spot_dropped_near_a_wall_turns_its_back_to_it_and_goes_flush()
    {
        var snapped = Align.Snap(new Pose(0, 0, 1.7, 0, 45, 0), Small, true, new[] { Wall(-3, 2, 3, 2.2) });

        Assert.Equal(0, snapped.Pose.Ry);
        Assert.Equal(1.5, snapped.Pose.Z, 6);
        Assert.Equal(0, snapped.Pose.X, 6);
        Assert.Equal(new GuideLine(-0.8, 2, 0.8, 2), Assert.Single(snapped.Guides));
    }

    [Fact]
    public void A_spot_dropped_past_a_wall_goes_against_the_face_on_its_side_and_one_out_of_reach_stays_turned()
    {
        var past = Align.Snap(new Pose(0, 0, 2.5, 0, 45, 0), Small, true, new[] { Wall(-3, 2, 3, 2.2) });
        var inside = Align.Snap(new Pose(0, 0, 2.1, 0, 45, 0), Small, true, new[] { Wall(-3, 2, 3, 2.2) });
        var far = Align.Snap(new Pose(0, 0, 0, 0, 45, 0), Small, true, new[] { Wall(-3, 2, 3, 2.2) });

        Assert.Equal(180, past.Pose.Ry);
        Assert.Equal(2.7, past.Pose.Z, 6);
        Assert.Equal(45, inside.Pose.Ry);
        Assert.Equal(45, far.Pose.Ry);
        Assert.Empty(far.Guides);
    }

    [Fact]
    public void A_spot_that_may_not_face_a_wall_keeps_its_turn()
    {
        var snapped = Align.Snap(new Pose(0, 0.8, 1.7, 0, 45, 0), FloorDump.FootprintOf(SlotTypes.Tabletop), false, new[] { Wall(-3, 2, 3, 2.2) });

        Assert.Equal(45, snapped.Pose.Ry);
    }

    [Fact]
    public void A_spot_dropped_near_another_lines_its_edge_up_with_it()
    {
        var snapped = Align.Snap(new Pose(0.05, 0, 0.6, 0, 0, 0), Small, true, new[] { Spot(2, 0, 3, 1) });

        Assert.Equal(0.5, snapped.Pose.Z, 9);
        Assert.Equal(0.05, snapped.Pose.X, 9);
        Assert.Equal(0, Assert.Single(snapped.Guides).Z1, 9);
    }

    [Fact]
    public void A_spot_dropped_just_short_of_another_closes_up_to_a_tiny_gap()
    {
        var snapped = Align.Snap(new Pose(1.4, 0, 0.5, 0, 0, 0), Small, true, new[] { Spot(2, 0, 3, 1) });

        Assert.Equal(2 - Align.SpotGap - 0.5, snapped.Pose.X, 9);
    }

    [Fact]
    public void A_spot_dropped_far_from_everything_stays_where_it_was_dropped()
    {
        var raw = new Pose(-10, 0, -10, 0, 45, 0);
        var snapped = Align.Snap(raw, Small, true, new[] { Spot(2, 0, 3, 1), Wall(-3, 2, 3, 2.2) });

        Assert.Equal(raw, snapped.Pose);
        Assert.Empty(snapped.Guides);
    }

    [Fact]
    public void A_spot_held_to_a_wall_stays_on_it_a_little_past_where_it_was_caught()
    {
        var walls = new[] { Wall(-3, 2, 3, 2.2) };
        var caught = Align.Snap(new Pose(0, 0, 1.1, 0, 45, 0), Small, true, walls, SnapSettings.Default, FloorHold.None);
        var held = Align.Snap(new Pose(0, 0, 0.95, 0, 45, 0), Small, true, walls, SnapSettings.Default, caught.Hold);
        var fresh = Align.Snap(new Pose(0, 0, 0.95, 0, 45, 0), Small, true, walls, SnapSettings.Default, FloorHold.None);
        var letGo = Align.Snap(new Pose(0, 0, 0.9, 0, 45, 0), Small, true, walls, SnapSettings.Default, held.Hold);

        Assert.Equal(1.5, caught.Pose.Z, 9);
        Assert.Equal(0, caught.Pose.Ry);
        Assert.NotNull(caught.WallGuide);
        Assert.Equal(1.5, held.Pose.Z, 9);
        Assert.Equal(45, fresh.Pose.Ry);
        Assert.Equal(45, letGo.Pose.Ry);
        Assert.Null(letGo.WallGuide);
        Assert.Null(letGo.Hold.Wall);
    }

    [Fact]
    public void A_spot_lines_up_beside_another_within_the_catch_and_stays_lined_up_to_the_hold()
    {
        var spots = new[] { Spot(2, 0, 3, 1) };
        var caught = Align.Snap(new Pose(1.4, 0, 0.5, 0, 0, 0), Small, true, spots, SnapSettings.Default, FloorHold.None);
        var held = Align.Snap(new Pose(1.35, 0, 0.5, 0, 0, 0), Small, true, spots, SnapSettings.Default, caught.Hold);
        var fresh = Align.Snap(new Pose(1.35, 0, 0.5, 0, 0, 0), Small, true, spots, SnapSettings.Default, FloorHold.None);
        var letGo = Align.Snap(new Pose(1.29, 0, 0.5, 0, 0, 0), Small, true, spots, SnapSettings.Default, held.Hold);

        Assert.Equal(2 - Align.SpotGap - 0.5, caught.Pose.X, 9);
        Assert.Equal(2 - Align.SpotGap, caught.GuideX!.Value.X1, 9);
        Assert.Equal(2 - Align.SpotGap - 0.5, held.Pose.X, 9);
        Assert.Equal(1.35, fresh.Pose.X, 9);
        Assert.Equal(1.29, letGo.Pose.X, 9);
        Assert.Null(letGo.GuideX);
    }

    [Fact]
    public void Turning_snap_off_in_the_settings_leaves_a_spot_where_it_was_dropped_beside_another()
    {
        var off = new SnapSettings(0, 0);
        var snapped = Align.Snap(new Pose(1.45, 0, 0.53, 0, 0, 0), Small, false, new[] { Spot(2, 0, 3, 1) }, off, FloorHold.None);

        Assert.Equal(new Pose(1.45, 0, 0.53, 0, 0, 0), snapped.Pose);
        Assert.Null(snapped.GuideX);
        Assert.Null(snapped.GuideZ);
    }
}

/// <summary>The home's colliders that count as walls: thin, long, standing on the floor and running along the axes.</summary>
public class WallsTests
{
    [Fact]
    public void A_thin_long_box_standing_on_the_floor_is_a_wall()
    {
        Same(new FloorRect(0, 0, 4, 0.2), Walls.AsWall(new WallPiece((0, 0), (4, 0), (4, 0.2), 0, 2.5), 0));
        Same(new FloorRect(1, 0, 1.2, 3), Walls.AsWall(new WallPiece((1, 0), (1, 3), (1.2, 3), 0, 2.5), 0));
    }

    private static void Same(FloorRect expected, FloorRect? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.MinX, actual!.Value.MinX, 9);
        Assert.Equal(expected.MinZ, actual.Value.MinZ, 9);
        Assert.Equal(expected.MaxX, actual.Value.MaxX, 9);
        Assert.Equal(expected.MaxZ, actual.Value.MaxZ, 9);
    }

    [Fact]
    public void Crates_short_pieces_and_diagonal_walls_are_not_walls()
    {
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (1, 0), (1, 1), 0, 2), 0));
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (0.5, 0), (0.5, 0.1), 0, 2), 0));
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (2.83, 2.83), (2.69, 2.97), 0, 2), 0));
    }

    [Fact]
    public void A_wall_off_the_axes_by_a_hair_still_counts()
    {
        var wall = Walls.AsWall(new WallPiece((0, 0), (4, 0.04), (3.998, 0.24), 0, 2.5), 0);

        Assert.NotNull(wall);
    }

    [Fact]
    public void The_floor_itself_what_hangs_high_and_another_floor_s_walls_do_not_count()
    {
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (4, 0), (4, 0.2), -0.3, 0), 0));
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (4, 0), (4, 0.2), 1.2, 2.5), 0));
        Assert.Null(Walls.AsWall(new WallPiece((0, 0), (4, 0), (4, 0.2), 3, 5.5), 0));
        Assert.NotNull(Walls.AsWall(new WallPiece((0, 0), (4, 0), (4, 0.2), 3, 5.5), 3));
    }

    [Fact]
    public void A_floor_s_height_is_the_middle_height_of_its_spots_on_the_floor()
    {
        var spots = new[]
        {
            new GameSpot("a", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0)),
            new GameSpot("b", SlotTypes.Medium, Floors.Ground, 1, new Pose(0, 0.1, 0, 0, 0, 0)),
            new GameSpot("c", SlotTypes.Bed, Floors.Ground, 1, new Pose(0, 5, 0, 0, 0, 0)),
            new GameSpot("d", SlotTypes.Wall, Floors.Ground, 1, new Pose(0, 1.5, 0, 0, 0, 0)),
            new GameSpot("e", SlotTypes.Small, Floors.Upstairs, 3, new Pose(0, 3, 0, 0, 0, 0)),
        };

        Assert.Equal(0.1, Walls.FloorY(spots, Floors.Ground));
        Assert.Equal(3, Walls.FloorY(spots, Floors.Upstairs));
        Assert.Null(Walls.FloorY(spots.Where(s => s.Type == SlotTypes.Wall), Floors.Ground));
    }
}

/// <summary>Check floor: what it calls a problem, and what it leaves alone.</summary>
public class FloorCheckTests
{
    private static GameSpot SmallAt(string name, double x, double z, double ry = 0) => new(name, SlotTypes.Small, Floors.Ground, 1, new Pose(x, 0, z, 0, ry, 0));

    /// <summary>The problems with every spot changed by the player.</summary>
    private static List<Problem> Find(IEnumerable<GameSpot> spots, params FloorRect[] walls)
    {
        var all = spots.ToArray();

        return FloorCheck.Find(EditorOn(all, all.Select(s => s.Name), walls), Floors.Ground, 0.5);
    }

    /// <summary>A floor with those of its spots changed by the player, and the rest as the game has them.</summary>
    private static Editor EditorOn(GameSpot[] spots, IEnumerable<string> changed, params FloorRect[] walls)
    {
        var layout = new FloorLayout(Homes.WageSlave, spots.Where(s => changed.Contains(s.Name)).Select(EditedSpot.From));

        return new Editor(layout, spots, new Surroundings(FloorDump.FootprintOf, _ => walls));
    }

    private static bool Has(List<Problem> problems, ProblemKind kind, string spot) => problems.Any(p => p.Kind == kind && p.Spot == spot);

    [Fact]
    public void Two_spots_reaching_into_each_other_overlap_and_two_a_tiny_gap_apart_do_not()
    {
        Assert.True(Has(Find(new[] { SmallAt("a", 0, 0), SmallAt("b", 0.5, 0) }), ProblemKind.Overlap, "a"));
        Assert.DoesNotContain(Find(new[] { SmallAt("a", 0, 0), SmallAt("b", 1 + Align.SpotGap, 0) }), p => p.Kind == ProblemKind.Overlap);
    }

    [Fact]
    public void A_spot_reaching_into_a_wall_is_called_out_and_one_flush_with_it_is_not()
    {
        Assert.True(Has(Find(new[] { SmallAt("a", 0, 0) }, new FloorRect(0.4, -1, 0.6, 1)), ProblemKind.InWall, "a"));
        Assert.DoesNotContain(Find(new[] { SmallAt("a", 0, 0) }, new FloorRect(0.5, -1, 0.7, 1)), p => p.Kind == ProblemKind.InWall);
    }

    [Fact]
    public void A_spot_standing_in_a_doorway_is_called_out()
    {
        var door = new GameSpot("door", SlotTypes.Door, Floors.Ground, 0, new Pose(0, 0, 3, 0, 0, 0));

        Assert.True(Has(Find(new[] { door, SmallAt("a", 0, 3) }), ProblemKind.Doorway, "a"));
        Assert.DoesNotContain(Find(new[] { door, SmallAt("a", 5, 0) }), p => p.Kind == ProblemKind.Doorway);
    }

    [Fact]
    public void A_spot_facing_into_a_closed_pocket_can_not_be_walked_up_to_until_the_pocket_opens()
    {
        var left = new FloorRect(-0.9, -1.0, -0.7, 0.5);
        var right = new FloorRect(0.7, -1.0, 0.9, 0.5);
        var front = new FloorRect(-1.0, -1.4, 1.0, -1.3);

        Assert.True(Has(Find(new[] { SmallAt("a", 0, 0) }, left, right, front), ProblemKind.Unreachable, "a"));
        Assert.DoesNotContain(Find(new[] { SmallAt("a", 0, 0) }, left, right), p => p.Kind == ProblemKind.Unreachable);
    }

    [Fact]
    public void A_gap_between_spots_too_narrow_to_walk_through_is_called_out_only_while_the_red_gaps_are_on()
    {
        var editor = EditorOn(new[] { SmallAt("a", 0, 0), SmallAt("b", 1.3, 0) }, new[] { "a" });

        Assert.True(Has(FloorCheck.Find(editor, Floors.Ground, 0.5), ProblemKind.Narrow, "a"));
        Assert.DoesNotContain(FloorCheck.Find(editor, Floors.Ground, 0), p => p.Kind == ProblemKind.Narrow);
    }

    [Fact]
    public void What_the_path_check_found_stands_in_for_the_guesses_about_walking_and_overlaps_stay()
    {
        // b overlaps a, and c is a narrow gap away from b.
        var spots = new[] { SmallAt("a", 0, 0), SmallAt("b", 0.5, 0), SmallAt("c", 1.8, 0) };
        var editor = EditorOn(spots, new[] { "a", "b" });
        var cutOff = new Problem(ProblemKind.CutOff, "stairs", SlotTypes.Door);

        var problems = FloorCheck.Find(editor, Floors.Ground, 0.5, new[] { cutOff });

        Assert.True(Has(FloorCheck.Find(editor, Floors.Ground, 0.5), ProblemKind.Narrow, "b"));
        Assert.Equal(new[] { ProblemKind.Overlap, ProblemKind.CutOff }, problems.Select(p => p.Kind));
        Assert.Contains(cutOff, problems);
    }

    [Fact]
    public void A_path_check_that_found_nothing_clears_the_guesses_about_walking()
    {
        var editor = EditorOn(new[] { SmallAt("a", 0, 0), SmallAt("b", 1.3, 0) }, new[] { "a" });

        Assert.NotEmpty(FloorCheck.Find(editor, Floors.Ground, 0.5));
        Assert.Empty(FloorCheck.Find(editor, Floors.Ground, 0.5, new List<Problem>()));
    }

    [Fact]
    public void Spots_the_player_has_not_changed_are_never_a_problem()
    {
        // One floor with every kind of problem: a and b overlap, b is in a doorway, c is in a wall and a narrow gap from b.
        var door = new GameSpot("door", SlotTypes.Door, Floors.Ground, 0, new Pose(0.5, 0, 0, 0, 0, 0));
        var spots = new[] { door, SmallAt("a", 0, 0), SmallAt("b", 0.5, 0), SmallAt("c", 1.8, 0) };
        var wall = new FloorRect(2.1, -1, 2.4, 1);
        var paths = new[] { new Problem(ProblemKind.Unreachable, "c", SlotTypes.Small) };

        Assert.Equal(4, Find(spots, wall).Select(p => p.Kind).Distinct().Count(k => k is ProblemKind.Overlap or ProblemKind.InWall or ProblemKind.Doorway or ProblemKind.Narrow));
        Assert.Empty(FloorCheck.Find(EditorOn(spots, Array.Empty<string>(), wall), Floors.Ground, 0.5));
        Assert.Empty(FloorCheck.Find(EditorOn(spots, Array.Empty<string>(), wall), Floors.Ground, 0.5, paths));
        Assert.Contains(paths[0], FloorCheck.Find(EditorOn(spots, new[] { "c" }, wall), Floors.Ground, 0.5, paths));
    }

    [Fact]
    public void A_changed_spot_in_the_way_of_an_unchanged_one_is_the_one_named()
    {
        var editor = EditorOn(new[] { SmallAt("a", 0, 0), SmallAt("b", 0.5, 0) }, new[] { "b" });
        var problems = FloorCheck.Find(editor, Floors.Ground, 0.5);

        Assert.True(Has(problems, ProblemKind.Overlap, "b"));
        Assert.All(problems, p => Assert.Equal("b", p.Spot));
    }

    [Fact]
    public void Cut_off_stairs_are_a_problem_though_the_player_never_changes_stairs()
    {
        var stairs = new GameSpot("stairs", SlotTypes.Door, Floors.Ground, 0, new Pose(0, 0, 3, 0, 0, 0));
        var cutOff = new Problem(ProblemKind.CutOff, "stairs", SlotTypes.Door);
        var editor = EditorOn(new[] { stairs, SmallAt("a", 0, 0) }, Array.Empty<string>());

        Assert.Equal(new[] { cutOff }, FloorCheck.Find(editor, Floors.Ground, 0.5, new[] { cutOff }));
    }

    [Fact]
    public void Every_problem_has_words_for_the_panel()
    {
        foreach (var kind in Enum.GetValues<ProblemKind>()) Assert.True(Texts.ProblemNames.ContainsKey(kind), kind.ToString());
    }

    [Fact]
    public void Spots_put_side_by_side_a_tiny_gap_apart_are_touching_not_a_narrow_gap()
    {
        var a = new FloorRect(-0.5, -0.5, 0.5, 0.5);

        Assert.Null(WalkGaps.Between(a, new FloorRect(0.5 + Align.SpotGap, -0.5, 1.5 + Align.SpotGap, 0.5), 0.5));
        Assert.NotNull(WalkGaps.Between(a, new FloorRect(0.6, -0.5, 1.6, 0.5), 0.5));
    }

    [Fact]
    public void A_tidy_floor_has_no_problems()
    {
        Assert.Empty(Find(new[] { SmallAt("a", 0, 0), SmallAt("b", 1 + Align.SpotGap, 0), SmallAt("c", 3, 0) }));
    }
}

/// <summary>The lining-up tools as the editor offers them: on the selected spot, the spot being placed, and the floor.</summary>
public class AlignEditorTests
{
    private static readonly IReadOnlyList<FloorRect> BackWall = new[] { new FloorRect(-5, 4, 5, 4.2) };

    private static GameSpot SmallAt(string name, double x, double z, double ry = 0) => new(name, SlotTypes.Small, Floors.Ground, 1, new Pose(x, 0, z, 0, ry, 0));

    private static Editor EditorWith(params GameSpot[] spots) => new(new FloorLayout(Homes.WageSlave), spots, new Surroundings(FloorDump.FootprintOf, _ => BackWall));

    private static Pose PoseOf(Editor editor, string name) => editor.AllSpots.Single(s => s.Name == name).Pose;

    [Fact]
    public void Slide_stops_a_tiny_gap_short_of_a_spot_and_flush_with_a_wall()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0), SmallAt("Map1_Small_2", 3, 0));

        editor.ClickSpot("Map1_Small_1");

        Assert.Equal(Outcome.Changed(Texts.Keys.Slid), editor.Slide(NudgeDirection.Right, 0, 1));
        Assert.Equal(2.5 - Align.SpotGap - 0.5, PoseOf(editor, "Map1_Small_1").X, 9);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.AlreadyTouching), editor.Slide(NudgeDirection.Right, 0, 1));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.NothingAhead), editor.Slide(NudgeDirection.Left, 0, 1));

        editor.Slide(NudgeDirection.Forward, 0, 1);

        Assert.Equal(3.5, PoseOf(editor, "Map1_Small_1").Z, 9);
    }

    [Fact]
    public void Slide_needs_a_selected_spot_and_does_not_go_up_or_down()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), editor.Slide(NudgeDirection.Right, 0, 1));

        editor.ClickSpot("Map1_Small_1");

        Assert.False(editor.Slide(NudgeDirection.Up, 0, 1).IsChanged);
        Assert.False(editor.Layout.CanUndo);
    }

    [Fact]
    public void Add_beside_selects_the_new_spot_so_the_next_press_adds_the_next_one_along()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0));

        editor.ClickSpot("Map1_Small_1");

        Assert.Equal(Outcome.Changed(Texts.Keys.AddedBeside), editor.AddBeside(BesideSide.Right, 0, 1, 0.5));

        var first = editor.Current!;

        Assert.True(first.IsNew);
        Assert.Equal(SlotTypes.Small, first.Type);
        Assert.Equal(1 + Align.SpotGap, first.Pose.X, 9);

        editor.AddBeside(BesideSide.Right, 0, 1, 0.5);

        Assert.Equal(2 * (1 + Align.SpotGap), editor.Current!.Pose.X, 9);
        Assert.Equal(2, editor.Layout.NewCount);
    }

    [Fact]
    public void Add_in_front_leaves_the_walk_gap_and_needs_a_selected_spot()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0, 90));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), editor.AddBeside(BesideSide.Front, 0, 1, 0.5));

        editor.ClickSpot("Map1_Small_1");
        editor.AddBeside(BesideSide.Front, 0, 1, 0.5);

        Assert.Equal(-1.5, editor.Current!.Pose.X, 9);
        Assert.Equal(90, editor.Current!.Pose.Ry);
    }

    [Fact]
    public void Line_up_with_waits_for_a_click_on_another_spot_then_copies_its_turn_and_lines_up()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0.3, 0.2), SmallAt("Map1_Small_2", 0, -3, 90));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), editor.StartAlign());

        editor.ClickSpot("Map1_Small_1");

        Assert.Equal(Outcome.Unchanged(Texts.Keys.AlignClickSpot), editor.StartAlign());
        Assert.IsType<ClickMode.Aligning>(editor.Mode);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.AlignClickSpot), editor.ClickFloor(1, 0, 1, Floors.Ground));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.AlignClickOther), editor.ClickSpot("Map1_Small_1"));
        Assert.IsType<ClickMode.Aligning>(editor.Mode);

        Assert.Equal(Outcome.Changed(Texts.Keys.Aligned), editor.ClickSpot("Map1_Small_2"));

        var pose = PoseOf(editor, "Map1_Small_1");

        Assert.IsType<ClickMode.Picking>(editor.Mode);
        Assert.Equal("Map1_Small_1", editor.Selected);
        Assert.Equal(90, pose.Ry);
        Assert.Equal(0, pose.X, 9);
        Assert.Equal(0.2, pose.Z, 9);
    }

    [Fact]
    public void Cancel_leaves_line_up_with_and_changes_nothing()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0.3, 0.2), SmallAt("Map1_Small_2", 0, -3, 90));

        editor.ClickSpot("Map1_Small_1");
        editor.StartAlign();
        editor.Cancel();

        Assert.IsType<ClickMode.Picking>(editor.Mode);
        Assert.False(editor.Layout.CanUndo);
    }

    [Fact]
    public void Placing_with_snap_turns_the_spot_s_back_to_a_wall_nearby_and_without_it_goes_where_clicked()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0, 90));

        Assert.Null(editor.Preview(2, 0, 3.7, Floors.Ground, true));

        editor.Add(SlotTypes.Small);

        var free = editor.Preview(2, 0, 3.7, Floors.Ground, false)!;
        var snapped = editor.Preview(2, 0, 3.7, Floors.Ground, true)!;

        Assert.Equal(new Pose(2, 0, 3.7, 0, 90, 0), free.Pose);
        Assert.Empty(free.Guides);
        Assert.Equal(0, snapped.Pose.Ry);
        Assert.Equal(3.5, snapped.Pose.Z, 6);
        Assert.NotEmpty(snapped.Guides);

        editor.ClickFloor(2, 0, 3.7, Floors.Ground, snap: true);

        Assert.Equal(3.5, editor.Current!.Pose.Z, 6);
        Assert.Equal(0, editor.Current!.Pose.Ry);
    }

    [Fact]
    public void A_spot_being_moved_does_not_line_up_with_itself()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0));

        editor.ClickSpot("Map1_Small_1");
        editor.Move();

        Assert.DoesNotContain(editor.BlocksFor("Map1_Small_1", SlotTypes.Small, Floors.Ground, 0), b => !b.IsWall);
        Assert.Equal(new Pose(0.1, 0, 0.1, 0, 0, 0), editor.Preview(0.1, 0, 0.1, Floors.Ground, true)!.Pose);
    }

    [Fact]
    public void Each_kind_of_spot_lines_up_with_its_own_level_and_tabletop_spots_ignore_walls()
    {
        var door = new GameSpot("door", SlotTypes.Door, Floors.Ground, 0, new Pose(9, 0, 9, 0, 0, 0));
        var window = new GameSpot("window", SlotTypes.Window, Floors.Ground, 0, new Pose(-9, 1.5, 0, 0, 0, 0));
        var wall = new GameSpot("wall", SlotTypes.Wall, Floors.Ground, 1, new Pose(0, 1.5, 3, 0, 0, 0));
        var table = new GameSpot("table", SlotTypes.Tabletop, Floors.Ground, 1, new Pose(2, 0.8, 0, 0, 0, 0));
        var upstairs = new GameSpot("up", SlotTypes.Small, Floors.Upstairs, 3, new Pose(0, 3, 0, 0, 0, 0));
        var editor = EditorWith(SmallAt("small", 0, 0), door, window, wall, table, upstairs);

        var standing = editor.BlocksFor(null, SlotTypes.Medium, Floors.Ground, 0);
        var hanging = editor.BlocksFor(null, SlotTypes.Wall, Floors.Ground, 1.5);
        var onTable = editor.BlocksFor(null, SlotTypes.Tabletop, Floors.Ground, 0.8);

        Assert.Equal(2, standing.Count(b => !b.IsWall));
        Assert.Single(standing, b => b.IsWall);
        Assert.Equal(2, hanging.Count(b => !b.IsWall));
        Assert.Single(hanging, b => b.IsWall);
        Assert.Single(onTable);
        Assert.False(onTable[0].IsWall);
    }

    [Fact]
    public void Check_floor_selects_each_problem_spot_in_turn_and_next_goes_round()
    {
        var spot = SmallAt("Map1_Small_1", 0, 0);
        var editor = new Editor(new FloorLayout(Homes.WageSlave, new[] { EditedSpot.From(spot) }), new[] { spot, SmallAt("Map1_Small_2", 0.5, 0) });

        Assert.Equal(Outcome.Unchanged(Texts.Keys.CheckFirst), editor.NextProblem());
        Assert.Equal(Outcome.Unchanged(Texts.Keys.ProblemShown), editor.Check(Floors.Ground, 0.5));
        Assert.Equal(ProblemKind.Overlap, editor.ShownProblem!.Kind);
        Assert.Equal("Map1_Small_1", editor.Selected);
        Assert.Equal(0, editor.ProblemIndex);

        for (var i = 0; i < editor.Problems.Count; i++) editor.NextProblem();

        Assert.Equal(0, editor.ProblemIndex);
    }

    [Fact]
    public void Check_floor_on_a_tidy_floor_says_so_and_next_has_nothing_to_show()
    {
        var editor = EditorWith(SmallAt("Map1_Small_1", 0, 0));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.NoProblems), editor.Check(Floors.Ground, 0.5));
        Assert.Null(editor.ShownProblem);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.NoProblems), editor.NextProblem());
    }
}

/// <summary>The panel's new buttons: the commands they send and how the view draws them.</summary>
public class AlignPanelTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));
    private static readonly GameSpot OtherSpot = new("Map1_Small_2", SlotTypes.Small, Floors.Ground, 1, new Pose(0.5, 0, 0, 0, 90, 0));

    private static Editor Selected()
    {
        var editor = new Editor(new FloorLayout(Homes.Student), new[] { SmallSpot, OtherSpot });

        editor.ClickSpot(SmallSpot.Name);

        return editor;
    }

    private static string ViewOf(Editor editor, bool snap = true) =>
        EditorView.Json(new EditorScreen(Homes.Student, editor, Texts.Keys.Selected, "x", false, Snap: snap));

    private static PageScript OnLayout(string view)
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(view);
        page.Poll();

        return page;
    }

    [Fact]
    public void The_new_verbs_parse_and_bad_arguments_do_not()
    {
        Assert.Equal(new PageCommand.Slide(NudgeDirection.Left), PageCommand.Parse("slmod|floorplan|slide|left"));
        Assert.Equal(new PageCommand.Slide(NudgeDirection.Forward), PageCommand.Parse("slmod|floorplan|slide|forward"));
        Assert.Equal(new PageCommand.Beside(BesideSide.Front), PageCommand.Parse("slmod|floorplan|beside|front"));
        Assert.IsType<PageCommand.Align>(PageCommand.Parse("slmod|floorplan|align"));
        Assert.IsType<PageCommand.Check>(PageCommand.Parse("slmod|floorplan|check"));
        Assert.IsType<PageCommand.Next>(PageCommand.Parse("slmod|floorplan|next"));
        Assert.IsType<PageCommand.Snap>(PageCommand.Parse("slmod|floorplan|snap"));

        foreach (var bad in new[] { "slide|up", "slide|down", "slide", "beside|back", "align|now", "snap|on" })
        {
            Assert.IsType<PageCommand.Unknown>(PageCommand.Parse(PageCommand.Prefix + bad));
        }
    }

    [Fact]
    public void A_selected_spot_offers_slide_add_beside_and_line_up_and_each_sends_its_command()
    {
        var page = OnLayout(ViewOf(Selected()));

        page.Click("panelButton('local|fine')");
        page.Click("panelButton('slide|left')");
        page.Click("panelButton('slide|forward')");
        page.Click("panelButton('beside|right')");
        page.Click("panelButton('beside|front')");
        page.Click("panelButton('align')");

        Assert.Equal(new PageCommand[] { new PageCommand.Slide(NudgeDirection.Left), new PageCommand.Slide(NudgeDirection.Forward), new PageCommand.Beside(BesideSide.Right), new PageCommand.Beside(BesideSide.Front), new PageCommand.Align() }, page.Sent);
        Assert.Contains("Slide until it touches", page.Text("panel().textContent"));
    }

    [Fact]
    public void While_lining_up_the_panel_offers_cancel_and_marks_the_button()
    {
        var editor = Selected();

        editor.StartAlign();

        var page = OnLayout(ViewOf(editor));

        Assert.True(page.Is("panelButton('cancel')"));
        Assert.True(page.Is("panelButton('align').classList.contains('fp-on')"));
    }

    [Fact]
    public void Next_problem_is_grayed_until_a_check_finds_one_and_then_the_problem_is_named()
    {
        var editor = Selected();
        var before = OnLayout(ViewOf(editor));

        Assert.False(before.Is("panelButton('next')"));

        editor.Turn(1);
        editor.Check(Floors.Ground, 0.5);

        var after = OnLayout(ViewOf(editor));

        Assert.False(after.Is("panelButton('next').disabled"));
        Assert.Contains("this Small spot overlaps another spot.", after.Text("panel().textContent"));

        after.Click("panelButton('check')");
        after.Click("panelButton('next')");

        Assert.Equal(new PageCommand[] { new PageCommand.Check(), new PageCommand.Next() }, after.Sent);
    }

    [Fact]
    public void The_snap_button_says_whether_snap_is_on()
    {
        var on = OnLayout(ViewOf(Selected(), true));
        var off = OnLayout(ViewOf(Selected(), false));

        Assert.Equal("Snap: on", on.Text("panelButton('snap').textContent"));
        Assert.True(on.Is("panelButton('snap').classList.contains('fp-on')"));
        Assert.Equal("Snap: off", off.Text("panelButton('snap').textContent"));
        Assert.False(off.Is("panelButton('snap').classList.contains('fp-on')"));

        off.Click("panelButton('snap')");

        Assert.IsType<PageCommand.Snap>(Assert.Single(off.Sent));
    }
}
