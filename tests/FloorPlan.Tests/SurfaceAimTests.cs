using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Turning the mouse into a place for a piece. The home here has one wall 8 m long along x at z 0, drawn 1 m tall like
/// the game's room walls, with the room in front of it at negative z.
/// </summary>
public class SurfaceAimTests
{
    private const double Drawn = 1.0;

    private static readonly PieceSize Cabinet = new(-0.5, 0, -0.15, 0.5, 0.6, 0.15);
    private static readonly PieceSize Lamp = new(-0.2, -0.4, -0.2, 0.2, 0, 0.2);

    private static readonly WallSet Wall = Walls();

    private static WallSet Walls(params PlacedPiece[] windows) =>
        WallSet.Of(new[] { new ReadWall(WallBox.From(new WallPiece((0, 0), (8, 0), (8, 0.2), 0, Drawn)), false) }, 0, windows);

    private static AimPiece Piece(PieceSize size, SurfaceSet surfaces, int type = SlotTypes.Wall) => new(type, size, surfaces);

    private static AimScene Scene(WallSet? walls = null, PlacedPiece[]? around = null, double? ceiling = 2.8) =>
        new(Floors.Ground, walls ?? Wall, around ?? Array.Empty<PlacedPiece>(), Array.Empty<Block>(), ceiling);

    /// <summary>The mouse straight ahead at the wall, at that point on it.</summary>
    private static SurfaceRay At(double x, double y) => new(x, y, -5, 0, 0, 1);

    private static SurfaceHit FloorAt(double x, double z, double distance = 5) => new(Surface.Floor, Floors.Ground, (x, 0, z), (0, 1, 0), null, distance);

    private static AimResult? Aim(SurfaceRay ray, AimPiece piece, SurfaceHit? floor = null, AimScene? scene = null, AimGrip grip = default, bool snap = false, AimHold hold = default) =>
        SurfaceAim.At(ray, floor, piece, scene ?? Scene(), grip, snap, new SnapSettings(0.12, 0.18), hold);

    [Fact]
    public void A_wall_piece_hangs_with_its_middle_on_the_mouse_and_its_back_to_the_wall()
    {
        var aimed = Aim(At(3, 0.8), Piece(Cabinet, SurfaceSet.Wall))!;

        Assert.Equal(Surface.Wall, aimed.Surface);
        Assert.True(aimed.IsAllowed);
        Assert.Equal(3, aimed.Pose.X, 6);
        Assert.Equal(0.5, aimed.Pose.Y, 6);
        Assert.Equal(-0.155, aimed.Pose.Z, 6);
        Assert.Equal(0, aimed.Pose.Ry, 6);
    }

    [Fact]
    public void A_wall_piece_can_go_above_the_drawn_part_of_a_low_wall()
    {
        var aimed = Aim(At(3, 2.2), Piece(Cabinet, SurfaceSet.Wall))!;

        Assert.Equal(Surface.Wall, aimed.Surface);
        Assert.Equal(1.9, aimed.Pose.Y, 6);
    }

    [Fact]
    public void Where_the_piece_was_grabbed_stays_under_the_mouse()
    {
        var piece = Piece(Cabinet, SurfaceSet.Wall);
        var hung = Aim(At(3, 0.8), piece)!.Pose;
        var (u, v) = SurfaceAim.GrabOn(Wall.Hit(At(3.3, 0.7), Floors.Ground, null, true)!.Value, hung, Cabinet);

        var same = Aim(At(3.3, 0.7), piece, grip: new AimGrip(u, v, 0, 0, 0, false))!.Pose;
        var moved = Aim(At(4.3, 0.9), piece, grip: new AimGrip(u, v, 0, 0, 0, false))!.Pose;

        Assert.Equal(hung.X, same.X, 6);
        Assert.Equal(hung.Y, same.Y, 6);
        Assert.Equal(hung.X + 1, moved.X, 6);
        Assert.Equal(hung.Y + 0.2, moved.Y, 6);
    }

    [Fact]
    public void A_piece_dragged_up_the_wall_stays_on_it_past_the_drawn_top()
    {
        var piece = Piece(Cabinet, SurfaceSet.Any);
        var low = Aim(At(3, 0.8), piece)!;

        // The floor behind the low wall is what the mouse meets once it is above the drawn part.
        var behind = FloorAt(3, 4, 9);

        Assert.Equal(Surface.Wall, Aim(At(3, 1.6), piece, behind, hold: low.Hold)!.Surface);
        Assert.Equal(Surface.Floor, Aim(At(3, 1.6), piece, behind)!.Surface);
    }

