using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Each piece goes back to its own first place. Two of one piece never share one, and a piece is never sent onto a
/// first place another piece stands on.
/// </summary>
public class FirstPlacesTests
{
    private const int Blackboard = 9064;
    private const int Lamp = 916;

    private static readonly FirstPlaceRow Left = new(11, Blackboard, "HomeBuildingPos20", new Pose(0, 1, 0, 0, 0, 0));
    private static readonly FirstPlaceRow Right = new(12, Blackboard, "HomeBuildingPos21", new Pose(4, 1, 0, 0, 0, 0));

    private static StandingPiece Piece(long id, string slot, double x, int furnitureId = Blackboard) =>
        new(id, furnitureId, slot, new Pose(x, 1, 0, 0, 0, 0));

    [Fact]
    public void Two_blackboards_get_two_first_places()
    {
        var pieces = new[] { Piece(1, "FloorPlanPiece_a", 3.5), Piece(2, "FloorPlanPiece_b", 3.0) };

        var matched = FirstPlaces.Match(pieces, new[] { Left, Right });

        Assert.Equal(2, matched.Count);
        Assert.NotEqual(matched[1].RowId, matched[2].RowId);
    }

    [Fact]
    public void A_moved_piece_gets_the_nearest_first_place_nobody_has()
    {
        var onLeft = Piece(1, "HomeBuildingPos20", 0);
        var moved = Piece(2, "FloorPlanPiece_b", 0.5);

        var matched = FirstPlaces.Match(new[] { moved, onLeft }, new[] { Left, Right });

        Assert.Equal(Left, matched[1]);
        Assert.Equal(Right, matched[2]);
    }

    [Fact]
    public void A_piece_of_another_kind_never_takes_a_row()
    {
        var matched = FirstPlaces.Match(new[] { Piece(1, "HomeBuildingPos20", 0, Lamp) }, new[] { Left, Right });

        Assert.Empty(matched);
    }

    [Fact]
    public void A_piece_listed_once_per_chapter_at_one_point_has_one_first_place()
    {
        var chapterTwo = new FirstPlaceRow(11310, 90463, "Veterans_After_100", null);
        var chapterThree = new FirstPlaceRow(11507, 90463, "Veterans_After_100", null);

        var rows = FirstPlaces.Distinct(new[] { chapterThree, chapterTwo, Left });

        Assert.Equal(new[] { 11, 11310 }, rows.Select(row => row.RowId));
    }

    [Fact]
    public void A_taken_first_place_is_refused()
    {
        var moved = Piece(1, "FloorPlanPiece_a", 2);
        var lamp = Piece(2, "SomeOtherSpot", 0.1, Lamp);
        var pieces = new[] { moved, lamp };

        Assert.Equal(PutBackResult.Taken, FirstPlaces.MayPutBack(moved, Left, pieces, false));
        Assert.True(FirstPlaces.IsTaken(Left, moved.Id, pieces));
    }

    [Fact]
    public void A_free_first_place_is_allowed_unless_the_piece_is_in_use()
    {
        var moved = Piece(1, "FloorPlanPiece_a", 2);
        var pieces = new[] { moved };

        Assert.Equal(PutBackResult.Allowed, FirstPlaces.MayPutBack(moved, Left, pieces, false));
        Assert.Equal(PutBackResult.Busy, FirstPlaces.MayPutBack(moved, Left, pieces, true));
    }

    [Fact]
    public void A_piece_at_home_or_without_a_first_place_has_nothing_to_go_back_to()
    {
        var home = Piece(1, "HomeBuildingPos20", 0);

        Assert.Equal(PutBackResult.AlreadyThere, FirstPlaces.MayPutBack(home, Left, new[] { home }, false));
        Assert.Equal(PutBackResult.NoFirstPlace, FirstPlaces.MayPutBack(home, null, new[] { home }, false));
    }

    [Fact]
    public void A_piece_standing_on_a_fixed_point_counts_as_there_by_where_it_stands()
    {
        var row = new FirstPlaceRow(30, Lamp, "Student_After_5", new Pose(2, 2.5, 2, 0, 0, 0));
        var close = new StandingPiece(1, Lamp, "FloorPlanPiece_x", new Pose(2.1, 2.6, 2, 0, 0, 0));
        var far = new StandingPiece(2, Lamp, "FloorPlanPiece_y", new Pose(2.5, 2.5, 2, 0, 0, 0));

        Assert.True(FirstPlaces.IsOn(close, row));
        Assert.False(FirstPlaces.IsOn(far, row));
    }

    [Fact]
    public void Busy_furniture_waits_instead_of_being_moved()
    {
        var spot = new Pose(1, 0, 1, 0, 90, 0);
        var busy = new PlacedFurniture(7, "HomeBuildingPos12", SlotTypes.Medium, true, false, spot, spot, IsBusy: true);
        var moved = new PlacedFurniture(8, "HomeBuildingPos13", SlotTypes.Medium, true, true, spot.Moved(0.5, 0, 0), spot, IsBusy: true);

        var fixes = FurnitureFixes.Plan(new List<PlacedFurniture> { busy, moved }, true);

        Assert.Equal(new[] { FixKind.Wait, FixKind.Wait }, fixes.Select(fix => fix.Kind));
    }
}
