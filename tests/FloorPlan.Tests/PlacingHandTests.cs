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

    private static PlacingHand Hold(PieceSize size, SurfaceSet surfaces) => new(new AimPiece(SlotTypes.Wall, size, surfaces), new SnapSettings(0.12, 0.18)) { Big = new BigStep(1, 90) };

    private static SurfaceRay AtWall(double x, double y) => new(x, y, -5, 0, 0, 1);

    private static (SurfaceRay Ray, SurfaceHit Floor) AtFloor(double x, double z) =>
        (new SurfaceRay(x, 5, z, 0, -1, 0), new SurfaceHit(Surface.Floor, Floors.Ground, (x, 0, z), (0, 1, 0), null, 5));

    [Fact]
    public void The_next_piece_starts_with_the_turn_the_last_one_was_placed_with()
    {
        var scene = Scene(Lamp);
        var (ray, floor) = AtFloor(4, -3);
        var first = Hold(Lamp, SurfaceSet.Floor);

        first.Aim(ray, floor, scene, false);
        first.SetDown();
        first.Turn(1);

        var turned = first.Last!.Pose.Ry;
        var next = new PlacingHand(new AimPiece(SlotTypes.Wall, Lamp, SurfaceSet.Floor), new SnapSettings(0.12, 0.18), start: first.Start);

        Assert.NotEqual(0, turned);
        Assert.Equal(turned, next.Aim(ray, floor, scene, false)!.Pose.Ry, 6);
    }

    [Fact]
    public void The_next_piece_goes_on_the_ceiling_when_the_last_one_did()
    {
        var scene = Scene(Lamp);
        var (ray, floor) = AtFloor(4, -3);
        var first = Hold(Lamp, SurfaceSet.Floor | SurfaceSet.Ceiling);

        first.SwitchCeiling();
        first.Aim(ray, floor, scene, false);

        var next = new PlacingHand(new AimPiece(SlotTypes.Wall, Lamp, SurfaceSet.Floor | SurfaceSet.Ceiling), new SnapSettings(0.12, 0.18), start: first.Start);

        Assert.Equal(Surface.Ceiling, next.Aim(ray, floor, scene, false)!.Surface);
    }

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

    private static PlacingHand SetOnWall(double x, double y)
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);

        hand.Aim(AtWall(x, y), null, Scene(Cabinet), true);
        hand.SetDown();

        return hand;
    }

    private static PlacingHand SetOnFloor(double x, double z)
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);
        var (ray, floor) = AtFloor(x, z);

        hand.Aim(ray, floor, Scene(Cabinet), true);
        hand.SetDown();

        return hand;
    }

    [Fact]
    public void A_piece_that_is_set_down_stays_there_when_the_mouse_goes_to_the_panel()
    {
        var hand = SetOnFloor(3, -3);
        var (ray, floor) = AtFloor(6, -4);

        Assert.Equal(3, hand.Aim(ray, floor, Scene(Cabinet), true)!.Pose.X, 6);
        Assert.Equal(3, hand.Aim(new SurfaceRay(3, 2, -5, 0, 1, 0), null, Scene(Cabinet), true)!.Pose.X, 6);
    }

    [Theory]
    [InlineData(NudgeDirection.Right, 0, 3.01, -3)]
    [InlineData(NudgeDirection.Left, 1, 2.9, -3)]
    [InlineData(NudgeDirection.Forward, 2, 3, -2)]
    public void The_buttons_move_a_piece_on_the_floor_by_the_step_picked(NudgeDirection direction, int step, double x, double z)
    {
        var hand = SetOnFloor(3, -3);

        Assert.True(hand.Move(direction, step, 0, 1));
        Assert.Equal((x, z), (Math.Round(hand.Last!.Pose.X, 6), Math.Round(hand.Last.Pose.Z, 6)));
    }

    [Fact]
    public void A_piece_set_down_on_the_floor_turns_in_place_and_does_not_rise()
    {
        var hand = SetOnFloor(3, -3);

        Assert.True(hand.Turn(1, 0));
        Assert.Equal(1, hand.Last!.Pose.Ry, 6);
        Assert.Equal((3.0, -3.0), (Math.Round(hand.Last.Pose.X, 6), Math.Round(hand.Last.Pose.Z, 6)));
        Assert.False(hand.CanRaise);
        Assert.False(hand.Move(NudgeDirection.Up, 1, 0, 1));
        Assert.False(hand.Raise(1));
    }

    [Fact]
    public void A_piece_set_down_on_a_wall_slides_along_it_and_keeps_its_back_to_it()
    {
        var hand = SetOnWall(3, 1.8);
        var before = hand.Last!.Pose;

        Assert.True(hand.Move(NudgeDirection.Right, 1, 0, 1));
        Assert.Equal(before.X + 0.1, hand.Last.Pose.X, 6);
        Assert.Equal(before.Z, hand.Last.Pose.Z, 6);

        Assert.True(hand.Move(NudgeDirection.Up, 0, 0, 1));
        Assert.Equal(before.Y + 0.01, hand.Last.Pose.Y, 6);
        Assert.False(hand.CanTurn);
        Assert.False(hand.Turn(1));
    }

    [Fact]
    public void A_piece_on_a_wall_stops_at_the_end_of_the_wall_and_over_the_floor()
    {
        var hand = SetOnWall(3, 1.8);

        for (var i = 0; i < 12; i++) hand.Move(NudgeDirection.Right, 2, 0, 1);
        for (var i = 0; i < 12; i++) hand.Move(NudgeDirection.Down, 2, 0, 1);

        Assert.Equal(8, hand.Last!.Pose.X, 6);
        Assert.Equal(WallFaces.FloorClearance, hand.Last.Pose.Y, 6);
    }

    [Fact]
    public void Moving_a_piece_over_a_window_is_a_problem_until_it_is_moved_off_again()
    {
        var window = new PlacedPiece(new Pose(5, 1.0, 0, 0, 0, 0), new PieceSize(-0.5, 0, -0.1, 0.5, 1, 0.1), true);
        var walls = WallSet.Of(new[] { new ReadWall(WallBox.From(new WallPiece((0, 0), (8, 0), (8, 0.2), 0, 1.0)), false) }, 0, new[] { window });
        var hand = Hold(Cabinet, SurfaceSet.Wall);

        hand.Aim(AtWall(3, 1.5), null, PlacingScene.Of(Floors.Ground, walls, Array.Empty<FloorRect>(), Array.Empty<PlacedPiece>(), Cabinet, 3.0), false);
        hand.SetDown();
        Assert.True(hand.Last!.IsAllowed);

        hand.Move(NudgeDirection.Right, 2, 0, 1);
        hand.Move(NudgeDirection.Right, 2, 0, 1);
        Assert.Equal(AimProblem.CoversWindow, hand.Last.Problem);

        hand.Move(NudgeDirection.Left, 2, 0, 1);
        hand.Move(NudgeDirection.Left, 2, 0, 1);
        Assert.True(hand.Last.IsAllowed);
    }

    [Fact]
    public void A_lamp_set_down_on_the_ceiling_moves_sideways_and_its_height_is_kept_for_the_next_one()
    {
        var hand = Hold(Lamp, SurfaceSet.Ceiling);
        var (ray, floor) = AtFloor(3, -3);

        hand.Aim(ray, floor, Scene(Lamp), true);
        hand.SetDown();

        var y = hand.Last!.Pose.Y;

        hand.Move(NudgeDirection.Down, 1, 0, 1);
        hand.Move(NudgeDirection.Right, 1, 0, 1);

        Assert.Equal((3.1, Math.Round(y - 0.1, 6)), (Math.Round(hand.Last.Pose.X, 6), Math.Round(hand.Last.Pose.Y, 6)));
        Assert.Equal(-0.1, hand.Lift, 6);
    }

    [Fact]
    public void A_piece_placed_before_starts_where_it_stands_and_moves_from_there()
    {
        var placed = SetOnWall(3, 1.8).Last!.Pose;
        var onWall = Hold(Cabinet, SurfaceSet.Any);

        Assert.True(onWall.SetDownAt(Surface.Wall, placed, Scene(Cabinet)));
        Assert.True(onWall.Move(NudgeDirection.Left, 1, 0, 1));
        Assert.Equal(placed.X - 0.1, onWall.Last!.Pose.X, 6);
        Assert.Equal(placed.Z, onWall.Last.Pose.Z, 6);

        var onFloor = Hold(Cabinet, SurfaceSet.Any);

        Assert.True(onFloor.SetDownAt(Surface.Floor, new Pose(2, 0, -4, 0, 37, 0), Scene(Cabinet)));
        Assert.True(onFloor.Turn(1, 0));
        Assert.Equal(new Pose(2, 0, -4, 0, 38, 0), onFloor.Last!.Pose);
    }

    [Fact]
    public void A_piece_whose_wall_is_gone_follows_the_mouse()
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);

        Assert.False(hand.SetDownAt(Surface.Wall, new Pose(3, 1.5, -2, 0, 0, 0), Scene(Cabinet)));
        Assert.False(hand.IsSet);
    }

    [Fact]
    public void A_click_on_the_piece_counts_as_one_only_once_it_is_set_down_and_follows_its_turn()
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);
        var (ray, floor) = AtFloor(3, -3);

        hand.Aim(ray, floor, Scene(Cabinet), true);
        Assert.False(hand.IsHit(ray));

        hand.SetDown();
        Assert.True(hand.IsHit(ray));
        Assert.True(hand.IsHit(AtFloor(3.45, -3).Ray));
        Assert.False(hand.IsHit(AtFloor(3, -3.45).Ray));

        hand.Turn(1, 2);
        Assert.False(hand.IsHit(AtFloor(3.45, -3).Ray));
        Assert.True(hand.IsHit(AtFloor(3, -3.45).Ray));
    }

    [Fact]
    public void The_big_step_turns_and_moves_by_the_settings()
    {
        var hand = SetOnFloor(3, -3);

        hand.Big = new BigStep(0.25, 45);

        Assert.True(hand.Turn(1, BigStep.Index));
        Assert.True(hand.Move(NudgeDirection.Right, BigStep.Index, 0, 1));
        Assert.Equal((3.25, -3.0, 45.0), (Math.Round(hand.Last!.Pose.X, 6), Math.Round(hand.Last.Pose.Z, 6), Math.Round(hand.Last.Pose.Ry, 6)));
    }

    [Theory]
    [InlineData(37, 1, 45)]
    [InlineData(37, -1, 0)]
    [InlineData(45, 1, 90)]
    [InlineData(45, -1, 0)]
    [InlineData(89.9999999, 1, 135)]
    [InlineData(90.0000001, -1, 45)]
    public void A_big_turn_stops_at_whole_steps(double from, int direction, double to) =>
        Assert.Equal(to, new BigStep(0.25, 45).TurnFrom(from, direction, BigStep.Index), 6);

    [Fact]
    public void Eight_big_turns_either_way_come_back_to_the_start()
    {
        foreach (var direction in new[] { 1, -1 })
        {
            var hand = SetOnFloor(3, -3);

            hand.Big = new BigStep(0.25, 45);

            for (var i = 0; i < 8; i++) Assert.True(hand.Turn(direction, BigStep.Index));

            Assert.Equal(1, Math.Cos(hand.Last!.Pose.Ry * Math.PI / 180), 6);
        }
    }

    [Fact]
    public void A_move_key_sets_down_a_piece_that_follows_the_mouse_and_moves_it_from_there()
    {
        var hand = Hold(Cabinet, SurfaceSet.Any);
        var (ray, floor) = AtFloor(3, -3);

        Assert.False(hand.Move(NudgeDirection.Right, 1, 0, 1));

        hand.Aim(ray, floor, Scene(Cabinet), true);

        Assert.True(hand.Move(NudgeDirection.Right, 1, 0, 1));
        Assert.True(hand.IsSet);
        Assert.Equal(3.1, hand.Last!.Pose.X, 6);
        Assert.Equal(-3, hand.Last.Pose.Z, 6);
    }

    [Fact]
    public void Picking_it_up_again_keeps_its_turn_and_follows_the_mouse()
    {
        var hand = SetOnFloor(3, -3);

        hand.Turn(1, 1);
        hand.Move(NudgeDirection.Right, 2, 0, 1);
        hand.PickUp();

        var (ray, floor) = AtFloor(6, -4);
        var place = hand.Aim(ray, floor, Scene(Cabinet), false)!;

        Assert.Equal((6.0, -4.0, 15.0), (Math.Round(place.Pose.X, 6), Math.Round(place.Pose.Z, 6), Math.Round(place.Pose.Ry, 6)));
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

    private static readonly PieceSize Vase = new(-0.1, 0, -0.1, 0.1, 0.3, 0.1);
    private static readonly PlacedPiece Table = new(new Pose(4, 0, -3, 0, 0, 0), new PieceSize(-0.6, 0, -0.4, 0.6, 0.8, 0.4), false);

    private static PlacingHand VaseOnTable(AimScene scene)
    {
        var hand = Hold(Vase, SurfaceSet.Floor | SurfaceSet.Top);
        var (ray, floor) = AtFloor(4, -3);

        hand.Aim(ray, floor, scene, false);

        return hand;
    }

    [Fact]
    public void A_piece_on_a_table_does_not_jump_when_the_mouse_is_at_an_angle_and_it_is_turned()
    {
        var scene = Scene(Vase, Table);
        var hand = Hold(Vase, SurfaceSet.Floor | SurfaceSet.Top);
        var ray = new SurfaceRay(4, 2.8, -5, 0, -1, 1);

        hand.Aim(ray, new SurfaceHit(Surface.Floor, Floors.Ground, (4, 0, -2.2), (0, 1, 0), null, 3.96), scene, false);

        var before = hand.Last!.Pose;

        Assert.True(hand.Turn(1));
        Assert.NotEqual(before.Ry, hand.Last!.Pose.Ry);
        Assert.Equal((before.X, before.Y, before.Z), (hand.Last.Pose.X, hand.Last.Pose.Y, hand.Last.Pose.Z));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_height_keys_lower_a_piece_to_a_shelf_and_stop_at_the_floor(bool isSet)
    {
        var hand = VaseOnTable(Scene(Vase, Table));

        if (isSet) hand.SetDown();

        Assert.True(hand.CanRaise);
        Assert.True(hand.Raise(-1));
        Assert.Equal(0.7, hand.Last!.Pose.Y, 6);

        for (var i = 0; i < 20; i++) hand.Raise(-1);

        Assert.Equal(0, hand.Last!.Pose.Y, 6);
    }

    [Fact]
    public void A_piece_standing_on_a_table_is_not_inside_it() =>
        Assert.False(PlacingHand.Overlaps(VaseOnTable(Scene(Vase, Table)).Last!.Pose, Vase, new[] { Table }));

    [Fact]
    public void A_piece_picked_up_again_from_a_table_can_still_change_height()
    {
        var hand = Hold(Vase, SurfaceSet.Floor | SurfaceSet.Top);

        Assert.True(hand.SetDownAt(Surface.Floor, new Pose(4, 0.8, -3, 0, 0, 0), Scene(Vase, Table)));
        Assert.True(hand.CanRaise);
        Assert.True(hand.SetDownAt(Surface.Floor, new Pose(4, 0, -3, 0, 0, 0), Scene(Vase, Table)));
        Assert.False(hand.CanRaise);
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