    [Fact]
    public void Cabinets_line_up_side_by_side_at_the_same_height()
    {
        var piece = Piece(Cabinet, SurfaceSet.Wall);
        var first = Aim(At(2, 0.8), piece)!.Pose;
        var scene = Scene(around: new[] { new PlacedPiece(first, Cabinet, false) });

        var aimed = Aim(At(3.06, 0.87), piece, scene: scene, snap: true)!;

        Assert.Equal(3, aimed.Pose.X, 6);
        Assert.Equal(first.Y, aimed.Pose.Y, 6);
        Assert.Equal(2, aimed.Guides.Count);
        Assert.All(aimed.Guides, guide => Assert.Equal(-1, guide.Outward.Z, 6));

        var free = Aim(At(3.06, 0.87), piece, scene: scene)!;

        Assert.Equal(3.06, free.Pose.X, 6);
        Assert.Empty(free.Guides);
    }

    [Fact]
    public void A_piece_over_a_window_is_refused_and_one_beside_it_is_not()
    {
        var piece = Piece(Cabinet, SurfaceSet.Wall);
        var window = new PlacedPiece(new Pose(4, 1.5, 0, 0, 0, 0), PieceSize.OfType(SlotTypes.Window), true);
        var scene = Scene(Walls(window));

        Assert.Equal(AimProblem.CoversWindow, Aim(At(4, 1.5), piece, scene: scene)!.Problem);
        Assert.Equal(AimProblem.None, Aim(At(1, 1.5), piece, scene: scene)!.Problem);
    }

    [Fact]
    public void A_piece_taller_than_the_wall_is_refused()
    {
        var tall = new PieceSize(-0.5, 0, -0.15, 0.5, 4.5, 0.15);

        Assert.Equal(AimProblem.TooTall, Aim(At(3, 0.8), Piece(tall, SurfaceSet.Wall))!.Problem);
    }

    [Fact]
    public void A_ceiling_lamp_goes_up_by_itself_with_its_top_at_the_ceiling()
    {
        var aimed = Aim(At(3, 0), Piece(Lamp, SurfaceSet.Ceiling), FloorAt(3, -2), grip: new AimGrip(0, 0, 0, 0, 90, false))!;

        Assert.Equal(Surface.Ceiling, aimed.Surface);
        Assert.Equal(new Pose(3, 2.8 - WallFaces.Standoff, -2, 0, 90, 0), aimed.Pose);
    }

    [Fact]
    public void A_piece_for_anywhere_goes_up_only_when_sent_and_hangs_by_its_back()
    {
        var piece = Piece(Cabinet, SurfaceSet.Any);

        Assert.Equal(Surface.Floor, Aim(At(3, 0), piece, FloorAt(3, -2, 3))!.Surface);

        var up = Aim(At(3, 0), piece, FloorAt(3, -2, 3), grip: new AimGrip(0, 0, 0, 0, 0, true))!;

        Assert.Equal(Surface.Ceiling, up.Surface);
        Assert.Equal(270, up.Pose.Rx, 6);
    }

    [Fact]
    public void A_ceiling_piece_has_no_place_where_the_ceiling_is_not_known()
    {
        Assert.Null(Aim(At(3, 0), Piece(Lamp, SurfaceSet.Ceiling), FloorAt(3, -2), Scene(ceiling: null)));
    }

    [Fact]
    public void A_wall_piece_on_the_floor_stands_on_its_bottom()
    {
        var centered = new PieceSize(-0.3, -0.25, -0.1, 0.3, 0.25, 0.1);

        Assert.Equal(0.25, Aim(At(3, 0), Piece(centered, SurfaceSet.Any), FloorAt(3, -2, 3))!.Pose.Y, 6);
    }

    private const SurfaceSet OnTop = SurfaceSet.Floor | SurfaceSet.Top;

    private static readonly PieceSize Vase = new(-0.1, 0, -0.1, 0.1, 0.3, 0.1);
    private static readonly PieceSize TableSize = new(-0.6, 0, -0.4, 0.6, 0.8, 0.4);
    private static readonly PlacedPiece Table = new(new Pose(3, 0, -2, 0, 0, 0), TableSize, false);

    private static SurfaceRay Down(double x, double z) => new(x, 5, z, 0, -1, 0);

