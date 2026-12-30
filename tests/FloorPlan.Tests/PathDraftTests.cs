using System;
using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The draft turned into what the path check takes: every spot on the floor counts as if its piece stood there, moved
/// furniture counts at its new place, furniture whose spot is gone leaves the floor, and the walls, doors and stairs
/// of that floor come through. Its report turns into the Check button's list only when it is ready.
/// </summary>
public class PathDraftTests
{
    private const int Map = 1;

    private static readonly Dictionary<string, HomePiece> Nothing = new();
    private static readonly Dictionary<string, Point3> NoStandPoints = new();

    [Fact]
    public void An_empty_spot_counts_as_a_piece_of_its_type_standing_there()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Medium, 2, 0, 2) });
        var piece = Assert.Single(floor.Pieces);

        Assert.False(piece.Filled);
        Assert.Null(piece.GamePose);
        Assert.Equal((2.0, 0.0, 2.0, 1.0, 1.0, 0.5), (piece.Body.X, piece.Body.Bottom, piece.Body.Z, piece.Body.HalfX, piece.Body.Top, piece.Body.HalfZ));
        Assert.Equal(new[] { "A" }, PathCheck.StandIns(floor).Select(b => b.Spot));
    }

    [Fact]
    public void A_piece_standing_in_the_home_uses_its_own_size()
    {
        var standing = new Dictionary<string, HomePiece> { ["A"] = new("A", new Pose(2, 0, 2, 0, 0, 0), new PieceSize(-0.3, 0, -0.2, 0.3, 0.8, 0.2)) };
        var piece = Assert.Single(Build(new[] { Spot("A", SlotTypes.Large, 2, 0, 2) }, standing).Pieces);

        Assert.True(piece.Filled);
        Assert.Equal((0.3, 0.2, 0.8), (piece.Body.HalfX, piece.Body.HalfZ, piece.Body.Top));
    }

    [Fact]
    public void A_free_lamp_on_the_floor_blocks_though_its_row_is_a_wall_type()
    {
        var lamp = new DraftSpot("Lamp", SlotTypes.Wall, Map, new Pose(2, 0, 2, 0, 0, 0), Surface.Floor);

        Assert.Equal(new[] { "Lamp" }, PathCheck.StandIns(Build(new[] { lamp })).Select(b => b.Spot));
    }

    [Fact]
    public void A_piece_hung_on_a_wall_or_the_ceiling_is_checked_but_never_blocks()
    {
        var low = new DraftSpot("Low", SlotTypes.Medium, Map, new Pose(1, 0.9, 1, 0, 0, 0), Surface.Wall);
        var ceiling = new DraftSpot("Ceiling", SlotTypes.Small, Map, new Pose(2, 1.5, 3, 0, 0, 0), Surface.Ceiling);
        var floor = Build(new[] { low, ceiling });

        Assert.Equal(new[] { "Low", "Ceiling" }, floor.Pieces.Select(p => p.Spot));
        Assert.Empty(PathCheck.StandIns(floor));
    }

    [Fact]
    public void A_moved_piece_counts_at_its_new_place_and_takes_its_obstacles_along()
    {
        var home = new Pose(1, 0, 1, 0, 0, 0);
        var standing = new Dictionary<string, HomePiece> { ["A"] = new("A", home, null) };
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 3, 0, 3) }, standing);
        var piece = Assert.Single(floor.Pieces);
        var place = PathCheck.Place(home, home.Moved(0.2, 0, 0), floor);

        Assert.Equal((3.0, 3.0), (piece.Body.X, piece.Body.Z));
        Assert.Equal(home, piece.GamePose);
        Assert.Equal("A", place.Spot);
        Assert.False(place.IsGone);
        Assert.Equal(3.2, place.At.X, 6);
        Assert.Equal(3.0, place.At.Z, 6);
        Assert.Empty(floor.Gone);
    }

    [Fact]
    public void Furniture_whose_spot_the_draft_takes_away_leaves_the_floor()
    {
        var gone = new Pose(1, 0, 1, 0, 0, 0);
        var standing = new Dictionary<string, HomePiece>
        {
            ["Gone"] = new("Gone", gone, null),
            ["Upstairs"] = new("Upstairs", new Pose(1, 3, 1, 0, 0, 0), null),
            ["Kept"] = new("Kept", new Pose(2, 0, 2, 0, 0, 0), null),
            ["Other"] = new("Other", new Pose(3, 0, 3, 0, 0, 0), null),
        };
        var spots = new[] { Spot("Kept", SlotTypes.Small, 2, 0, 2), Spot("Other", SlotTypes.Small, 3, 0, 3) with { Map = 2 } };
        var floor = Build(spots, standing);

        Assert.Equal(new[] { gone }, floor.Gone);
        Assert.True(PathCheck.Place(gone, gone, floor).IsGone);
        Assert.False(PathCheck.Place(new Pose(2, 0, 2, 0, 0, 0), new Pose(2, 0, 2, 0, 0, 0), floor).IsGone);
        Assert.DoesNotContain(floor.Pieces, piece => piece.Spot == "Gone");
    }

    [Fact]
    public void The_walls_on_this_floor_come_through_turned_the_way_they_run()
    {
        // A wall 4 m long running north along x = 5, and one on the floor above.
        var walls = new[] { new WallBox(5, 5, 0, 1, 2, 0.1, 0, 2.5), new WallBox(5, 5, 1, 0, 2, 0.1, 3, 5.5) };
        var floor = PathDraft.Build(Map, 0, new[] { Spot("A", SlotTypes.Small, 2, 0, 2) }, Nothing, NoStandPoints, walls, Array.Empty<PathAnchor>());
        var wall = Assert.Single(floor.Walls);
        var corners = wall.Corners();

        Assert.Equal(4.9, corners.Min(c => c.X), 6);
        Assert.Equal(5.1, corners.Max(c => c.X), 6);
        Assert.Equal(3.0, corners.Min(c => c.Z), 6);
        Assert.Equal(7.0, corners.Max(c => c.Z), 6);
        Assert.Equal((0.0, 2.5), (wall.Bottom, wall.Top));
    }

    [Fact]
    public void A_slanted_wall_slants_the_right_way()
    {
        // 4 m long, running along (0.6, 0.8) from its middle at (5, 5), so its ends are at (6.2, 6.6) and (3.8, 3.4).
        var walls = new[] { new WallBox(5, 5, 0.6, 0.8, 2, 0.1, 0, 2.5) };
        var floor = PathDraft.Build(Map, 0, new[] { Spot("A", SlotTypes.Small, 2, 0, 2) }, Nothing, NoStandPoints, walls, Array.Empty<PathAnchor>());
        var wall = Assert.Single(floor.Walls);

        Assert.True(wall.Crosses(6.0, 6.7, 6.2, 6.2, 1.0));
        Assert.False(wall.Crosses(6.0, 3.7, 6.2, 3.2, 1.0));
    }

    [Fact]
    public void Doors_and_stairs_on_this_floor_are_the_anchors()
    {
        var spots = new[]
        {
            Spot("Front", SlotTypes.Door, 2, 0, 0),
            Spot("Upper door", SlotTypes.Door, 2, 3, 0) with { Map = 2 },
            Spot("A", SlotTypes.Small, 2, 0, 2),
        };
        var anchors = new[] { new PathAnchor("Stairs", new Point3(4, 0.2, 4)), new PathAnchor("Stairs top", new Point3(4, 3, 4)) };
        var floor = PathDraft.Build(Map, 0, spots, Nothing, NoStandPoints, Array.Empty<WallBox>(), anchors);

        Assert.Equal(new[] { "Front", "Stairs" }, floor.Anchors.Select(a => a.Name));
        Assert.Equal(new[] { "A" }, floor.Pieces.Select(p => p.Spot));
    }

    [Fact]
    public void The_floor_area_covers_every_piece_with_room_around_it()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 2, 0, 2), Spot("B", SlotTypes.Small, 6, 0, 4) });
        var reach = Math.Sqrt(0.5) + PathDraft.AreaMargin;

        Assert.Equal(2 - reach, floor.Area.MinX, 6);
        Assert.Equal(6 + reach, floor.Area.MaxX, 6);
        Assert.Equal(2 - reach, floor.Area.MinZ, 6);
        Assert.Equal(4 + reach, floor.Area.MaxZ, 6);
    }

    [Fact]
    public void A_report_that_is_missing_or_not_available_leaves_the_plain_floor_check_in_place()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 2, 0, 2) });
        var failed = PathReport.NotAvailable("the copy failed") with { Unusable = new[] { "A" } };

        Assert.Null(PathDraft.Problems(null, floor));
        Assert.Null(PathDraft.Problems(failed, floor));
        Assert.False(PathDraft.ShowsPaths(null, floor, Map));
        Assert.False(PathDraft.ShowsPaths(failed, floor, Map));
    }

    [Fact]
    public void A_ready_report_shows_only_on_the_floor_it_is_about()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 2, 0, 2) });
        var ready = Report(Array.Empty<string>(), Array.Empty<string>());

        Assert.True(PathDraft.ShowsPaths(ready, floor, Map));
        Assert.False(PathDraft.ShowsPaths(ready, floor, Map + 1));
        Assert.False(PathDraft.ShowsPaths(ready, null, Map));
    }

    [Fact]
    public void Spots_nobody_can_reach_and_cut_off_doors_are_the_problems()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 2, 0, 2), Spot("B", SlotTypes.Bed, 5, 0, 5) });
        var problems = PathDraft.Problems(Report(new[] { "B" }, new[] { "Stairs" }), floor);

        Assert.Equal(new[] { new Problem(ProblemKind.Unreachable, "B", SlotTypes.Bed), new Problem(ProblemKind.CutOff, "Stairs", SlotTypes.Door) }, problems!);
        Assert.Empty(PathDraft.Problems(Report(Array.Empty<string>(), Array.Empty<string>()), floor)!);
    }

    [Fact]
    public void The_boxes_drawn_red_are_the_unreachable_spots_that_are_not_left_out()
    {
        var floor = Build(new[] { Spot("A", SlotTypes.Small, 2, 0, 2), Spot("B", SlotTypes.Small, 5, 0, 5), Spot("C", SlotTypes.Small, 8, 0, 8) });
        var red = PathDraft.UnusableBodies(Report(new[] { "B", "C" }, Array.Empty<string>()), floor, name => name == "C");

        Assert.Equal(new[] { 5.0 }, red.Select(box => box.X));
    }

    [Fact]
    public void A_box_has_its_corners_in_order_round_it()
    {
        var corners = new TurnedBox(1, 0, 1, 0.5, 1, 0.25, 90).Corners();

        // A quarter turn lays the long side along z.
        Assert.All(corners, c => Assert.Equal(0.25, Math.Abs(c.X - 1), 6));
        Assert.All(corners, c => Assert.Equal(0.5, Math.Abs(c.Z - 1), 6));

        for (var i = 0; i < 4; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % 4]);
            var side = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

            Assert.True(Math.Abs(side - 0.5) < 1e-6 || Math.Abs(side - 1.0) < 1e-6, $"side {i} is {side}");
        }
    }

    private static PathFloor Build(DraftSpot[] spots, Dictionary<string, HomePiece>? standing = null) =>
        PathDraft.Build(Map, 0, spots, standing ?? Nothing, NoStandPoints, Array.Empty<WallBox>(), Array.Empty<PathAnchor>());

    private static DraftSpot Spot(string name, int type, double x, double y, double z) => new(name, type, Map, new Pose(x, y, z, 0, 0, 0));

    private static PathReport Report(string[] unusable, string[] cutOff) =>
        new(true, null, unusable, cutOff, Array.Empty<Point3>(), Array.Empty<Point3>());
}
