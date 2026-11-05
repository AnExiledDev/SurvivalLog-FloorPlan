using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The home's own boxes and floor as its physics would have them: what is in the way is every box over the area from
/// just above the floor to table height, by name, and the home's floor is one rectangle (or not known at all when Floor
/// is null).
/// </summary>
internal sealed class FakeShape : IHomeShape
{
    public List<SceneBox> Things { get; } = new();

    public FloorRect? Floor { get; init; }

    public IReadOnlyList<SceneBox> Boxes(int map, double floorY) => Things;

    public IReadOnlyList<SceneBox> BlockersAt(FloorQuad area, double floorY) =>
        Things.Where(b => b.MinY < floorY + 1.0 && b.MaxY > floorY + 0.08 && area.Overlaps(b.Area, 0)).OrderBy(b => b.Name, StringComparer.Ordinal).ToList();

    public bool? IsHomeFloor(int map, double x, double z, double floorY) =>
        Floor is { } f ? x >= f.MinX && x <= f.MaxX && z >= f.MinZ && z <= f.MaxZ : null;
}

/// <summary>
/// Free placement lines its squares up on the home's walls and railings, keeps pieces off the home's own walls and props,
/// and knows the home's floor from the slab it stands on.
/// </summary>
public class FreeWallsTests
{
    private static SceneBox Box(string name, double minX, double minZ, double maxX, double maxZ, double minY = 0, double maxY = 2.5) =>
        new(name, new FloorQuad((minX, minZ), (maxX, minZ), (maxX, maxZ), (minX, maxZ)), minY, maxY);

    /// <summary>A wall 20 cm thick from x 2.0 to 2.2, running along z from -1 to 5.</summary>
    private static readonly SceneBox Wall = Box("Wall_01", 2.0, -1, 2.2, 5);

