using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A character needs about five 10 cm steps of floor to walk between two spots. The editor paints the floor between
/// any two spots red when the gap is narrower, so a spot nobody can reach shows before it is built on.
/// </summary>
public class WalkGapsTests
{
    private static readonly Footprint Large = new(-1, -1, 1, 1);

    private static WalkBox Box(string name, double x, double z, Footprint? footprint = null) =>
        new(name, 5, (footprint ?? Large).Around(new Pose(x, 5, z, 0, 0, 0)));

    [Fact]
    public void Two_large_spots_14_cm_apart_block_the_way_between_them()
    {
        // The two new large spots on the Wage Slave's upstairs that left the Electrical Transformer out of reach.
        var gaps = WalkGaps.Narrow(new[] { Box("FloorPlan_05", -26.66, 10.19), Box("FloorPlan_06", -28.80, 10.20) }, 0.5);
        var gap = Assert.Single(gaps).Area;

        Assert.Equal(-27.80, gap.MinX, 3);
        Assert.Equal(-27.66, gap.MaxX, 3);
        Assert.Equal(9.20, gap.MinZ, 3);
        Assert.Equal(11.19, gap.MaxZ, 3);
        Assert.Equal(5, gaps[0].Y);
    }

    [Fact]
    public void A_gap_of_exactly_five_steps_is_wide_enough_even_after_float_rounding()
    {
        // Positions read back from the game's floats land a hair off the step they were nudged to.
        var x = 2.5 - 1e-6;

        Assert.Empty(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", x, 0) }, 0.5));
        Assert.Single(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", x - 0.1, 0) }, 0.5));
    }

    [Fact]
    public void Two_of_the_game_s_own_spots_too_close_show_red_too_since_either_can_be_moved()
    {
        var small = new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        var other = new GameSpot("Map1_Small_2", SlotTypes.Small, Floors.Ground, 1, new Pose(1.2, 0, 0, 0, 0, 0));
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { small, other });

        var boxes = WalkGaps.Boxes(editor, Floors.Ground, _ => new Footprint(-0.5, -0.5, 0.5, 0.5));
        var gap = Assert.Single(WalkGaps.Narrow(boxes, 0.5)).Area;

        Assert.Equal(new FloorRect(0.5, -0.5, 0.7, 0.5), Round(gap));
    }

    [Fact]
    public void Spots_apart_along_z_get_the_strip_where_they_face_each_other()
    {
        var gap = Assert.Single(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", 0.5, 2.3) }, 0.5)).Area;

        Assert.Equal(new FloorRect(-0.5, 1, 1, 1.3), Round(gap));
    }

    [Fact]
    public void Corner_to_corner_counts_the_straight_line_between_the_corners()
    {
        // 30 cm apart each way is 42 cm corner to corner: too narrow. 40 cm each way is 57 cm: wide enough.
        var gap = Assert.Single(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", 2.3, 2.3) }, 0.5)).Area;

        Assert.Equal(new FloorRect(1, 1, 1.3, 1.3), Round(gap));
        Assert.Empty(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", 2.4, 2.4) }, 0.5));
    }

    [Fact]
    public void Spots_that_overlap_or_only_touch_at_a_corner_leave_no_gap_to_paint()
    {
        Assert.Null(WalkGaps.Between(new FloorRect(0, 0, 2, 2), new FloorRect(1, 1, 3, 3), 0.5));
        Assert.Null(WalkGaps.Between(new FloorRect(0, 0, 2, 2), new FloorRect(2.2, 2, 4, 4), 0.5));
    }

    [Fact]
    public void A_minimum_of_zero_paints_nothing()
    {
        Assert.Empty(WalkGaps.Narrow(new[] { Box("a", 0, 0), Box("b", 2.1, 0) }, 0));
    }

    [Fact]
    public void A_turned_box_covers_its_turned_floor()
    {
        // A box reaching 2 m along its own x from its point and 1 m along its z, turned a quarter right: its x now
        // points to world -z and its z to world x.
        var area = new Footprint(0, 0, 2, 1).Around(new Pose(10, 0, 20, 0, 90, 0));

        Assert.Equal(new FloorRect(10, 18, 11, 20), Round(area));
    }

    [Fact]
    public void Boxes_are_the_floor_standing_spots_of_that_floor_as_they_are_now()
    {
        var small = new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        var wall = new GameSpot("Map1_Wall_1", SlotTypes.Wall, Floors.Ground, 1, new Pose(3, 1.5, 0, 0, 0, 0));
        var upstairs = new GameSpot("Map102_Small_1", SlotTypes.Small, Floors.Upstairs, 1, new Pose(0, 5, 0, 0, 0, 0));
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { small, wall, upstairs });

        editor.ClickSpot(small.Name);
        editor.Nudge(NudgeDirection.Right, 0, 1);
        editor.Add(SlotTypes.Large);
        editor.ClickFloor(4, 0, 0, Floors.Ground);

        var boxes = WalkGaps.Boxes(editor, Floors.Ground, type => new Footprint(-0.5, -0.5, 0.5, 0.5));

        Assert.Equal(2, boxes.Count);
        Assert.Equal(0.1, boxes.Single(box => box.Name == small.Name).Area.MaxX - 0.5, 6);
    }

    [Fact]
    public void A_type_with_no_box_to_measure_is_left_out()
    {
        var small = new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { small });

        Assert.Empty(WalkGaps.Boxes(editor, Floors.Ground, _ => null));
    }

    private static FloorRect Round(FloorRect r) => new(System.Math.Round(r.MinX, 3), System.Math.Round(r.MinZ, 3), System.Math.Round(r.MaxX, 3), System.Math.Round(r.MaxZ, 3));
}

/// <summary>The grid's squares are the normal step, lined up on the selected spot so each press moves it one square.</summary>
public class FloorGridTests
{
    [Fact]
    public void Lines_every_10_cm_through_the_spot_with_every_fifth_stronger()
    {
        var lines = FloorGrid.Lines(1.23, 4.56, 1.0);
        var alongZ = lines.Where(line => !line.AlongX).OrderBy(line => line.At).ToList();

        Assert.Equal(21, alongZ.Count);
        Assert.Contains(alongZ, line => System.Math.Abs(line.At - 1.23) < 1e-9 && line.IsMajor);
        Assert.Equal(0.1, alongZ[1].At - alongZ[0].At, 9);
        Assert.Equal(5, alongZ.Count(line => line.IsMajor));
        Assert.True(alongZ.Single(line => System.Math.Abs(line.At - 1.73) < 1e-9).IsMajor);
        Assert.False(alongZ.Single(line => System.Math.Abs(line.At - 1.33) < 1e-9).IsMajor);
        Assert.All(alongZ, line => Assert.Equal((3.56, 5.56), (System.Math.Round(line.From, 6), System.Math.Round(line.To, 6))));
    }

    [Fact]
    public void A_large_spot_s_edges_fall_on_strong_lines()
    {
        var majors = FloorGrid.Lines(0, 0, 3).Where(line => line.AlongX && line.IsMajor).Select(line => System.Math.Round(line.At, 6)).ToList();

        Assert.Contains(1.0, majors);
        Assert.Contains(-1.0, majors);
        Assert.Contains(0.5, majors);
    }
}

/// <summary>The panel says what a step is in grid squares, and warns when the floor in view shows red.</summary>
public class WalkHintTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));

    [Fact]
    public void The_step_hint_follows_the_chosen_step()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { SmallSpot });

        Assert.Equal("One press moves 10 cm (one grid square) or turns 15 degrees.", Hint(editor, "stepHint"));

        editor.ChangeStep(2);

        Assert.Equal("One press moves 1 m (ten grid squares) or turns 90 degrees.", Hint(editor, "stepHint"));
        Assert.Equal("1 m", Root(editor, 0).GetProperty("steps")[2].GetProperty("label").GetString());
    }

    [Fact]
    public void The_red_gap_warning_shows_only_while_there_is_red_and_counts_squares()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { SmallSpot });

        Assert.False(Root(editor, 0).TryGetProperty("gapHint", out _));
        Assert.Contains("under 5 squares", Root(editor, 2).GetProperty("gapHint").GetString());
    }

    [Fact]
    public void A_one_square_gap_setting_says_one_square()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { SmallSpot });

        Assert.Contains("(under 1 square)", Root(editor, 1, minGap: 0.1).GetProperty("gapHint").GetString());
        Assert.Contains("(under 3 squares)", Root(editor, 1, minGap: 0.3).GetProperty("gapHint").GetString());
    }

    [Fact]
    public void A_spot_turned_one_degree_says_one_degree()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { SmallSpot });
        editor.ClickSpot(SmallSpot.Name);
        editor.ChangeStep(0);

        editor.Turn(1);
        Assert.Equal("turned 1 degree", Root(editor, 0).GetProperty("sel").GetProperty("turn").GetString());

        editor.Turn(1);
        Assert.Equal("turned 2 degrees", Root(editor, 0).GetProperty("sel").GetProperty("turn").GetString());
    }

    private static string? Hint(Editor editor, string key) => Root(editor, 0).GetProperty(key).GetString();

    private static System.Text.Json.JsonElement Root(Editor editor, int gaps, double minGap = 0.5) =>
        System.Text.Json.JsonDocument.Parse(EditorView.Json(new EditorScreen(Homes.WageSlave, editor, Texts.Keys.ClickToSelect, "x", false, gaps, minGap))).RootElement;
}

