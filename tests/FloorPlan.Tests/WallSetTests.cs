using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Turning the boxes read from a home into walls to point at: joining the boxes of one wall, raising room walls the game
/// draws only 1 m tall, keeping railings at their height, and never letting a raised wall hide the wall seen over it.
/// </summary>
public class WallSetTests
{
    private static readonly IReadOnlyList<PlacedPiece> NoOpenings = Array.Empty<PlacedPiece>();

    /// <summary>A box along x from x0 to x1 and z0 to z1, from the floor up to top.</summary>
    private static WallBox Box(double x0, double x1, double z0, double z1, double top, double bottom = 0) =>
        WallBox.From(new WallPiece((x0, z0), (x1, z0), (x1, z1), bottom, top));

    private static ReadWall Collider(WallBox box) => new(box, false);

    private static ReadWall Paint(WallBox box) => new(box, true);

    private static WallSet Set(params ReadWall[] walls) => WallSet.Of(walls, 0, NoOpenings);

    /// <summary>A level ray from the camera side (z -3) looking along +z, at that height.</summary>
    private static SurfaceRay Level(double x, double y) => new(x, y, -3, 0, 0, 1);

    [Fact]
    public void A_low_room_wall_is_used_up_to_four_meters_but_found_as_drawn()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.2, 1)));

        Assert.Equal(1, set.Drawn.Single().Top, 9);
        Assert.Equal(WallSet.RoomHeight, set.Usable.Single().Top, 9);
    }

    [Fact]
    public void A_low_near_wall_does_not_hide_a_tall_wall_seen_over_it()
    {
        var near = Box(0, 4, 0, 0.2, 1);
        var far = Box(0, 4, 3, 3.2, 2.5);
        var set = Set(Collider(near), Collider(far));

        // Tested against the raised boxes, the near wall would catch the ray through its invisible upper part.
        Assert.Equal(0, WallFaces.Hit(Level(2, 1.6), set.Usable, 0, Floors.Ground, null)!.Value.Point.Z, 9);

        var hit = set.Hit(Level(2, 1.6), Floors.Ground, null, reachAboveDrawn: true)!.Value;

        Assert.Equal(3, hit.Point.Z, 9);
        Assert.Equal(set.Usable.Single(box => Math.Abs(box.MiddleZ - 3.1) < 1e-9), hit.Face!.Value.Box);
    }

    [Fact]
    public void A_held_low_wall_keeps_its_face_when_dragged_above_its_drawn_top()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.2, 1)), Collider(Box(0, 4, 3, 3.2, 2.5)));
        var first = set.Hit(Level(2, 0.5), Floors.Ground, null, reachAboveDrawn: false)!.Value;
        var face = first.Face!.Value;

        Assert.Equal(0, first.Point.Z, 9);
        Assert.Equal(WallSet.RoomHeight, face.Box.Top, 9);

        var dragged = set.Hit(Level(2, 2.5), Floors.Ground, face, reachAboveDrawn: false)!.Value;

        Assert.Equal(face, dragged.Face);
        Assert.Equal(2.5, dragged.Point.Y, 9);

        // A 1 m tall piece fits on it 2.5 m up, well above where the wall is drawn.
        var rect = SnapRect.Centered(0, 2.5, 0.5, 1);

        Assert.Equal(rect, WallFaces.Fit(face, rect, 0));
    }

    [Fact]
    public void Pointing_above_a_low_wall_with_nothing_behind_finds_it_only_when_asked()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.2, 1)));

        Assert.Null(set.Hit(Level(2, 2), Floors.Ground, null, reachAboveDrawn: false));

        var hit = set.Hit(Level(2, 2), Floors.Ground, null, reachAboveDrawn: true)!.Value;

        Assert.Equal(0, hit.Point.Z, 9);
        Assert.Equal(WallSet.RoomHeight, hit.Face!.Value.Box.Top, 9);
    }

    [Fact]
    public void A_railing_keeps_its_height()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.1, 1)));
        var face = set.Hit(Level(2, 0.5), Floors.Ground, null, reachAboveDrawn: true)!.Value.Face!.Value;

        Assert.Equal(1, set.Usable.Single().Top, 9);
        Assert.Null(set.Hit(Level(2, 2), Floors.Ground, face, reachAboveDrawn: true));
        Assert.Null(WallFaces.Fit(face, SnapRect.Centered(0, 2, 0.5, 1.2), 0));
    }

    [Fact]
    public void Painted_walls_are_room_walls_however_thin()
    {
        var set = Set(Paint(Box(0, 4, 0, 0.05, 1)));

        Assert.Equal(WallSet.RoomHeight, set.Usable.Single().Top, 9);
    }

    [Fact]
    public void Curbs_and_short_blocks_are_not_raised()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.3, 0.5)), Collider(Box(6, 6.5, 0, 0.4, 1.5)));

        Assert.Equal(set.Drawn, set.Usable);
    }

    [Fact]
    public void Walls_raise_from_their_own_floor()
    {
        var set = WallSet.Of(new[] { Collider(Box(0, 4, 0, 0.2, 6, 5)) }, 5, NoOpenings);

        Assert.Equal(5 + WallSet.RoomHeight, set.Usable.Single().Top, 9);
    }

    [Fact]
    public void Two_layers_of_one_wall_become_one_with_the_front_face_and_the_paint_s_top()
    {
        // A collider reaching 3.75 m, and the paint 1 m tall drawn just in front of it.
        var set = Set(Collider(Box(0, 4, 0, 0.2, 3.75)), Paint(Box(0, 4, -0.05, 0, 1)));
        var drawn = set.Drawn.Single();

        Assert.Equal(1, drawn.Top, 9);
        Assert.Equal(WallSet.RoomHeight, set.Usable.Single().Top, 9);

        var hit = set.Hit(Level(2, 0.5), Floors.Ground, null, reachAboveDrawn: false)!.Value;

        Assert.Equal(-0.05, hit.Point.Z, 9);
    }

    [Fact]
    public void Pieces_of_one_wall_on_a_line_join_so_the_face_runs_to_the_real_ends()
    {
        var set = Set(Collider(Box(0, 2, 0, 0.2, 2.5)), Collider(Box(2, 3.5, 0, 0.2, 2.5)), Collider(Box(3.5, 6, 0, 0.2, 2.5)));
        var wall = set.Drawn.Single();

        Assert.Equal(3, wall.MiddleX, 9);
        Assert.Equal(3, wall.HalfA, 9);

        var face = set.Hit(Level(1, 1), Floors.Ground, null, reachAboveDrawn: false)!.Value.Face!.Value;

        Assert.Equal(3, face.HalfWidth, 9);
    }

    [Fact]
    public void A_box_turned_the_other_way_still_joins_its_neighbour()
    {
        // The second collider lists its corners along z first, so its first axis is across the wall.
        var turned = WallBox.From(new WallPiece((2, 0.2), (2, 0), (4, 0), 0, 2.5));
        var set = Set(Collider(Box(0, 2, 0, 0.2, 2.5)), Collider(turned));

        Assert.Equal(2, set.Drawn.Single().HalfA, 9);
    }

    [Fact]
    public void A_low_piece_next_to_a_tall_one_on_the_same_line_keeps_its_own_top()
    {
        var set = Set(Collider(Box(0, 2, 0, 0.2, 1)), Collider(Box(2, 4, 0, 0.2, 2.5)));

        Assert.Equal(new[] { 1.0, 2.5 }, set.Drawn.Select(b => b.Top).OrderBy(t => t));
    }

    [Fact]
    public void Walls_meeting_at_a_corner_stay_apart()
    {
        var set = Set(Collider(Box(0, 4, 0, 0.2, 2.5)), Collider(WallBox.From(new WallPiece((0, 0), (0, 4), (-0.2, 4), 0, 2.5))));

        Assert.Equal(2, set.Drawn.Count);
    }

    [Fact]
    public void The_same_boxes_in_another_order_give_the_same_walls_value_for_value()
    {
        var walls = new[]
        {
            Collider(Box(0, 2, 0, 0.2, 3.75)),
            Paint(Box(0, 2, -0.05, 0, 1)),
            Collider(Box(2, 4, 0, 0.2, 3.75)),
            Paint(Box(2, 4, -0.05, 0, 1)),
            Collider(Box(0, 4, 3, 3.1, 1)),
        };
        var once = WallSet.Of(walls, 0, NoOpenings);
        var again = WallSet.Of(Enumerable.Reverse(walls).ToArray(), 0, NoOpenings);

        Assert.Equal(once.Drawn, again.Drawn);
        Assert.Equal(once.Usable, again.Usable);
    }

    [Fact]
    public void Windows_on_the_floor_are_openings_a_wall_piece_keeps_clear_of()
    {
        var spots = new[]
        {
            new GameSpot("Window1", SlotTypes.Window, Floors.Ground, 0, new Pose(2, 1.5, -0.1, 0, 180, 0)),
            new GameSpot("Window2", SlotTypes.Window, Floors.Upstairs, 0, new Pose(2, 6.5, -0.1, 0, 180, 0)),
            new GameSpot("Picture", SlotTypes.Wall, Floors.Ground, 0, new Pose(1, 1.5, -0.1, 0, 180, 0)),
        };
        var openings = WallSet.OpeningsOf(spots, Floors.Ground);
        var set = WallSet.Of(new[] { Collider(Box(0, 4, 0, 0.2, 2.5)) }, 0, openings);
        var face = set.Hit(Level(1, 1), Floors.Ground, null, reachAboveDrawn: false)!.Value.Face!.Value;
        var targets = new List<SnapTarget>();

        Assert.Equal(new PlacedPiece(spots[0].Pose, PieceSize.OfType(SlotTypes.Window), true), set.Openings.Single());

        WallFaces.Neighbors(face, 0, set.Openings, targets);

        Assert.Contains(targets, t => t.Kind == SnapKind.Opening);
    }
}
