using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>A nudge moves along the house's walls as the camera looks, whichever way the camera is turned.</summary>
public class NudgeTests
{
    [Fact]
    public void With_the_camera_looking_along_z_forward_is_z_and_right_is_x()
    {
        Assert.Equal((0.0, 0.0, 0.1), Nudge.Delta(NudgeDirection.Forward, 1, 0, 1));
        Assert.Equal((0.1, 0.0, 0.0), Nudge.Delta(NudgeDirection.Right, 1, 0, 1));
        Assert.Equal((-0.1, 0.0, 0.0), Nudge.Delta(NudgeDirection.Left, 1, 0, 1));
    }

    [Fact]
    public void A_camera_turned_mostly_toward_x_snaps_to_x_and_right_becomes_minus_z()
    {
        Assert.Equal((1.0, 0.0, 0.0), Nudge.Delta(NudgeDirection.Forward, 2, 0.9, 0.3));
        Assert.Equal((0.0, 0.0, -1.0), Nudge.Delta(NudgeDirection.Right, 2, 0.9, 0.3));
        Assert.Equal((-1.0, 0.0, 0.0), Nudge.Delta(NudgeDirection.Back, 2, 0.9, 0.3));
    }

    [Fact]
    public void Up_and_down_ignore_the_camera()
    {
        Assert.Equal((0.0, 0.01, 0.0), Nudge.Delta(NudgeDirection.Up, 0, 0.7, -0.7));
        Assert.Equal((0.0, -0.01, 0.0), Nudge.Delta(NudgeDirection.Down, 0, 0.7, -0.7));
    }

    [Fact]
    public void A_camera_looking_straight_down_reads_as_the_world_s_forward()
    {
        Assert.Equal((0.0, 1.0), Nudge.SnapToAxis(0, 0));
        Assert.Equal((0.0, 1.0), Nudge.SnapToAxis(double.NaN, 1));
    }

    [Fact]
    public void A_step_out_of_range_is_held_to_the_nearest_one()
    {
        Assert.Equal(0, Nudge.ClampStep(-3));
        Assert.Equal(2, Nudge.ClampStep(9));
    }

    [Fact]
    public void On_a_wall_left_and_right_go_along_it_as_the_camera_sees_it_and_up_and_down_go_up_it()
    {
        // A piece on a wall it backs onto at +z, the camera looking at that wall.
        Assert.Equal((0.1, 0.0, 0.0), Nudge.OnWall(NudgeDirection.Right, 1, 0, 0, 1));
        Assert.Equal((-0.1, 0.0, 0.0), Nudge.OnWall(NudgeDirection.Left, 1, 0, 0, 1));
        Assert.Equal((0.0, 0.1, 0.0), Nudge.OnWall(NudgeDirection.Up, 1, 0, 0, 1));
        Assert.Equal((0.0, 0.1, 0.0), Nudge.OnWall(NudgeDirection.Forward, 1, 0, 0, 1));
        Assert.Equal((0.0, -1.0, 0.0), Nudge.OnWall(NudgeDirection.Down, 2, 0, 0, 1));
        Assert.Equal((0.0, -0.1, 0.0), Nudge.OnWall(NudgeDirection.Back, 1, 0, 0, 1));
    }

    [Fact]
    public void On_a_wall_seen_from_behind_right_is_still_the_camera_s_right()
    {
        Assert.Equal((-0.1, 0.0, 0.0), Nudge.OnWall(NudgeDirection.Right, 1, 0, 0, -1));
    }

    [Fact]
    public void On_a_turned_wall_a_nudge_never_leaves_the_wall()
    {
        var (dx, dy, dz) = Nudge.OnWall(NudgeDirection.Right, 1, 90, 1, 0);

        Assert.Equal(0, dx, 9);
        Assert.Equal(0, dy, 9);
        Assert.Equal(-0.1, dz, 9);
    }
}
