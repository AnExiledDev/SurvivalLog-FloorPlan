using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The path check asks the game's pathfinder whether a character can walk up to each piece of a draft. These tests
/// run it on a 4 by 4 m room of small cells with the door on the south wall, so each rule can be seen to decide the
/// answer: any side of a piece will do, nothing may stand between the character and the piece, an empty spot counts
/// as filled, and doors or stairs the home already keeps apart are never blamed on the draft.
/// </summary>
public class PathCheckTests
{
    private static readonly FloorRect Room = new(0, 0, 4, 4);
    private static readonly PathAnchor Door = new("Door", new Point3(2, 0, 0.3));
    private static readonly PathAnchor Stairs = new("Stairs", new Point3(2, 0, 3.7));

    [Fact]
    public void A_piece_against_the_wall_is_used_from_the_one_side_left_open()
    {
        // The piece faces the north wall and has map objects hugging both ends, so only its back is open.
        var piece = Piece("P", 2, 3.7, 0.4, 0.3);
        var report = Check(Floor(piece), Block(1.1, 3.2, 1.6, 4), Block(2.4, 3.2, 2.9, 4));

        Assert.True(report.Available);
        Assert.Empty(report.Unusable);
    }

    [Fact]
    public void A_piece_boxed_in_by_map_objects_is_unusable()
    {
        // The ring leaves 0.3 m between it and the piece, too narrow to stand in, and the floor outside it is 0.8 m away.
        var piece = Piece("P", 2, 2, 0.3, 0.3);
        var report = Check(Floor(piece), Block(1.1, 1.1, 2.9, 1.4), Block(1.1, 2.6, 2.9, 2.9), Block(1.1, 1.4, 1.4, 2.6), Block(2.6, 1.4, 2.9, 2.6));

        Assert.Equal(new[] { "P" }, report.Unusable);
    }

    [Fact]
    public void A_gap_just_wider_than_a_character_lets_them_through()
    {
        var report = GapCheck(0.42);

        Assert.Empty(report.Unusable);
        Assert.Empty(report.CutOff);
    }

    [Fact]
    public void A_gap_just_narrower_than_a_character_cuts_off_the_floor_behind_it()
    {
        var report = GapCheck(0.38);

        Assert.Equal(new[] { "P" }, report.Unusable);
        Assert.NotEmpty(report.CutOff);
        Assert.All(report.CutOff, point => Assert.True(point.Z > 2.2));
        Assert.All(report.Joined, point => Assert.True(point.Z < 1.8));
    }

    [Fact]
    public void A_turned_piece_is_reached_past_its_end()
    {
        // A 2 m long piece turned a quarter turn fills a pocket that is open only at its south end. Read without its
        // turn it would lie across the pocket, and every floor it could reach would be 1 m from it.
        var piece = Piece("P", 2, 2.5, 1.0, 0.2, ry: 90);
        var report = Check(Floor(piece), Block(1.0, 1.4, 1.7, 3.5), Block(2.3, 1.4, 3.0, 3.5), Block(1.0, 3.5, 3.0, 4.0));

        Assert.Empty(report.Unusable);
    }

    [Fact]
    public void A_piece_with_a_thin_map_object_between_it_and_the_floor_is_unusable()
    {
        // The floor past the thin boards is within 0.7 m of the piece, but a character can't reach across them.
        var piece = Piece("P", 0.3, 3.7, 0.3, 0.3);
        var boards = new[] { Block(0, 3.1, 1.0, 3.15), Block(0.9, 3.1, 0.95, 4) };

        Assert.Equal(new[] { "P" }, Check(Floor(piece), boards).Unusable);
        Assert.Empty(Check(Floor(piece)).Unusable);
    }

    [Fact]
    public void Moving_a_piece_into_the_only_way_through_cuts_off_the_stairs()
    {
        // The piece stands by the door in the home; the draft moves it into the opening of the middle wall.
        var moved = Piece("M", 2, 2, 0.5, 0.2, type: SlotTypes.Large, game: new Pose(3.3, 0, 0.9, 0, 0, 0));
        var report = Check(Floor(new[] { moved }, Door, Stairs), MiddleWall());

        Assert.Equal(new[] { "Stairs" }, report.CutOffAnchors);

        // The floor past the piece still joins the stairs, so it is not drawn as cut off.
        Assert.Empty(report.CutOff);
        Assert.Contains(report.Joined, point => point.Z > 2.2);
    }