    [Fact]
    public void A_small_piece_goes_on_the_table_under_the_mouse_and_counts_as_a_floor_piece()
    {
        var aimed = Aim(Down(3.2, -2.1), Piece(Vase, OnTop, SlotTypes.Small), FloorAt(3.2, -2.1), Scene(around: new[] { Table }))!;

        Assert.Equal(Surface.Floor, aimed.Surface);
        Assert.Equal(0.8, aimed.TopY!.Value, 6);
        Assert.Equal((3.2, 0.8, -2.1), (aimed.Pose.X, aimed.Pose.Y, aimed.Pose.Z));
    }

    [Theory]
    [InlineData(4, -2, SurfaceSet.Floor | SurfaceSet.Top)]
    [InlineData(3, -2, SurfaceSet.Floor)]
    [InlineData(3, -2, SurfaceSet.Any)]
    public void A_piece_beside_the_table_or_not_made_for_one_stays_on_the_floor(double x, double z, SurfaceSet surfaces)
    {
        var aimed = Aim(Down(x, z), Piece(Vase, surfaces, SlotTypes.Small), FloorAt(x, z), Scene(around: new[] { Table }))!;

        Assert.Null(aimed.TopY);
        Assert.Equal(0, aimed.Pose.Y, 6);
    }

    [Fact]
    public void A_turned_table_holds_a_piece_only_where_the_table_really_is()
    {
        var turned = Scene(around: new[] { Table with { Pose = Table.Pose with { Ry = 90 } } });

        Assert.Null(Aim(Down(3.5, -2), Piece(Vase, OnTop), FloorAt(3.5, -2), turned)!.TopY);
        Assert.NotNull(Aim(Down(3, -2.5), Piece(Vase, OnTop), FloorAt(3, -2.5), turned)!.TopY);
    }

    [Fact]
    public void A_rug_and_a_ceiling_lamp_hold_nothing()
    {
        var rug = Table with { Size = TableSize with { MaxY = 0.02 } };
        var hanging = new PlacedPiece(new Pose(3, 2.8, -2, 0, 0, 0), Lamp, false);

        Assert.Null(Aim(Down(3, -2), Piece(Vase, OnTop), FloorAt(3, -2), Scene(around: new[] { rug, hanging }))!.TopY);
    }

    [Fact]
    public void A_piece_can_stand_on_a_piece_that_stands_on_a_table()
    {
        var book = new PlacedPiece(new Pose(3, 0.8, -2, 0, 0, 0), new PieceSize(-0.2, 0, -0.2, 0.2, 0.1, 0.2), false);

        Assert.Equal(0.9, Aim(Down(3, -2), Piece(Vase, OnTop), FloorAt(3, -2), Scene(around: new[] { Table, book }))!.Pose.Y, 6);
    }

    [Theory]
    [InlineData(0, 0, 0, 1, 0, 0, 0, 1, 0)]
    [InlineData(0, 0, 0, 0, 0, 2, 0, 1, 0)]
    [InlineData(0, 1, 0, 3, 1, 0, 0, 0, -1)]
    [InlineData(0, 1, 0, 0, 2, 0, 1, 0, 0)]
    [InlineData(1, 1, 1, 1, 1, 1, 0, 0, 1)]
    public void A_line_faces_away_from_the_surface_it_lies_on(double x1, double y1, double z1, double x2, double y2, double z2, double nx, double ny, double nz)
    {
        var (a, b, c, d) = new SurfaceGuide((x1, y1, z1), (x2, y2, z2), (nx, ny, nz)).Strip(0.01, 0.005);

        Assert.True(Facing(a, b, c) > 0);
        Assert.True(Facing(a, c, d) > 0);
        Assert.All(new[] { a, b, c, d }, at => Assert.Equal(0.005, (at.X - x1) * nx + (at.Y - y1) * ny + (at.Z - z1) * nz, 9));

        double Facing((double X, double Y, double Z) p, (double X, double Y, double Z) q, (double X, double Y, double Z) r)
        {
            var (ux, uy, uz) = (q.X - p.X, q.Y - p.Y, q.Z - p.Z);
            var (vx, vy, vz) = (r.X - p.X, r.Y - p.Y, r.Z - p.Z);

            return (uy * vz - uz * vy) * nx + (uz * vx - ux * vz) * ny + (ux * vy - uy * vx) * nz;
        }
    }
}

