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
}
