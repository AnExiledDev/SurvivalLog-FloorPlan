using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The one snapper every surface uses. Each axis lines up on its own with the nearest match in reach, and a line once
/// caught is held a little further than it catches, so a piece does not flick on and off it.
/// </summary>
public class SurfaceSnapTests
{
    /// <summary>A 1 m by 1 m piece on the wall to line up with.</summary>
    private static readonly SnapTarget Neighbor = new(new SnapRect(0, 1, 1, 2), SnapKind.Piece);

    private static SnapResult Snap(SnapRect raw, SnapHold hold, params SnapTarget[] targets) =>
        SurfaceSnap.Snap(raw, targets, SnapSettings.Default, hold, true);

    /// <summary>A 0.2 m wide piece standing well clear above the neighbor, its left edge that far right of the neighbor's.</summary>
    private static SnapRect Above(double offset) => new(offset, 2.5, offset + 0.2, 2.9);

    [Fact]
    public void A_left_edge_within_the_catch_lines_up_and_one_further_off_does_not()
    {
        var caught = Snap(Above(0.11), SnapHold.None, Neighbor);
        var missed = Snap(Above(0.13), SnapHold.None, Neighbor);

        Assert.Equal(0, caught.Rect.MinU, 9);
        Assert.Equal(0, caught.U!.Value.Line, 9);
        Assert.Equal(Neighbor, caught.U!.Value.With);
        Assert.Equal(0.13, missed.Rect.MinU, 9);
        Assert.Null(missed.U);
    }

    [Fact]
    public void A_caught_line_is_held_to_the_hold_distance_then_let_go()
    {
        var caught = Snap(Above(0.1), SnapHold.None, Neighbor);
        var held = Snap(Above(0.17), caught.Hold, Neighbor);
        var letGo = Snap(Above(0.19), held.Hold, Neighbor);

        Assert.Equal(0, held.Rect.MinU, 9);
        Assert.Equal(0.19, letGo.Rect.MinU, 9);
        Assert.Null(letGo.U);
        Assert.False(letGo.Hold.U.IsOn);

        // With nothing held, 0.17 m is out of reach.
        Assert.Null(Snap(Above(0.17), SnapHold.None, Neighbor).U);
    }

    [Fact]
    public void The_held_line_wins_over_a_nearer_new_one_while_it_is_in_reach()
    {
        var other = new SnapTarget(new SnapRect(0.25, 1, 1.25, 2), SnapKind.Piece);
        var caught = Snap(Above(0.05), SnapHold.None, Neighbor);
        var held = Snap(Above(0.16), caught.Hold, Neighbor, other);

        Assert.Equal(0, held.Rect.MinU, 9);
        Assert.Equal(0.25, Snap(Above(0.16), SnapHold.None, Neighbor, other).Rect.MinU, 9);
    }

    [Fact]
    public void Catch_and_hold_come_from_the_settings()
    {
        var wide = new SnapSettings(0.3, 0.4);

        Assert.Equal(0, SurfaceSnap.Snap(Above(0.18), new[] { Neighbor }, wide, SnapHold.None, true).Rect.MinU, 9);
        Assert.Null(SurfaceSnap.Snap(Above(0.05), new[] { Neighbor }, new SnapSettings(0, 0), SnapHold.None, true).U);
    }

    [Fact]
    public void Each_axis_snaps_on_its_own()
    {
        // Lined up on the right edge, too far up to take any height line.
        var piece = Snap(new SnapRect(0.65, 2.5, 1.05, 2.9), SnapHold.None, Neighbor);

        Assert.Equal(1, piece.Rect.MaxU, 9);
        Assert.Null(piece.V);
        Assert.Equal(2.5, piece.Rect.MinV, 9);
    }

    [Fact]
    public void Middles_line_up()
    {
        var piece = Snap(new SnapRect(0.35, 2.5, 0.75, 2.9), SnapHold.None, Neighbor);

        Assert.Equal(0.5, (piece.Rect.MinU + piece.Rect.MaxU) / 2, 9);
    }

    [Fact]
    public void Side_by_side_on_a_wall_leaves_the_same_tiny_gap_as_on_the_floor()
    {
        var right = Snap(new SnapRect(1.08, 1.2, 1.48, 1.6), SnapHold.None, Neighbor);
        var left = Snap(new SnapRect(-0.48, 1.2, -0.08, 1.6), SnapHold.None, Neighbor);

        Assert.Equal(1 + Align.SpotGap, right.Rect.MinU, 9);
        Assert.Equal(-Align.SpotGap, left.Rect.MaxU, 9);
    }

    [Fact]
    public void On_a_wall_a_piece_sits_on_a_neighbor_s_top_and_lines_up_its_top_and_bottom()
    {
        var onTop = Snap(new SnapRect(0.2, 2.08, 0.6, 2.48), SnapHold.None, Neighbor);
        var tops = Snap(new SnapRect(1.5, 1.5, 1.9, 1.95), SnapHold.None, Neighbor);
        var bottoms = Snap(new SnapRect(1.5, 1.07, 1.9, 1.3), SnapHold.None, Neighbor);

        Assert.Equal(2 + Align.SpotGap, onTop.Rect.MinV, 9);
        Assert.Equal(2, tops.Rect.MaxV, 9);
        Assert.Equal(1, bottoms.Rect.MinV, 9);
    }

    [Fact]
    public void On_a_wall_nothing_is_tucked_under_a_neighbor_s_bottom()
    {
        var under = Snap(new SnapRect(0.2, 0.5, 0.6, 0.93), SnapHold.None, Neighbor);

        Assert.Null(under.V);
    }

    [Fact]
    public void A_wall_s_ends_bottom_and_top_line_a_piece_up_from_inside()
    {
        var wall = new SnapTarget(new SnapRect(-2, 0.05, 2, 2.5), SnapKind.Bounds);
        var piece = Snap(new SnapRect(1.5, 2.0, 1.9, 2.4), SnapHold.None, wall);

        Assert.Equal(2, piece.Rect.MaxU, 9);
        Assert.Equal(2.5, piece.Rect.MaxV, 9);
        Assert.Equal(SnapKind.Bounds, piece.V!.Value.With.Kind);
    }

    [Fact]
    public void A_piece_over_a_door_or_window_says_so_and_one_beside_it_does_not()
    {
        var window = new SnapTarget(new SnapRect(0, 1, 1, 2), SnapKind.Opening);

        Assert.True(Snap(new SnapRect(0.5, 1.5, 0.9, 1.9), SnapHold.None, window).CoversOpening);
        Assert.False(Snap(new SnapRect(1.5, 1.5, 1.9, 1.9), SnapHold.None, window).CoversOpening);

        // Lined up with its side, a tiny gap off, is not over it.
        Assert.False(Snap(new SnapRect(1.05, 1.2, 1.45, 1.6), SnapHold.None, window).CoversOpening);
    }

    [Fact]
    public void Far_neighbors_are_not_lined_up_with()
    {
        var far = new SnapTarget(new SnapRect(10, 1, 11, 2), SnapKind.Piece);

        Assert.Null(Snap(new SnapRect(10.05, 6, 10.45, 6.4), SnapHold.None, far).U);
    }
}
