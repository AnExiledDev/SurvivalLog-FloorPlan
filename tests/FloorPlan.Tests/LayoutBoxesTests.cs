using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>The Layout screen's own list of boxes, while spots are added and changed with the screen open.</summary>
public class LayoutBoxesTests
{
    /// <summary>The game's list. Like the game, its filter fails on a destroyed box.</summary>
    private sealed class Screen : IShownBoxes
    {
        public HashSet<string> Listed { get; } = new() { "Veterans2FPos01" };
        public HashSet<string> Alive { get; } = new() { "Veterans2FPos01" };
        public bool IsOpen { get; set; } = true;
        public List<int> Filtered { get; } = new();
        public string? FailsOn { get; set; }

        public void Leave(string name) => Listed.Remove(name);

        public void Join(string name)
        {
            if (name == FailsOn) throw new InvalidOperationException(name);
            if (IsOpen) Listed.Add(name);
        }

        public void Filter()
        {
            if (!IsOpen) return;

            foreach (var name in Listed)
            {
                if (!Alive.Contains(name)) throw new NullReferenceException(name);
            }

            Filtered.Add(Listed.Count);
        }
    }

    /// <summary>What an edit does: the old boxes go, and a box is made for every new spot in the layout.</summary>
    private static void Edit(LayoutBoxes boxes, Screen screen, params string[] spots)
    {
        boxes.LeaveAll();
        screen.Alive.RemoveWhere(LiveRows.IsOurs);
        screen.Alive.UnionWith(spots);
        boxes.JoinAll(spots);
    }

    [Fact]
    public void The_floor_can_be_changed_after_a_new_spot_is_deleted()
    {
        var screen = new Screen();
        var boxes = new LayoutBoxes(screen);

        Edit(boxes, screen, "FloorPlan_veteran_01", "FloorPlan_veteran_02");
        Edit(boxes, screen, "FloorPlan_veteran_02");
        screen.Filter();

        Assert.Equal(new[] { "FloorPlan_veteran_02", "Veterans2FPos01" }, screen.Listed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_floor_can_be_changed_after_the_last_new_spot_is_deleted()
    {
        var screen = new Screen();
        var boxes = new LayoutBoxes(screen);

        Edit(boxes, screen, "FloorPlan_veteran_01");
        Edit(boxes, screen);
        screen.Filter();

        Assert.Equal(new[] { "Veterans2FPos01" }, screen.Listed);
    }

    [Fact]
    public void A_box_listed_when_the_screen_opened_leaves_too()
    {
        var screen = new Screen { IsOpen = false };
        var boxes = new LayoutBoxes(screen);

        Edit(boxes, screen, "FloorPlan_veteran_01");
        Assert.DoesNotContain("FloorPlan_veteran_01", screen.Listed);

        // The game lists every box in the home when the screen opens.
        screen.IsOpen = true;
        screen.Listed.Add("FloorPlan_veteran_01");
        Edit(boxes, screen);
        screen.Filter();

        Assert.Equal(new[] { "Veterans2FPos01" }, screen.Listed);
    }

    [Fact]
    public void The_filters_run_once_with_every_new_box_on_the_list()
    {
        var screen = new Screen();

        Edit(new LayoutBoxes(screen), screen, "FloorPlan_veteran_01", "FloorPlan_veteran_02", "FloorPlan_veteran_03");

        Assert.Equal(new[] { 4 }, screen.Filtered);
    }

    [Fact]
    public void A_default_spot_moved_to_another_floor_is_filtered_even_with_no_new_spots()
    {
        var screen = new Screen();

        Edit(new LayoutBoxes(screen), screen);

        Assert.Equal(new[] { 1 }, screen.Filtered);
    }

    [Fact]
    public void Every_new_box_leaves_the_list_even_when_adding_one_failed()
    {
        var screen = new Screen { FailsOn = "FloorPlan_veteran_01" };
        var boxes = new LayoutBoxes(screen);

        Assert.Throws<InvalidOperationException>(() => Edit(boxes, screen, "FloorPlan_veteran_01", "FloorPlan_veteran_02"));

        // The game lists every box in the home when the screen opens.
        screen.Listed.UnionWith(screen.Alive);
        Edit(boxes, screen);

        Assert.Equal(new[] { "Veterans2FPos01" }, screen.Listed);
    }
}

/// <summary>Which spot boxes count when the game has more than one home in memory.</summary>
public class HomeMarkersTests
{
    [Fact]
    public void Boxes_from_a_home_the_game_put_away_are_looked_up_again()
    {
        Assert.True(HomeMarkers.IsStale(found: 10, inUse: 20, isSameMap: true));
    }

    [Fact]
    public void Boxes_of_the_home_on_screen_are_kept()
    {
        Assert.False(HomeMarkers.IsStale(found: 10, inUse: 10, isSameMap: true));
    }

    [Fact]
    public void Boxes_are_looked_up_for_a_new_map_and_when_there_are_none()
    {
        Assert.True(HomeMarkers.IsStale(found: 10, inUse: 10, isSameMap: false));
        Assert.True(HomeMarkers.IsStale(found: 0, inUse: 0, isSameMap: true));
    }

    [Fact]
    public void Boxes_are_kept_when_the_game_does_not_say_which_home_is_on_screen()
    {
        Assert.False(HomeMarkers.IsStale(found: 10, inUse: 0, isSameMap: true));
    }

    private static readonly EditedSpot Moved = new("Veterans2FPos01", false, SlotTypes.Small, Floors.Upstairs, 3, new Pose(1, 2, 3, 0, 0, 0));

    [Fact]
    public void A_box_that_came_after_the_rest_of_the_home_is_read()
    {
        Assert.True(HomeMarkers.IsUnread(Moved, isRead: _ => false, isInHome: _ => true));
        Assert.False(HomeMarkers.IsUnread(Moved, isRead: _ => true, isInHome: _ => true));
    }

    [Fact]
    public void A_spot_the_home_has_no_box_for_does_not_ask_for_the_boxes_again()
    {
        Assert.False(HomeMarkers.IsUnread(Moved, isRead: _ => false, isInHome: _ => false));
    }

    [Fact]
    public void New_spots_and_spots_that_cannot_be_changed_do_not_ask_for_the_boxes_again()
    {
        Assert.False(HomeMarkers.IsUnread(Moved with { IsNew = true }, isRead: _ => false, isInHome: _ => true));
        Assert.False(HomeMarkers.IsUnread(Moved with { Type = SlotTypes.Door }, isRead: _ => false, isInHome: _ => true));
    }

    [Fact]
    public void A_changed_spot_that_stays_put_has_a_reason()
    {
        var upstairs = new SlotRow(2001, "Veterans2FPos01", SlotTypes.Small, Floors.Upstairs, 3);

        Assert.Null(HomeMarkers.WhyNotMoved(hasMarker: true, upstairs));
        Assert.Contains("no box", HomeMarkers.WhyNotMoved(hasMarker: false, upstairs));
        Assert.Contains("table", HomeMarkers.WhyNotMoved(hasMarker: true, null));
        Assert.Contains("type", HomeMarkers.WhyNotMoved(hasMarker: true, upstairs with { Type = SlotTypes.Door }));
    }
}