    [Fact]
    public void Doors_the_home_already_keeps_apart_are_never_reported()
    {
        // The middle wall has no opening at all, in the home as in the draft.
        var north = Piece("N", 3.5, 3.5, 0.3, 0.3);
        var report = Check(Floor(new[] { north }, Door, Stairs), Block(0, 1.8, 4, 2.2));

        Assert.True(report.Available);
        Assert.Empty(report.CutOffAnchors);
        Assert.Empty(report.Unusable);
        Assert.Empty(report.CutOff);
        Assert.Contains(report.Joined, point => point.Z > 2.2);
        Assert.Contains(report.Joined, point => point.Z < 1.8);
    }

    [Fact]
    public void An_empty_spot_is_checked_as_if_its_piece_stood_there()
    {
        var empty = Piece("E", 2, 2, 0.5, 0.2, type: SlotTypes.Large, filled: false);
        var behind = Piece("P", 2, 3.6, 0.3, 0.2);
        var floor = Floor(new[] { empty, behind }, Door);

        Assert.Equal(new[] { "E" }, PathCheck.StandIns(floor).Select(b => b.Spot));
        Assert.Equal(new[] { "P" }, Check(floor, MiddleWall()).Unusable);
    }

    [Fact]
    public void Empty_high_wall_and_tabletop_spots_add_no_obstacle()
    {
        var wall = Hung(Piece("W", 2, 2, 0.5, 0.2, type: SlotTypes.Wall, filled: false), Surface.Wall, 2.1);
        var top = Piece("T", 1, 1, 0.3, 0.3, type: SlotTypes.Tabletop, filled: false);
        var behind = Piece("P", 2, 3.6, 0.3, 0.2);
        var floor = Floor(new[] { wall, top, behind }, Door);

        Assert.Empty(PathCheck.StandIns(floor));
        Assert.DoesNotContain("P", Check(floor, MiddleWall()).Unusable);
    }

    [Fact]
    public void An_empty_lamp_spot_on_the_floor_blocks_like_any_floor_piece()
    {
        // A free lamp has a wall type row, but standing on the floor it is in the way all the same.
        var lamp = Piece("L", 2, 2, 0.5, 0.2, type: SlotTypes.Wall, filled: false) with { Surface = Surface.Floor };
        var behind = Piece("P", 2, 3.6, 0.3, 0.2);
        var floor = Floor(new[] { lamp, behind }, Door);

        Assert.Equal(new[] { "L" }, PathCheck.StandIns(floor).Select(b => b.Spot));
        Assert.Equal(new[] { "P" }, Check(floor, MiddleWall()).Unusable);
    }

    [Fact]
    public void A_hung_piece_blocks_only_when_it_comes_down_lower_than_a_character()
    {
        var low = Hung(Piece("Low", 2, 2, 0.5, 0.2, type: SlotTypes.Wall, filled: false), Surface.Wall, 1.0);
        var high = Hung(Piece("High", 1, 1, 0.5, 0.2, type: SlotTypes.Wall, filled: false), Surface.Wall, 2.1);
        var ceiling = Hung(Piece("Ceiling", 3, 1, 0.5, 0.2, type: SlotTypes.Medium, filled: false), Surface.Ceiling, 1.5);
        var floor = Floor(new[] { low, high, ceiling }, Door);

        Assert.Equal(new[] { "Low", "Ceiling" }, PathCheck.StandIns(floor).Select(b => b.Spot));
    }

    [Fact]
    public void A_low_cabinet_on_the_wall_closes_the_gap_a_high_one_leaves_open()
    {
        var behind = Piece("P", 2, 3.6, 0.3, 0.2);
        var low = Hung(Piece("C", 2, 2, 0.5, 0.2, type: SlotTypes.Wall, filled: false), Surface.Wall, 1.0);
        var high = Hung(Piece("C", 2, 2, 0.5, 0.2, type: SlotTypes.Wall, filled: false), Surface.Wall, 2.1);

        Assert.Equal(new[] { "P" }, Check(Floor(new[] { low, behind }, Door), MiddleWall()).Unusable);
        Assert.DoesNotContain("P", Check(Floor(new[] { high, behind }, Door), MiddleWall()).Unusable);
    }

    [Fact]
    public void A_wall_piece_is_used_from_its_stand_point()
    {
        // The floor under the shelf is open, but its stand point is in a corner closed off by map objects.
        var shelf = Shelf(new Point3(3.5, 0, 3.5));

        Assert.Equal(new[] { "S" }, Check(Floor(shelf), CornerPen()).Unusable);
    }

