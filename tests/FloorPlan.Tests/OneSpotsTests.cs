using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A spot made for one piece lives exactly as long as it has a piece or one on its way. A save that loads without
/// Floor Plan finds no piece on one, and a save's spots are read only from names Floor Plan wrote.
/// </summary>
public class OneSpotsTests
{
    private static FreeSpot Wall(double x, int copy = 0) =>
        new(Homes.Student.Key, SlotTypes.Wall, Floors.Ground, Surface.Wall, new Pose(x, 1.5, 2, 0, 90, 0), copy);

    /// <summary>The spots that exist, standing in for the map's rows.</summary>
    private sealed class FakeHome
    {
        public HashSet<string> Spots { get; } = new();

        public string? Add(FreeSpot spot)
        {
            var name = FreeSpotName.NewName(spot, Spots.Contains);

            if (name != null) Spots.Add(name);

            return name;
        }

        public bool Remove(string name) => Spots.Remove(name);
    }

    [Fact]
    public void A_refused_install_removes_its_spot()
    {
        var home = new FakeHome();

        var (result, name) = FreePlacing.Place(Wall(1), home.Add, _ => false, home.Remove);

        Assert.Equal(PlaceResult.Refused, result);
        Assert.Null(name);
        Assert.Empty(home.Spots);
    }

    [Fact]
    public void An_install_the_game_takes_keeps_its_spot()
    {
        var home = new FakeHome();

        var (result, name) = FreePlacing.Place(Wall(1), home.Add, _ => true, home.Remove);

        Assert.Equal(PlaceResult.Placed, result);
        Assert.Equal(new[] { name }, home.Spots);
    }

    [Fact]
    public void A_spot_that_could_not_be_made_is_no_placing()
    {
        var (result, _) = FreePlacing.Place(Wall(1), _ => null, _ => true, _ => true);

        Assert.Equal(PlaceResult.NoSpot, result);
    }

    [Fact]
    public void A_spot_is_removed_when_its_piece_leaves_but_not_while_something_is_on_its_way()
    {
        var home = new FakeHome();
        var left = new LeftSpots();
        var empty = home.Add(Wall(1))!;
        var aimed = home.Add(Wall(2))!;
        var refilled = home.Add(Wall(3))!;
        var aimedAt = new HashSet<string> { aimed };
        var standing = new Dictionary<string, long> { [refilled] = 9 };

        left.Left(empty, 5);
        left.Left(aimed, 6);
        left.Left(refilled, 7);

        var removed = left.Settle((name, leaver) => standing.TryGetValue(name, out var id) && id != leaver, aimedAt.Contains, home.Remove);

        Assert.Equal(new[] { empty }, removed);
        Assert.Equal(new[] { aimed, refilled }.OrderBy(name => name), home.Spots.OrderBy(name => name));
        Assert.True(left.Contains(aimed));
        Assert.False(left.Contains(refilled));

        aimedAt.Clear();

        Assert.Equal(new[] { aimed }, left.Settle((_, _) => false, aimedAt.Contains, home.Remove));
        Assert.Equal(new[] { refilled }, home.Spots);
    }

    [Fact]
    public void The_piece_that_left_does_not_keep_its_old_spot()
    {
        var home = new FakeHome();
        var left = new LeftSpots();
        var name = home.Add(Wall(1))!;

        left.Left(name, 5);

        // During a move the game may still list the piece on its old spot.
        left.Settle((_, leaver) => leaver != 5, _ => false, home.Remove);

        Assert.Empty(home.Spots);
    }

    [Fact]
    public void Only_spots_made_for_one_piece_are_ever_removed()
    {
        var left = new LeftSpots();

        Assert.False(left.Left("HomeBuildingPos12", 5));
        Assert.False(left.Left(null, 5));
        Assert.Equal(0, left.Count);
    }

    [Fact]
    public void Uninstall_prep_leaves_no_piece_on_a_spot_made_for_one_piece()
    {
        var home = new Dictionary<long, string>
        {
            [1] = FreeSpotName.Write(Wall(1)),
            [2] = FreeSpotName.Write(Wall(2)),
            [3] = FreeSpotName.Write(Wall(3)),
            [4] = "HomeBuildingPos12",
        };
        var firstPlaceTaken = new HashSet<long> { 2 };
        var packed = new List<long>();
        var pieces = home.Select(entry => new StandingPiece(entry.Key, 916, entry.Value, null)).ToList();

        var stuck = UninstallExits.Run(
            pieces,
            piece =>
            {
                if (firstPlaceTaken.Contains(piece.Id)) return false;

                home[piece.Id] = "Student_After_5";

                return true;
            },
            piece =>
            {
                home.Remove(piece.Id);
                packed.Add(piece.Id);

                return true;
            });

        Assert.Empty(stuck);
        Assert.DoesNotContain(home.Values, name => FreeSpotName.IsFree(name));
        Assert.Equal(new long[] { 2 }, packed);
        Assert.Equal("HomeBuildingPos12", home[4]);
    }

    [Fact]
    public void Uninstall_prep_names_a_piece_it_could_neither_send_back_nor_pack_up()
    {
        var piece = new StandingPiece(1, 916, FreeSpotName.Write(Wall(1)), null);

        var stuck = UninstallExits.Run(new[] { piece }, _ => false, _ => false);

        Assert.Equal(new[] { piece }, stuck);
    }

    [Fact]
    public void A_save_gives_back_only_the_names_Floor_Plan_wrote()
    {
        var ours = FreeSpotName.Write(Wall(1));
        var second = FreeSpotName.Write(Wall(2, copy: 1));
        var names = new List<string?>
        {
            ours,
            ours,
            second,
            null,
            "",
            "HomeBuildingPos12",
            "Student_After_5",
            "FloorPlan_student_03",
            "OtherModPos1",
            ours.Replace("_150_", "_0150_"),
            ours + "_extra",
            ours.ToLowerInvariant(),
            " " + ours,
        };

        var spots = SaveSpots.From(names);

        Assert.Equal(new[] { FreeSpotName.Read(ours), FreeSpotName.Read(second) }, spots);
    }
}
