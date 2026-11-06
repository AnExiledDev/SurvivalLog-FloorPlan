using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>Every furniture spot shows while the editor is open, the locked ones the game hides included.</summary>
public class HiddenSpotsTests
{
    private static GameSpot Spot(string name, int type = SlotTypes.Medium) => new(name, type, Floors.Upstairs, 1, new Pose(1, 2, 3, 0, 90, 0));

    [Fact]
    public void A_locked_spot_the_game_hides_gets_a_box_of_its_own_at_the_game_s_place()
    {
        var locked = Spot("HomesecondfloorPos41");

        var drawn = HiddenSpots.ToDraw(new[] { Spot("HomesecondfloorPos01"), locked }, new HashSet<string>(), name => name != locked.Name);

        Assert.Equal(new[] { EditedSpot.From(locked) }, drawn);
    }

    [Fact]
    public void Spots_the_game_already_shows_get_no_second_box()
    {
        var drawn = HiddenSpots.ToDraw(new[] { Spot("A"), Spot("B") }, new HashSet<string>(), _ => true);

        Assert.Empty(drawn);
    }

    [Fact]
    public void A_locked_spot_the_editor_already_draws_is_not_drawn_twice()
    {
        var drawn = HiddenSpots.ToDraw(new[] { Spot("Moved"), Spot("Locked") }, new HashSet<string> { "Moved" }, _ => false);

        Assert.Equal(new[] { "Locked" }, drawn.Select(spot => spot.Name));
    }

    [Fact]
    public void Every_furniture_type_is_revealed_but_doors_windows_defenses_and_sub_slots_are_not()
    {
        var spots = new[]
        {
            Spot("Small", SlotTypes.Small), Spot("Medium", SlotTypes.Medium), Spot("Large", SlotTypes.Large), Spot("Wall", SlotTypes.Wall),
            Spot("Center", SlotTypes.Center), Spot("Tabletop", SlotTypes.Tabletop), Spot("Bed", SlotTypes.Bed),
            Spot("Door", SlotTypes.Door), Spot("Window", SlotTypes.Window), Spot("Defense", SlotTypes.Defense), Spot("Table/Top", SlotTypes.Tabletop),
        };

        var drawn = HiddenSpots.ToDraw(spots, new HashSet<string>(), _ => false);

        Assert.Equal(new[] { "Small", "Medium", "Large", "Wall", "Center", "Tabletop", "Bed" }, drawn.Select(spot => spot.Name));
    }
}