/// <summary>The arrow on the selected spot shows which way it faces, so it must point out of the spot's front (its -z side, away from the wall its back goes against) and turn with it.</summary>
public class FacingArrowTests
{
    private static (double X, double Z) Tip(System.Collections.Generic.List<FloorTriangle> arrow) => arrow[2].B;

    [Fact]
    public void An_unturned_spot_points_out_of_its_front_toward_world_minus_z()
    {
        var arrow = FacingArrow.Triangles(new Pose(2, 0, 3, 0, 0, 0), 0.6);
        var tip = Tip(arrow);

        Assert.Equal(2, tip.X, 6);
        Assert.Equal(3 - 0.6 - FacingArrow.Overhang, tip.Z, 6);
        Assert.All(arrow, t => Assert.All(new[] { t.A, t.B, t.C }, p => Assert.True(p.Z <= 3 + 1e-9)));
    }

    [Fact]
    public void A_spot_turned_a_quarter_right_points_to_world_minus_x()
    {
        var tip = Tip(FacingArrow.Triangles(new Pose(2, 0, 3, 0, 90, 0), 0.6));

        Assert.Equal(2 - 0.6 - FacingArrow.Overhang, tip.X, 6);
        Assert.Equal(3, tip.Z, 6);
    }

    [Fact]
    public void A_box_of_unknown_size_gets_half_a_meter()
    {
        var tip = Tip(FacingArrow.Triangles(new Pose(0, 0, 0, 0, 180, 0), null));

        Assert.Equal(0.5 + FacingArrow.Overhang, tip.Z, 6);
    }
}