    [Fact]
    public void A_wall_piece_with_no_stand_point_is_used_from_the_floor_below_it()
    {
        Assert.Empty(Check(Floor(Shelf(null)), CornerPen()).Unusable);
    }

    [Fact]
    public void A_wall_piece_whose_stand_point_is_off_the_floor_is_used_from_the_floor_below_it()
    {
        // The stand point is inside a map object, so the game finds no floor at it and works it out like a floor piece.
        Assert.Empty(Check(Floor(Shelf(new Point3(3.5, 0, 3.5))), Block(3.0, 3.0, 4.0, 4.0)).Unusable);
    }

    [Theory]
    [InlineData(0.35, true)]
    [InlineData(0.65, false)]
    public void A_piece_is_used_from_up_to_70_cm_away_and_no_further(double step, bool isUsable)
    {
        // A low step all around the piece keeps characters off it. They can see over it, so only the distance decides:
        // they stand 0.2 m further out than the step is wide.
        var piece = Piece("P", 2, 2, 0.3, 0.3);
        var low = TurnedBox.Of(new FloorRect(1.7 - step, 1.7 - step, 2.3 + step, 2.3 + step), 0, 0.1);

        Assert.Equal(isUsable, Check(Floor(piece), low).Unusable.Count == 0);
    }

    [Fact]
    public void The_obstacle_of_a_piece_never_stands_in_the_way_of_using_that_piece()
    {
        // The game gives some furniture an obstacle wider than the piece. The same box from anything else blocks it.
        var piece = Piece("P", 2, 2, 0.3, 0.3);
        var wide = Block(1.5, 1.5, 2.5, 2.5);

        Assert.Empty(CheckWith(piece, new PathBlocker("P", wide)).Unusable);
        Assert.Equal(new[] { "P" }, CheckWith(piece, new PathBlocker("Q", wide)).Unusable);
    }

    [Fact]
    public void Floor_no_door_reaches_in_the_home_either_is_never_drawn_as_cut_off()
    {
        // The wall already closes off the north half in the home, and no door or stairs is on that side.
        var report = Check(Floor(Piece("P", 1, 1, 0.3, 0.3)), Block(0, 1.8, 4, 2.2));

        Assert.True(report.Available);
        Assert.Empty(report.CutOff);
        Assert.NotEmpty(report.Joined);
        Assert.All(report.Joined, point => Assert.True(point.Z < 1.8));
    }

    [Fact]
    public void A_floor_with_no_door_on_the_walkable_floor_gives_no_answer()
    {
        var piece = Piece("P", 2, 2, 0.3, 0.3);

        Assert.False(Check(Floor(new[] { piece })).Available);
        Assert.False(Check(Floor(new[] { piece }, new PathAnchor("Door", new Point3(2, 5, 0.3)))).Available);
    }

    [Fact]
    public void A_piece_stays_with_its_furniture_and_a_deleted_spot_takes_its_furniture_away()
    {
        var game = new Pose(1, 0, 1, 0, 0, 0);
        var moved = Piece("M", 3, 2, 0.5, 0.5, ry: 90, game: game);
        var gone = new Pose(0.5, 0, 3.5, 0, 0, 0);
        var floor = Floor(new[] { moved }, Door) with { Gone = new[] { gone } };
        var leg = new Pose(1.2, 0, 1, 0, 0, 0);

        var follows = PathCheck.Place(game, leg, floor);
        var left = PathCheck.Place(gone, gone, floor);
        var stays = PathCheck.Place(new Pose(3, 0, 3, 0, 0, 0), new Pose(3, 0, 3, 0, 0, 0), floor);

        Assert.Equal("M", follows.Spot);
        Assert.False(follows.IsGone);
        Assert.Equal(3, follows.At.X, 6);
        Assert.Equal(1.8, follows.At.Z, 6);
        Assert.True(left.IsGone);
        Assert.Null(stays.Spot);
        Assert.False(stays.IsGone);
        Assert.Equal(new Pose(3, 0, 3, 0, 0, 0), stays.At);
    }

    [Fact]
    public void A_turned_box_measures_along_its_own_sides()
    {
        var box = new TurnedBox(0, 0.5, 0, 1.0, 0.5, 0.2, 90);
        var (edgeX, edgeZ) = box.Edge(0, -1);

        Assert.Equal(0, box.FlatDistance(0, 0.9), 6);
        Assert.Equal(0.3, box.FlatDistance(0.5, 0), 6);
        Assert.Equal(0, edgeX, 6);
        Assert.Equal(-1.0, edgeZ, 6);
        Assert.True(box.Crosses(-1, 0.5, 1, 0.5, 0.15));
        Assert.False(box.Crosses(-1, 1.5, 1, 1.5, 0.15));
        Assert.False(box.Crosses(-1, 0.5, 1, 0.5, 1.5));
    }

