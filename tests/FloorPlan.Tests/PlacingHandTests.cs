using System;
using System.Collections.Generic;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Holding a piece from a package at the mouse. One wall 8 m long runs along x at z 0, drawn 1 m tall, with the room at
/// negative z. The ceiling is 3 m up.
/// </summary>
public class PlacingHandTests
{
    private static readonly PieceSize Cabinet = new(-0.5, 0, -0.15, 0.5, 0.6, 0.15);
    private static readonly PieceSize Lamp = new(-0.2, -0.4, -0.2, 0.2, 0, 0.2);

    private static readonly WallSet Walls =
        WallSet.Of(new[] { new ReadWall(WallBox.From(new WallPiece((0, 0), (8, 0), (8, 0.2), 0, 1.0)), false) }, 0, Array.Empty<PlacedPiece>());

    private static AimScene Scene(PieceSize held, params PlacedPiece[] pieces) =>
        PlacingScene.Of(Floors.Ground, Walls, Array.Empty<FloorRect>(), pieces, held, 3.0);

    private static PlacingHand Hold(PieceSize size, SurfaceSet surfaces) => new(new AimPiece(SlotTypes.Wall, size, surfaces), new SnapSettings(0.12, 0.18));

    private static SurfaceRay AtWall(double x, double y) => new(x, y, -5, 0, 0, 1);

    private static (SurfaceRay Ray, SurfaceHit Floor) AtFloor(double x, double z) =>
        (new SurfaceRay(x, 5, z, 0, -1, 0), new SurfaceHit(Surface.Floor, Floors.Ground, (x, 0, z), (0, 1, 0), null, 5));

    [Fact]
    public void The_height_key_moves_a_cabinet_exactly_one_step_even_next_to_one_it_lined_up_with()
    {
        var neighbor = new PlacedPiece(new Pose(2, 1.5, -0.155, 0, 0, 0), Cabinet, false);
        var hand = Hold(Cabinet, SurfaceSet.Wall);
        var lined = hand.Aim(AtWall(3.05, 1.85), null, Scene(Cabinet, neighbor), true)!;

        Assert.Equal(1.5, lined.Pose.Y, 6);
        Assert.Equal(3.0, lined.Pose.X, 6);

        Assert.True(hand.Raise(1));
        Assert.Equal(1.6, hand.Last!.Pose.Y, 6);
        Assert.Equal(3.0, hand.Last.Pose.X, 6);
    }

    [Fact]
    public void A_piece_moved_with_a_key_stays_there_while_the_mouse_is_still_and_follows_it_again_after()
    {
        var hand = Hold(Cabinet, SurfaceSet.Wall);
        var scene = Scene(Cabinet);

        hand.Aim(AtWall(3, 2.0), null, scene, true);
        hand.Raise(1);

        Assert.Equal(1.8, hand.Aim(AtWall(3.01, 2.0), null, scene, true)!.Pose.Y, 6);
        Assert.Equal(2.1, hand.Aim(AtWall(3, 2.3), null, scene, true)!.Pose.Y, 6);
    }

    [Fact]
    public void The_height_key_stops_at_the_floor_and_comes_straight_back_up()
    {
        var hand = Hold(Cabinet, SurfaceSet.Wall);

        hand.Aim(AtWall(3, 0.4), null, Scene(Cabinet), true);

        for (var i = 0; i < 10; i++) hand.Raise(-1);

        Assert.Equal(WallFaces.FloorClearance, hand.Last!.Pose.Y, 6);

        hand.Raise(1);

        Assert.Equal(WallFaces.FloorClearance + 0.1, hand.Last.Pose.Y, 6);
    }

