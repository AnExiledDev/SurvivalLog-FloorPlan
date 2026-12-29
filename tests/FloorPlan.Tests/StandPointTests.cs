using System;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Where the player stands to use a piece on a wall or ceiling. The game falls back to any walkable point nearby, which
/// can be on the far side of the wall, so every free piece gets a point of its own in front of it.
/// </summary>
public class StandPointTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(135)]
    [InlineData(270)]
    public void Every_point_is_in_front_of_the_piece_on_the_floor_and_faces_the_wall(double ry)
    {
        var spot = new Pose(3, 1.4, -2, 0, ry, 0);
        var points = StandPoint.InFront(spot, 0.2);
        var radians = ry * Math.PI / 180.0;

        foreach (var point in points)
        {
            var (towardX, towardZ) = (spot.X - point.X, spot.Z - point.Z);
            var (facingX, facingZ) = (Math.Sin(point.Ry * Math.PI / 180.0), Math.Cos(point.Ry * Math.PI / 180.0));

            Assert.True(StandPoint.IsInFront(spot, point.X, point.Z));
            Assert.Equal(0.2, point.Y, 9);

            // Its forward, its own +z, points back toward the wall.
            Assert.True(facingX * towardX + facingZ * towardZ > 0);
        }

        // Straight out first, nearest first.
        Assert.Equal(StandPoint.FirstOut, points[0].FlatDistanceTo(spot), 9);
        Assert.Equal(StandPoint.MaxOut, points[3].FlatDistanceTo(spot), 9);
        Assert.Equal(0, (points[0].X - spot.X) * Math.Cos(radians) - (points[0].Z - spot.Z) * Math.Sin(radians), 9);
    }

    [Fact]
    public void After_going_straight_out_it_tries_a_step_to_each_side()
    {
        var spot = new Pose(0, 1.4, 0, 0, 0, 0);
        var points = StandPoint.InFront(spot, 0);

        Assert.Equal(6, points.Length);
        Assert.Equal(-0.5, points[4].X, 9);
        Assert.Equal(0.5, points[5].X, 9);
        Assert.Equal(-StandPoint.FirstOut, points[4].Z, 9);
        Assert.Equal(-StandPoint.FirstOut, points[5].Z, 9);
    }

    [Fact]
    public void A_point_behind_the_wall_is_not_in_front()
    {
        var spot = new Pose(0, 1.4, 0, 0, 0, 0);

        Assert.True(StandPoint.IsInFront(spot, 0, -0.5));
        Assert.False(StandPoint.IsInFront(spot, 0, 0.5));
    }

    [Fact]
    public void Under_a_ceiling_piece_the_point_is_straight_below()
    {
        var below = StandPoint.Below(new Pose(1, 2.6, -3, 270, 45, 0), 0.1);

        Assert.Equal(new Pose(1, 0.1, -3, 0, 45, 0), below);
    }

    [Fact]
    public void A_stand_distance_from_the_settings_moves_the_first_point_and_the_ones_to_the_side()
    {
        var points = StandPoint.InFront(new Pose(0, 1.4, 0, 0, 0, 0), 0, 0.9);

        Assert.Equal(5, points.Length);
        Assert.Equal(-0.9, points[0].Z, 9);
        Assert.Equal(-1.5, points[2].Z, 9);
        Assert.Equal(-0.9, points[3].Z, 9);
    }
}