    private static GameSpot Spot(double x, double z) => new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(x, 0, z, 0, 0, 0));

    private static FreeContext Context(FakeShape? shape, FreeScene? scene = null, bool nudge = true, double step = 1.0, GameSpot? spot = null) =>
        new("student", SlotTypes.Small, null, new[] { spot ?? Spot(0.5, 0.5) }, scene ?? FreeScene.Empty, null, FreeGrid.DefaultFootprint, (_, _) => null, step, 0.5, 0.5, null, null, shape, nudge);

    private static FreeScene Scene(params FreeObstacle[] obstacles) => new(obstacles, Array.Empty<StandPoint>());

    private static FreeObstacle Thing(string name, double x, double z, double half = 0.5) => new(name, ObstacleKind.Furniture, 0, FloorQuad.Square(x, z, half, 0));

    /// <summary>The squares drawn around a piece aimed at (x, z), on the grid that piece was put on, as the editor draws them.</summary>
    private static List<FreeCell> CellsAt(FreeContext context, double x, double z) =>
        FreePlacement.Cells(context, Floors.Ground, FreePlacement.Aim(context, Floors.Ground, x, 0, z, 0).Grid, x, 0, z);

    private static FreePiece Piece(double x, double z) => new(null, new Pose(x, 0, z, 0, 0, 0), FreeGrid.DefaultFootprint(SlotTypes.Small), null);

    [Fact]
    public void Only_thin_long_boxes_standing_on_the_floor_are_walls()
    {
        Assert.True(FreeWalls.IsWall(Wall, 0));
        Assert.False(FreeWalls.IsWall(Box("HomeGround_01", -5, -5, 5, 5, -0.5, 0.01), 0));
        Assert.False(FreeWalls.IsWall(Box("Cupboard", 2.0, 0, 2.3, 2, 1.3, 1.9), 0));
        Assert.False(FreeWalls.IsWall(Box("Post", 2.0, 0, 2.2, 0.3), 0));
        Assert.False(FreeWalls.IsWall(Box("Table", 0, 0, 1.2, 0.8, 0, 0.75), 0));
    }

    [Fact]
    public void The_squares_line_up_on_the_face_of_a_wall_on_either_side()
    {
        var walls = new FreeWallSet(new[] { Wall }, 0, 0);
        var grid = new FreeGridFrame(0, 0.3, 0.3, 1.0);

        var left = walls.FacesAt(1.4, 1);
        var right = walls.FacesAt(2.7, 1);

        Assert.Equal(1, walls.Count);
        Assert.Equal(2.0, left.HighU!.Value, 6);
        Assert.Null(left.LowU);
        Assert.Equal(2.2, right.LowU!.Value, 6);
        Assert.Equal(0.0, FreeWalls.Align(grid, left).OffsetU, 6);
        Assert.Equal(0.2, FreeWalls.Align(grid, right).OffsetU, 6);
        Assert.Equal(0.3, FreeWalls.Align(grid, right).OffsetV, 6);
    }

    [Fact]
    public void The_squares_line_up_on_the_room_s_low_wall_wherever_the_mouse_is_in_the_room()
    {
        var walls = new FreeWallSet(new[] { Box("Far", 0, -1, 0.1, 5), Box("Near", 1.0, -1, 1.15, 5), Box("Other", 5.0, -1, 5.2, 5) }, 0, 0);
        var grid = new FreeGridFrame(0, 0.5, 0.5, 1.0);

        var nearLow = walls.FacesAt(1.5, 1);
        var nearHigh = walls.FacesAt(4.6, 1);

        // Of the two walls on the low side, the nearer one's face counts.
        Assert.Equal(1.15, nearLow.LowU!.Value, 6);
        Assert.Equal(5.0, nearLow.HighU!.Value, 6);
        // The grid keeps the low wall's face even with the mouse by the high wall, so it does not move as the mouse
        // crosses the room.
        Assert.Equal(0.15, FreeWalls.Align(grid, nearLow).OffsetU, 6);
        Assert.Equal(0.15, FreeWalls.Align(grid, nearHigh).OffsetU, 6);
    }

    [Fact]
    public void A_wall_counts_a_doorway_past_its_end_but_not_further()
    {
        var walls = new FreeWallSet(new[] { Wall }, 0, 0);

        Assert.NotNull(walls.FacesAt(1.4, 5.8).HighU);
        Assert.Null(walls.FacesAt(1.4, 7).HighU);
        Assert.Equal(new FreeGridFrame(0, 0.3, 0.3, 1.0), FreeWalls.Align(new FreeGridFrame(0, 0.3, 0.3, 1.0), walls.FacesAt(1.4, 7)));
    }

    [Fact]
    public void A_wall_at_an_angle_to_the_grid_does_not_line_it_up()
    {
        var skew = new SceneBox("Skew", FloorQuad.Of(new Footprint(-0.1, -3, 0.1, 3), new Pose(2.1, 0, 1, 0, 30, 0)), 0, 2.5);

        Assert.Equal(0, new FreeWallSet(new[] { skew }, 0, 0).Count);
        Assert.Equal(1, new FreeWallSet(new[] { skew }, 0, 30).Count);
    }

    [Fact]
    public void A_piece_that_leaves_less_than_a_square_by_a_wall_goes_flush_with_it_but_furniture_pulls_only_from_half_a_square()
    {
        var grid = new FreeGridFrame(0, 0, 0, 0.25);
        var box = FreeGrid.DefaultFootprint(SlotTypes.Small);
        var low = new FreeFaces(0.12, null, null, null);

        Assert.Equal(1.5, FreeGrid.Snap(grid, box, 0, 1.55, 0, 0.5).X, 6);
        Assert.Equal(1.6, FreeGrid.Snap(grid, box, 0, 1.55, 0, 0.5, new FreeFaces(null, 2.1, null, null)).X, 6);
        Assert.Equal(0.62, FreeGrid.Snap(grid, box, 0, 0.6, 0, 0.5, low).X, 6);
        // 13 cm left by the wall holds no square, so the piece goes flush; 38 cm holds one, so it stays.
        Assert.Equal(0.62, FreeGrid.Snap(grid, box, 0, 0.7, 0, 0.5, low).X, 6);
        Assert.Equal(1.0, FreeGrid.Snap(grid, box, 0, 0.9, 0, 0.5, low).X, 6);
        // The same 13 cm by the side of furniture is past half a square, so a walkway there can be kept.
        Assert.Equal(0.75, FreeGrid.Snap(grid, box, 0, 0.7, 0, 0.5, low, new FreeFaces(null, null, null, null)).X, 6);
    }

    [Fact]
    public void A_piece_that_does_not_fit_moves_one_square_over_where_it_still_covers_the_mouse()
    {
        var scene = Scene(Thing("Chair", 2.5, 0.5));

        var nudged = FreePlacement.Aim(Context(null, scene), Floors.Ground, 2.6, 0, 0.5, 0);
        var kept = FreePlacement.Aim(Context(null, scene, nudge: false), Floors.Ground, 2.6, 0, 0.5, 0);

        Assert.True(nudged.Verdict.IsOk);
        Assert.Equal((3.5, 0.5), (nudged.Spot.Pose.X, nudged.Spot.Pose.Z));
        Assert.Equal(FreeProblem.Overlap, kept.Verdict.Problem);
        Assert.Equal((2.5, 0.5), (kept.Spot.Pose.X, kept.Spot.Pose.Z));
    }

    [Fact]
    public void A_piece_with_nothing_free_next_to_the_mouse_stays_where_it_was_refused()
    {
        var aim = FreePlacement.Aim(Context(null, Scene(Thing("Sofa", 2.5, 0.5, 1.5))), Floors.Ground, 2.6, 0, 0.5, 0);

        Assert.Equal(FreeProblem.Overlap, aim.Verdict.Problem);
        Assert.Equal((2.5, 0.5), (aim.Spot.Pose.X, aim.Spot.Pose.Z));
    }

    [Fact]
    public void The_home_s_own_props_and_walls_are_in_the_way_but_what_hangs_high_or_only_touches_is_not()
    {
        var shape = new FakeShape { Things = { Box("Shoes", 2.4, 0.4, 2.7, 0.7, 0, 0.2) } };
        var wall = new FakeShape { Things = { Box("Wall_02", 2.4, -1, 2.6, 3) } };
        var high = new FakeShape { Things = { Box("Cupboard", 2.0, 0, 3.0, 1.0, 1.3, 1.9) } };
        var touching = new FakeShape { Things = { Box("Railing", 2.95, -1, 3.4, 3) } };

        Assert.Equal((FreeProblem.Blocked, "Shoes"), FreeCheck.Blocker(Piece(2.5, 0.5), shape, FreeScene.Empty));
        Assert.Equal((FreeProblem.Wall, "Wall_02"), FreeCheck.Blocker(Piece(2.5, 0.5), wall, FreeScene.Empty));
        Assert.Null(FreeCheck.Blocker(Piece(2.5, 0.5), high, FreeScene.Empty));
        Assert.Null(FreeCheck.Blocker(Piece(2.5, 0.5), touching, FreeScene.Empty));
    }

    [Fact]
    public void Furniture_placed_with_no_spot_of_its_own_is_in_the_way_but_furniture_on_a_spot_is_left_to_the_spot()
    {
        var placed = new FakeShape { Things = { Box("Workbench", 2.1, 0.1, 2.9, 0.9, 0, 0.9) with { IsPlaced = true } } };
        var prop = new FakeShape { Things = { Box("Shoes", 2.4, 0.4, 2.7, 0.7, 0, 0.2) } };
        var onSpot = Scene(Thing("Map1_Small_2", 2.5, 0.5, 0.45));
        var offSpot = Scene(Thing("Map1_Small_2", 4.5, 0.5, 0.45));

        Assert.Equal((FreeProblem.Blocked, "Workbench"), FreeCheck.Blocker(Piece(2.5, 0.5), placed, FreeScene.Empty));
        Assert.Equal((FreeProblem.Blocked, "Workbench"), FreeCheck.Blocker(Piece(2.5, 0.5), placed, offSpot));
        Assert.Null(FreeCheck.Blocker(Piece(2.5, 0.5), placed, onSpot));
        Assert.Equal((FreeProblem.Blocked, "Shoes"), FreeCheck.Blocker(Piece(2.5, 0.5), prop, onSpot));
    }

    [Fact]
    public void What_hangs_half_a_meter_over_the_floor_leaves_the_squares_under_it_free_but_a_wall_does_not()
    {
        var torch = new FakeShape { Things = { Box("Torch", 2.4, 0.4, 2.6, 0.6, 0.92, 1.3) } };
        var lowShelf = new FakeShape { Things = { Box("Shelf", 2.4, 0.4, 2.6, 0.6, 0.4, 0.9) } };
        var raisedRailing = new FakeShape { Things = { Box("Railing_02", 2.4, -1, 2.6, 3, 0.6, 1.4) } };

        Assert.Null(FreeCheck.Blocker(Piece(2.5, 0.5), torch, FreeScene.Empty));
        Assert.Equal((FreeProblem.Blocked, "Shelf"), FreeCheck.Blocker(Piece(2.5, 0.5), lowShelf, FreeScene.Empty));
        Assert.Equal((FreeProblem.Wall, "Railing_02"), FreeCheck.Blocker(Piece(2.5, 0.5), raisedRailing, FreeScene.Empty));
    }

    [Fact]
    public void A_piece_within_half_a_square_of_furniture_beside_it_goes_flush_with_it()
    {
        var near = Scene(Thing("Sofa", 3.1, 0.5));
        var far = Scene(Thing("Sofa", 3.3, 0.5));
        var behind = Scene(Thing("Sofa", 3.1, 2.6));

        Assert.Equal(2.1, FreePlacement.Aim(Context(null, near, nudge: false, step: 0.25), Floors.Ground, 2.0, 0, 0.5, 0).Spot.Pose.X, 6);
        Assert.Equal(2.0, FreePlacement.Aim(Context(null, far, nudge: false, step: 0.25), Floors.Ground, 2.0, 0, 0.5, 0).Spot.Pose.X, 6);
        Assert.Equal(2.0, FreePlacement.Aim(Context(null, behind, nudge: false, step: 0.25), Floors.Ground, 2.0, 0, 0.5, 0).Spot.Pose.X, 6);
    }

    [Fact]
    public void Furniture_beside_the_piece_gives_the_face_nearer_than_a_wall_on_each_side()
    {
        var grid = new FreeGridFrame(0, 0, 0, 0.25);
        var context = Context(null, Scene(Thing("Sofa", 3.1, 0.5), Thing("Chair", 0.4, 0.5, 0.3), Thing("Lamp", 2.0, 3.0, 0.2)));
        var area = FloorQuad.Of(new Footprint(-0.5, -0.5, 0.5, 0.5), new Pose(2.0, 0, 0.5, 0, 0, 0));

        var faces = FreePlacement.FacesBeside(context, grid, area, 0, new FreeFaces(1.2, 2.9, null, null));

        Assert.Equal(new FreeFaces(1.2, 2.6, null, 2.8), faces);
    }

    [Fact]
    public void A_stand_point_on_a_prop_is_refused_and_marked_but_a_wall_there_is_left_to_the_game()
    {
        var bucket = new FakeShape { Things = { Box("Bucket", 2.4, 1.5, 2.6, 1.7, 0, 0.3) } };
        var wall = new FakeShape { Things = { Box("Wall_03", 1, 1.6, 4, 1.8) } };
        FloorSpot? StandOf(int type, Pose pose) => new FloorSpot(pose.X, pose.Y, pose.Z + 1.1);

        var onBucket = FreePlacement.Aim(Context(bucket, nudge: false, step: 0.25) with { StandOf = StandOf }, Floors.Ground, 2.6, 0, 0.5, 0);
        var onWall = FreePlacement.Aim(Context(wall, nudge: false, step: 0.25) with { StandOf = StandOf }, Floors.Ground, 2.6, 0, 0.5, 0);

        Assert.Equal(FreeProblem.StandTaken, onBucket.Verdict.Problem);
        Assert.Equal("Bucket", onBucket.Verdict.With);
        Assert.Equal(onBucket.Piece.Stand, onBucket.Verdict.At);
        Assert.True(onWall.Verdict.IsOk);
        Assert.Null(onWall.Verdict.At);
    }

    [Fact]
    public void A_click_on_a_prop_is_refused_and_names_it()
    {
        var shape = new FakeShape { Floor = new FloorRect(-1, -1, 6, 3), Things = { Box("Guitar", 2.4, 0.4, 2.7, 0.7, 0, 1.1) } };
        var aim = FreePlacement.Aim(Context(shape, nudge: false), Floors.Ground, 2.6, 0, 0.5, 0);

        Assert.Equal(FreeProblem.Blocked, aim.Verdict.Problem);
        Assert.Equal("Guitar", aim.Verdict.With);
        Assert.NotEqual("", Texts.FreeProblemText(FreeProblem.Blocked, false));
    }

    [Fact]
    public void The_home_s_floor_decides_what_is_outside_when_it_is_known()
    {
        var shape = new FakeShape { Floor = new FloorRect(0, 0, 4, 4) };

        Assert.True(FreePlacement.Aim(Context(shape, nudge: false), Floors.Ground, 3.5, 0, 0.5, 0).Verdict.IsOk);
        Assert.Equal(FreeProblem.Outside, FreePlacement.Aim(Context(shape, nudge: false), Floors.Ground, 4.5, 0, 0.5, 0).Verdict.Problem);
    }

    [Fact]
    public void Without_the_home_s_floor_the_nearest_spots_decide_what_is_outside()
    {
        var unknown = new FakeShape();

        Assert.True(FreePlacement.Aim(Context(unknown, nudge: false), Floors.Ground, 4.5, 0, 0.5, 0).Verdict.IsOk);
        Assert.Equal(FreeProblem.Outside, FreePlacement.Aim(Context(unknown, nudge: false), Floors.Ground, 9.5, 0, 0.5, 0).Verdict.Problem);
    }

    [Fact]
    public void The_grid_shown_covers_the_home_s_floor_and_marks_squares_nothing_may_cover()
    {
        var shape = new FakeShape { Floor = new FloorRect(0, 0, 4, 4) };
        var cells = CellsAt(Context(shape, Scene(Thing("Chair", 1.5, 1.5))), 2.2, 2.2);
        var refused = cells.Where(c => !c.IsOk).ToList();

        Assert.Equal(16, cells.Count);
        Assert.All(cells, c => Assert.Equal((1.0, 1.0), (Math.Round(c.Box.MaxX - c.Box.MinX, 6), Math.Round(c.Box.MaxZ - c.Box.MinZ, 6))));
        Assert.Single(refused);
        Assert.Equal((1.5, 1.5, FreeProblem.Overlap, "Chair"), (refused[0].Pose.X, refused[0].Pose.Z, refused[0].Problem, refused[0].With));
    }

    [Fact]
    public void A_square_a_wall_runs_across_is_split_at_the_wall_and_not_refused()
    {
        // The wall is 0.2 m thick, so the squares past it can't line up on both of its faces. The square it runs through
        // is split into the part on each side, and neither part is red: the wall is not floor anyone can use.
        var shape = new FakeShape { Floor = new FloorRect(0, 0, 5, 4), Things = { Wall } };
        var cells = CellsAt(Context(shape, spot: Spot(0.3, 0.5)), 1.4, 1.5);
        var split = cells.Where(c => Math.Abs(c.Pose.X - 2.5) < 1e-6 && Math.Abs(c.Pose.Z - 1.5) < 1e-6).ToList();

        Assert.All(cells, c => Assert.Equal(0.5, Math.Abs(c.Pose.X - Math.Floor(c.Pose.X)), 6));
        Assert.All(cells, c => Assert.Equal(0.5, Math.Abs(c.Pose.Z - Math.Floor(c.Pose.Z)), 6));
        Assert.Contains(cells, c => c.IsOk && Math.Abs(c.Pose.X - 1.5) < 1e-6);
        Assert.Single(split);
        Assert.True(split[0].IsOk);
        Assert.Equal(-0.3, split[0].Box.MinX, 6);
        Assert.Equal(0.5, split[0].Box.MaxX, 6);
        Assert.DoesNotContain(cells, c => c.Problem == FreeProblem.Wall);
        Assert.DoesNotContain(cells, c => c.Area.Overlaps(Wall.Area, 0.01));
    }

    [Fact]
    public void The_grid_stays_put_across_the_room_and_the_far_wall_still_takes_a_piece_flush()
    {
        // A room 5.3 m wide: the grid lines up on the west wall wherever the mouse is, so the last 30 cm by the east wall
        // are a strip of floor of their own, and a piece that would leave that strip goes flush with the east wall.
        var shape = new FakeShape { Floor = new FloorRect(0, 0, 5.3, 4), Things = { Box("Wall_W", -0.2, -1, 0, 5), Box("Wall_E", 5.3, -1, 5.5, 5) } };
        var context = Context(shape, nudge: false);
        var west = FreePlacement.Aim(context, Floors.Ground, 1.5, 0, 1.5, 0);
        var east = FreePlacement.Aim(context, Floors.Ground, 4.9, 0, 1.5, 0);
        var cells = FreePlacement.Cells(context, Floors.Ground, east.Grid, 4.9, 0, 1.5);
        var strip = cells.Where(c => Math.Abs(c.Pose.X - 5.5) < 1e-6 && Math.Abs(c.Pose.Z - 1.5) < 1e-6).ToList();

        Assert.Equal(west.Grid, east.Grid);
        Assert.Equal(0.0, east.Grid.OffsetU, 6);
        Assert.Equal(4.8, east.Spot.Pose.X, 6);
        Assert.Equal(3.5, FreePlacement.Aim(context, Floors.Ground, 3.6, 0, 1.5, 0).Spot.Pose.X, 6);
        Assert.Single(strip);
        Assert.True(strip[0].IsOk);
        Assert.Equal((-0.5, -0.2), (Math.Round(strip[0].Box.MinX, 6), Math.Round(strip[0].Box.MaxX, 6)));
    }

    [Fact]
    public void A_few_centimeters_of_a_furniture_box_under_a_square_do_not_refuse_it_but_a_door_s_clearance_does()
    {
        // The game's spot boxes are a little bigger than the furniture on them and rarely meet the grid's lines, so 5 cm
        // of shelf box under a square leaves it free. 20 cm is really in the way, and the floor kept clear at a door
        // allows nothing.
        static FreeVerdict With(ObstacleKind kind, double x) =>
            FreeCheck.Check(Piece(0.5, 0.5), new FreeScene(new[] { new FreeObstacle("Shelf", kind, 0, FloorQuad.Square(x, 0.5, 0.5, 0)) }, Array.Empty<StandPoint>()), null, 0.5, 0.5);

        Assert.True(With(ObstacleKind.Furniture, 1.45).IsOk);
        Assert.Equal(FreeProblem.Overlap, With(ObstacleKind.Furniture, 1.3).Problem);
        Assert.Equal(FreeProblem.Door, With(ObstacleKind.Door, 1.45).Problem);
    }

    [Fact]
    public void A_square_s_outline_lies_inside_it_and_leaves_its_middle_clear()
    {
        var pose = new Pose(1.5, 0, 0.5, 0, 0, 0);
        var lines = FreeGrid.Outline(pose, 0.5, 0.02);
        var square = FloorQuad.Square(1.5, 0.5, 0.5 + 1e-6, 0);

        Assert.Equal(4, lines.Count);
        Assert.All(lines, line => Assert.All(line.Corners, p => Assert.True(square.Contains(p.X, p.Z, -1e-6))));
        Assert.DoesNotContain(lines, line => line.Contains(1.5, 0.5, 0));
        Assert.Contains(lines, line => line.Contains(1.99, 0.5, 0));
    }

    [Fact]
    public void The_panel_names_what_is_in_the_way_only_when_asked_and_only_on_a_refusal()
    {
        static JsonElement Free(FreeView view) => JsonDocument.Parse(EditorView.Json(new EditorScreen(Homes.WageSlave, null, "", "x", false, Free: view))).RootElement.GetProperty("free");

        Assert.Equal("In the way: Guitar", Free(new FreeView(FreeProblem.Blocked, 0, "Guitar")).GetProperty("with").GetString());
        Assert.False(Free(new FreeView(FreeProblem.Blocked, 0)).TryGetProperty("with", out _));
        Assert.False(Free(new FreeView(FreeProblem.None, 0, "Guitar")).TryGetProperty("with", out _));
    }
}
