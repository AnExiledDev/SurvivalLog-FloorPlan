using System;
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

    private static List<string> Sweep(EmptySpots empty, FakeHome home, double now, IEnumerable<string>? used = null, SpotAims? aims = null) =>
        empty.Sweep(home.Spots.ToList(), now, (used ?? Enumerable.Empty<string>()).Contains, (aims ?? Nothing).Has, home.Remove);

    private static readonly SpotAims Nothing = new(false, null, null, Array.Empty<string>());

    [Fact]
    public void A_spot_goes_away_when_its_piece_is_gone_and_stays_while_one_is_there_or_on_its_way()
    {
        var home = new FakeHome();
        var empty = new EmptySpots();
        var left = home.Add(Wall(1))!;
        var aimed = home.Add(Wall(2))!;
        var used = home.Add(Wall(3))!;
        var aims = new SpotAims(false, null, null, new[] { aimed });

        Assert.Empty(Sweep(empty, home, 0, new[] { used }, aims));
        Assert.Equal(new[] { left }, Sweep(empty, home, EmptySpots.Wait, new[] { used }, aims));
        Assert.Equal(new[] { aimed, used }.OrderBy(name => name), home.Spots.OrderBy(name => name));
        Assert.Null(empty.NextLook);
    }

    [Fact]
    public void A_spot_for_an_install_that_was_called_off_goes_away()
    {
        var home = new FakeHome();
        var empty = new EmptySpots();
        var name = home.Add(Wall(1))!;

        // While the player picks, the picked name is all the game has. After Cancel it still has the name.
        var choosing = new SpotAims(true, name, null, Array.Empty<string>());
        var calledOff = choosing with { IsChoosing = false };

        Sweep(empty, home, 0, aims: choosing);
        Assert.Empty(Sweep(empty, home, 10, aims: choosing));

        Sweep(empty, home, 11, aims: calledOff);
        Assert.Equal(new[] { name }, Sweep(empty, home, 11 + EmptySpots.Wait, aims: calledOff));
    }

    [Fact]
    public void A_spot_empty_only_for_a_moment_stays()
    {
        var home = new FakeHome();
        var empty = new EmptySpots();
        var name = home.Add(Wall(1))!;

        Sweep(empty, home, 0);
        Assert.Equal(EmptySpots.Wait, empty.NextLook);
        Sweep(empty, home, 0.5, new[] { name });

        // Empty again later: the wait starts over.
        Assert.Empty(Sweep(empty, home, 5));
        Assert.Equal(new[] { name }, home.Spots);
    }

    [Fact]
    public void Only_spots_made_for_one_piece_are_ever_removed()
    {
        var empty = new EmptySpots();
        var names = new[] { "HomeBuildingPos12" };

        empty.Sweep(names, 0, _ => false, _ => false, _ => true);

        Assert.Empty(empty.Sweep(names, 100, _ => false, _ => false, _ => true));
        Assert.Null(empty.NextLook);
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