    /// <summary>
    /// A middle wall with an opening from x 1.5 to 2.5, two pieces moved into it with a gap between them, and a piece
    /// past it. In the home, the two pieces stand by the door and the opening is free.
    /// </summary>
    private static PathReport GapCheck(double gap)
    {
        var half = (0.5 - gap / 2) / 2;
        var a = Piece("A", 1.5 + half, 2, half, 0.2, game: new Pose(0.7, 0, 0.9, 0, 0, 0));
        var b = Piece("B", 2.5 - half, 2, half, 0.2, game: new Pose(3.3, 0, 0.9, 0, 0, 0));
        var behind = Piece("P", 2, 3.6, 0.3, 0.2);

        return Check(Floor(new[] { a, b, behind }, Door), 0.02, MiddleWall());
    }

    /// <summary>The check with one obstacle standing around the piece.</summary>
    private static PathReport CheckWith(PathPiece piece, PathBlocker blocker)
    {
        var world = new PathWorld(Room, 0, 0.05, new[] { blocker.Box });

        return new PathCheck(Floor(piece), world, world, new[] { blocker }).RunAll();
    }

    private static TurnedBox[] MiddleWall() => new[] { Block(0, 1.8, 1.5, 2.2), Block(2.5, 1.8, 4, 2.2) };

    /// <summary>A closed pen in the north east corner.</summary>
    private static TurnedBox[] CornerPen() => new[] { Block(2.9, 2.9, 3.1, 4), Block(3.1, 2.9, 4, 3.1) };

    /// <summary>A shelf on the west wall, 1.2 m up.</summary>
    private static PathPiece Shelf(Point3? standPoint)
    {
        var pose = new Pose(0.15, 1.5, 2, 0, 0, 0);

        return new PathPiece("S", SlotTypes.Wall, pose, pose, new TurnedBox(0.15, 1.5, 2, 0.15, 0.3, 0.4, 0), standPoint, true);
    }

    private static PathPiece Piece(string spot, double x, double z, double halfX, double halfZ, double ry = 0, int type = SlotTypes.Medium, Pose? game = null, bool filled = true)
    {
        var pose = new Pose(x, 0, z, 0, ry, 0);

        return new PathPiece(spot, type, pose, game ?? pose, new TurnedBox(x, 0.5, z, halfX, 0.5, halfZ, ry), null, filled);
    }

    /// <summary>The piece on that surface, its body 0.6 m tall from that height up.</summary>
    private static PathPiece Hung(PathPiece piece, Surface surface, double bottom) =>
        piece with { Surface = surface, Body = piece.Body with { Y = bottom + 0.3, HalfY = 0.3 } };

    private static TurnedBox Block(double minX, double minZ, double maxX, double maxZ) => TurnedBox.Of(new FloorRect(minX, minZ, maxX, maxZ), 0, 2.5);

    private static PathFloor Floor(PathPiece piece) => Floor(new[] { piece }, Door);

    private static PathFloor Floor(PathPiece[] pieces, params PathAnchor[] anchors) => new(1, 0, Room, pieces, anchors);

    private static PathReport Check(PathFloor floor, params TurnedBox[] mapObjects) => Check(floor, 0.05, mapObjects);

    /// <summary>
    /// The check on a home with these map objects. In the home, the filled pieces stand at their game places; in the
    /// draft, at the draft's, with the empty spots filled.
    /// </summary>
    private static PathReport Check(PathFloor floor, double cell, params TurnedBox[] mapObjects)
    {
        var standing = floor.Pieces.Where(p => p.Filled && SlotTypes.StandsOnFloor(p.Type)).ToList();
        var inHome = standing.Select(p => p.GamePose is { } game ? p.Body.Moved(game.X - p.Pose.X, 0, game.Z - p.Pose.Z) : p.Body);
        var inDraft = mapObjects.Select(box => new PathBlocker(null, box)).Concat(standing.Select(p => new PathBlocker(p.Spot, p.Body))).Concat(PathCheck.StandIns(floor)).ToList();
        var game = new PathWorld(Room, 0, cell, mapObjects.Concat(inHome));
        var draft = new PathWorld(Room, 0, cell, inDraft.Select(b => b.Box));

        return new PathCheck(floor, game, draft, inDraft).RunAll();
    }
}