    [Fact]
    public void A_piece_on_a_wall_does_not_turn_and_one_on_the_floor_does_not_rise()
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);

        hand.Aim(AtWall(3, 0.8), null, Scene(Cabinet), true);
        Assert.False(hand.Turn(1));

        var (ray, floor) = AtFloor(3, -3);

        hand.Aim(ray, floor, Scene(Cabinet), true);
        Assert.False(hand.Raise(1));
    }

    [Fact]
    public void The_turn_key_turns_a_piece_on_the_floor_in_place()
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);
        var (ray, floor) = AtFloor(3, -3);

        hand.Aim(ray, floor, Scene(Cabinet), true);

        Assert.True(hand.Turn(1));
        Assert.True(hand.Turn(1));
        Assert.Equal(30, hand.Last!.Pose.Ry, 6);
        Assert.Equal(3, hand.Last.Pose.X, 6);
        Assert.Equal(-3, hand.Last.Pose.Z, 6);

        Assert.True(hand.Turn(-1));
        Assert.Equal(15, hand.Last.Pose.Ry, 6);
    }

    [Fact]
    public void The_ceiling_key_sends_a_lamp_up_and_back_down()
    {
        var hand = Hold(Lamp, SurfaceSet.Any);
        var (ray, floor) = AtFloor(3, -3);

        Assert.Equal(Surface.Floor, hand.Aim(ray, floor, Scene(Lamp), true)!.Surface);
        Assert.True(hand.SwitchCeiling());
        Assert.Equal(Surface.Ceiling, hand.Aim(ray, floor, Scene(Lamp), true)!.Surface);
        Assert.True(hand.SwitchCeiling());
        Assert.Equal(Surface.Floor, hand.Aim(ray, floor, Scene(Lamp), true)!.Surface);
    }

    [Fact]
    public void A_piece_that_only_goes_on_walls_has_no_ceiling_to_go_to()
    {
        var hand = Hold(Cabinet, SurfaceSet.Wall);

        Assert.False(hand.SwitchCeiling());
        Assert.NotNull(hand.Aim(AtWall(3, 0.8), null, Scene(Cabinet), true));
    }

    [Fact]
    public void The_height_keys_move_the_ceiling_and_the_next_piece_starts_there()
    {
        var hand = Hold(Lamp, SurfaceSet.Ceiling);
        var (ray, floor) = AtFloor(3, -3);
        var first = hand.Aim(ray, floor, Scene(Lamp), true)!.Pose.Y;

        hand.Raise(-1);
        hand.Raise(-1);

        Assert.Equal(first - 0.2, hand.Last!.Pose.Y, 6);

        var next = new PlacingHand(hand.Piece, hand.Snapping, hand.Lift);

        Assert.Equal(first - 0.2, next.Aim(ray, floor, Scene(Lamp), true)!.Pose.Y, 6);
    }

    [Fact]
    public void Off_every_surface_there_is_no_place()
    {
        var hand = Hold(Cabinet, SurfaceSet.Wall);

        hand.Aim(AtWall(3, 0.8), null, Scene(Cabinet), true);

        Assert.Null(hand.Aim(new SurfaceRay(3, 2, -5, 0, 0, -1), null, Scene(Cabinet), true));
        Assert.Null(hand.Last);
        Assert.False(hand.Raise(1));
    }

    [Fact]
    public void Cabinets_that_touch_do_not_overlap_and_ones_pushed_together_do()
    {
        var pose = new Pose(3, 1.5, -0.155, 0, 0, 0);

        PlacedPiece At(double x, double y) => new(new Pose(x, y, -0.155, 0, 0, 0), Cabinet, false);

        Assert.False(PlacingHand.Overlaps(pose, Cabinet, new[] { At(2, 1.5), At(3, 2.1) }));
        Assert.True(PlacingHand.Overlaps(pose, Cabinet, new[] { At(2.2, 1.5) }));
        Assert.False(PlacingHand.Overlaps(pose, Cabinet, new[] { At(3, 0) }));
    }

    [Fact]
    public void Only_pieces_in_the_way_on_the_floor_count_there()
    {
        var chest = new PlacedPiece(new Pose(1, 0, -3, 0, 0, 0), Cabinet, false);
        var rug = new PlacedPiece(new Pose(3, 0, -3, 0, 0, 0), new PieceSize(-1, 0, -1, 1, 0.02, 1), false);
        var hanging = new PlacedPiece(new Pose(5, 1.5, -0.155, 0, 0, 0), Cabinet, false);
        var scene = Scene(Cabinet, chest, rug, hanging);

        Assert.Equal(Align.Outline(chest.Pose, chest.Size), Assert.Single(scene.Blocks).Area);
        Assert.Equal(3, scene.Around.Count);
    }
}

public class KeyRepeatTests
{
    private static int Count(double speed, double seconds)
    {
        var key = new KeyRepeat();
        var count = key.Fires(true, true, 0, speed) ? 1 : 0;

        for (var frame = 1; frame <= seconds * 100; frame++) count += key.Fires(false, true, frame / 100.0, speed) ? 1 : 0;

        return count;
    }

    [Fact]
    public void A_tap_is_one_step_and_a_held_key_repeats()
    {
        Assert.Equal(1, Count(10, 0.3));
        Assert.InRange(Count(10, 1.36), 10, 12);
    }

    [Fact]
    public void With_a_speed_of_zero_a_held_key_acts_once() => Assert.Equal(1, Count(0, 5));

    [Fact]
    public void A_key_that_was_already_down_does_nothing()
    {
        var key = new KeyRepeat();

        Assert.False(key.Fires(false, true, 10, 10));
        Assert.False(key.Fires(false, true, 20, 10));
    }
}