/// <summary>Dragging a wall spot along the walls in the editor.</summary>
public class WallDragTests
{
    private static readonly double Depth = PieceSize.OfType(SlotTypes.Wall).MaxZ;
    private static readonly GameSpot Clock = new("Map1_Wall_1", SlotTypes.Wall, Floors.Ground, 1, new Pose(2, 1.5, -0.005 - Depth, 0, 0, 0));
    private static readonly GameSpot Shelf = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(5, 0, -3, 0, 0, 0));

    private static readonly WallSet Walls =
        WallSet.Of(new[] { new ReadWall(WallBox.From(new WallPiece((0, 0), (8, 0), (8, 0.2), 0, 2.5)), false) }, 0, new[] { new PlacedPiece(new Pose(6, 1.5, 0, 0, 0, 0), PieceSize.OfType(SlotTypes.Window), true) });

    private readonly Editor _editor = new(new FloorLayout(Homes.WageSlave), new[] { Clock, Shelf }, Surroundings.Plain with { WallSetOf = _ => Walls });
    private readonly DragControl _drag;

    public WallDragTests() => _drag = new DragControl(_editor);

    private static SurfaceRay At(double x, double y) => new(x, y, -5, 0, 0, 1);

    private Pose Now => _editor.AllSpots.First(spot => spot.Name == Clock.Name).Pose;

    private void Drag(SurfaceRay from, params SurfaceRay[] to)
    {
        _drag.Press(Clock.Name, 0, 0, null, null, from);

        foreach (var ray in to) _drag.Move(100, 0, ray, null, Floors.Ground, false);
    }

    [Fact]
    public void A_wall_spot_follows_the_mouse_along_and_up_the_wall()
    {
        Drag(At(2.1, 1.4), At(3.1, 1.4), At(3.6, 1.9));

        Assert.Equal(Outcome.Changed(Texts.Keys.Moved), _drag.Release());
        Assert.Equal(3.5, Now.X, 6);
        Assert.Equal(2.0, Now.Y, 6);
        Assert.Equal(Clock.Pose.Z, Now.Z, 6);

        _editor.Undo();

        Assert.Equal(Clock.Pose, Now);
        Assert.False(_editor.Layout.CanUndo);
    }

    [Fact]
    public void A_drop_over_a_window_keeps_the_spot_in_the_hand_and_says_why()
    {
        Drag(At(2, 1.5), At(6, 1.5));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.CoversWindow), _editor.Drop());
        Assert.NotNull(_editor.Hand);
        Assert.Equal(Clock.Pose, Now);
    }

    [Fact]
    public void Nudging_the_held_spot_moves_it_on_the_wall_and_it_stays_nudged_when_aimed_again()
    {
        Drag(At(2, 1.5), At(3, 1.5));

        var before = _editor.Hand!.Aimed!.Pose;

        _editor.Nudge(NudgeDirection.Right, 0, 1);
        _editor.Nudge(NudgeDirection.Up, 0, 1);

        var nudged = _editor.Hand!.Aimed!.Pose;

        Assert.True(nudged.X > before.X);
        Assert.True(nudged.Y > before.Y);
        Assert.Equal(before.Z, nudged.Z, 9);

        var again = _editor.Aim(At(3, 1.5), null, Floors.Ground, false)!.Pose;

        Assert.Equal(nudged.X, again.X, 6);
        Assert.Equal(nudged.Y, again.Y, 6);
    }

    [Fact]
    public void A_spot_held_on_a_wall_cannot_be_turned()
    {
        Drag(At(2, 1.5), At(3, 1.5));

        Assert.Equal(Outcome.Unchanged(Texts.Keys.WallFaces), _editor.Turn(1));
        Assert.Equal(0, _editor.Hand!.Aimed!.Pose.Ry, 6);
    }

    [Fact]
    public void Off_the_wall_the_spot_goes_by_the_floor_and_off_both_nothing_moves()
    {
        Drag(At(2, 1.5), At(3, 1.5));

        var off = new SurfaceRay(20, 5, -5, 0, -1, 0);

        Assert.Null(_editor.Aim(off, null, Floors.Ground, false));
        Assert.Equal(3, _editor.Hand!.Aimed!.Pose.X, 6);
        Assert.Equal(Surface.Floor, _editor.Aim(off, new SurfaceHit(Surface.Floor, Floors.Ground, (20, 0, -5), (0, 1, 0), null, 5), Floors.Ground, false)!.Surface);
    }

    [Fact]
    public void A_floor_spot_goes_by_the_floor_even_with_the_mouse_on_a_wall()
    {
        _drag.Press(Shelf.Name, 0, 0, 5, -3, At(5, 0.5));
        _drag.Move(100, 0, At(4, 0.5), new SurfaceHit(Surface.Floor, Floors.Ground, (4, 0, -2), (0, 1, 0), null, 9), Floors.Ground, false);

        Assert.Equal(new Pose(4, 0, -2, 0, 0, 0), _editor.Hand!.Aimed!.Pose);
    }
}
