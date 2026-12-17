using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// The spot editor: what a click, a button or a key does to the layout. A home's game spots are where the editor starts
/// from; it only ever writes to the layout, and never touches doors, windows or defenses.
/// </summary>
public class EditorTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));
    private static readonly GameSpot WallSpot = new("Map1_Wall_1", SlotTypes.Wall, Floors.Ground, 1, new Pose(5, 1.5, 0, 0, 180, 0));
    private static readonly GameSpot DoorSpot = new("Map1_Door_1", SlotTypes.Door, Floors.Ground, 0, new Pose(9, 0, 9, 0, 0, 0));
    private static readonly GameSpot UpstairsSpot = new("Map102_Small_1", SlotTypes.Small, Floors.Upstairs, 3, new Pose(0, 3, 0, 0, 0, 0));

    private readonly Editor _editor = new(new FloorLayout(Homes.WageSlave), new[] { SmallSpot, WallSpot, DoorSpot, UpstairsSpot });

    private FloorLayout Layout => _editor.Layout;

    [Fact]
    public void A_new_spot_goes_where_the_floor_is_clicked_and_faces_like_its_nearest_neighbor_of_that_type()
    {
        Assert.False(_editor.Add(SlotTypes.Small).IsChanged);

        var outcome = _editor.ClickFloor(2, 0, 1, Floors.Ground);

        Assert.Equal(Outcome.Changed(Texts.Keys.Added), outcome);
        Assert.Equal("FloorPlan_wage-slave_01", _editor.Selected);
        Assert.IsType<ClickMode.Picking>(_editor.Mode);

        var spot = Layout.Find("FloorPlan_wage-slave_01")!;

        Assert.True(spot.IsNew);
        Assert.Equal(SlotTypes.Small, spot.Type);
        Assert.Equal(1, spot.Room);
        Assert.Equal(new Pose(2, 0, 1, 0, 90, 0), spot.Pose);
    }

    [Fact]
    public void A_new_wall_spot_takes_the_height_of_the_nearest_wall_spot_on_that_floor()
    {
        _editor.Add(SlotTypes.Wall);
        _editor.ClickFloor(4, 0, 2, Floors.Ground);

        var spot = Layout.Find(_editor.Selected!)!;

        Assert.Equal(1.5, spot.Pose.Y);
        Assert.Equal(180, spot.Pose.Ry);
    }

    [Fact]
    public void A_new_wall_spot_on_a_floor_with_no_wall_spots_starts_above_the_clicked_floor()
    {
        _editor.Add(SlotTypes.Wall);
        _editor.ClickFloor(1, 3, 1, Floors.Upstairs);

        var spot = Layout.Find(_editor.Selected!)!;

        Assert.Equal(4.2, spot.Pose.Y, 6);
        Assert.Equal(3, spot.Room);
    }

    [Fact]
    public void A_click_off_the_home_floors_keeps_waiting_for_a_floor_click()
    {
        _editor.Add(SlotTypes.Small);

        var outcome = _editor.ClickFloor(2, 0, 1, 0);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.NotAFloor), outcome);
        Assert.Empty(Layout.Spots);
        Assert.IsType<ClickMode.Placing>(_editor.Mode);
    }

    [Fact]
    public void Doors_windows_defenses_and_extra_large_spots_can_be_neither_selected_nor_added()
    {
        Assert.Equal(Outcome.Unchanged(Texts.Keys.CannotEdit), _editor.ClickSpot(DoorSpot.Name));
        Assert.Null(_editor.Selected);

        foreach (var type in new[] { SlotTypes.Door, SlotTypes.Window, SlotTypes.Defense, SlotTypes.ExtraLarge })
        {
            Assert.Equal(Outcome.Unchanged(Texts.Keys.CannotEdit), _editor.Add(type));
            Assert.IsType<ClickMode.Picking>(_editor.Mode);
        }
    }

    [Fact]
    public void Moving_a_game_spot_keeps_its_name_and_turn_and_marks_it_changed()
    {
        _editor.ClickSpot(SmallSpot.Name);
        _editor.Move();

        Assert.Equal(Outcome.Changed(Texts.Keys.Moved), _editor.ClickFloor(3, 0, 3, Floors.Ground));

        var spot = Layout.Find(SmallSpot.Name)!;

        Assert.False(spot.IsNew);
        Assert.Equal(new Pose(3, 0, 3, 0, 90, 0), spot.Pose);
        Assert.Equal(0, Layout.NewCount);
        Assert.Equal(1, Layout.ChangedCount);
    }

    [Fact]
    public void A_nudge_moves_the_selected_spot_one_step_to_the_right_of_the_camera()
    {
        _editor.ClickSpot(SmallSpot.Name);
        _editor.ChangeStep(2);

        _editor.Nudge(NudgeDirection.Right, 0, 1);

        Assert.Equal(new Pose(1, 0, 0, 0, 90, 0), Layout.Find(SmallSpot.Name)!.Pose);
    }

    [Fact]
    public void Turning_uses_the_step_s_angle_and_stays_within_a_full_turn()
    {
        _editor.ClickSpot(SmallSpot.Name);
        _editor.ChangeStep(1);

        _editor.Turn(1);
        Assert.Equal(105, Layout.Find(SmallSpot.Name)!.Pose.Ry);

        _editor.ChangeStep(2);
        _editor.Turn(1);
        _editor.Turn(1);
        _editor.Turn(1);
        Assert.Equal(15, Layout.Find(SmallSpot.Name)!.Pose.Ry, 6);
    }

    [Fact]
    public void Only_small_medium_and_large_spots_change_size()
    {
        _editor.ClickSpot(SmallSpot.Name);
        Assert.Equal(Outcome.Changed(Texts.Keys.Resized), _editor.Resize(SlotTypes.Large));
        Assert.Equal(SlotTypes.Large, Layout.Find(SmallSpot.Name)!.Type);

        _editor.ClickSpot(WallSpot.Name);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnlySizes), _editor.Resize(SlotTypes.Small));
        Assert.Null(Layout.Find(WallSpot.Name));
    }

    [Fact]
    public void Delete_removes_a_new_spot_but_puts_a_changed_game_spot_back()
    {
        _editor.Add(SlotTypes.Medium);
        _editor.ClickFloor(1, 0, 1, Floors.Ground);
        Assert.Equal(Outcome.Changed(Texts.Keys.Deleted), _editor.Delete());
        Assert.Null(_editor.Selected);
        Assert.Empty(Layout.Spots);

        _editor.ClickSpot(SmallSpot.Name);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.NothingToReset), _editor.Delete());
        _editor.Nudge(NudgeDirection.Up, 0, 1);
        Assert.Equal(Outcome.Changed(Texts.Keys.Reset), _editor.Delete());
        Assert.Equal(SmallSpot.Name, _editor.Selected);
        Assert.Equal(SmallSpot.Pose, _editor.Current!.Pose);
        Assert.Empty(Layout.Spots);
    }

    [Fact]
    public void Undoing_an_add_takes_the_spot_away_and_clears_the_selection()
    {
        _editor.Add(SlotTypes.Bed);
        _editor.ClickFloor(1, 0, 1, Floors.Ground);

        Assert.Equal(Outcome.Changed(Texts.Keys.Undone), _editor.Undo());
        Assert.Empty(Layout.Spots);
        Assert.Null(_editor.Selected);
        Assert.Equal(Outcome.Unchanged(Texts.Keys.NothingToUndo), _editor.Undo());
    }

    [Fact]
    public void Edits_need_a_selected_spot()
    {
        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), _editor.Move());
        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), _editor.Nudge(NudgeDirection.Left, 0, 1));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), _editor.Turn(1));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), _editor.Resize(SlotTypes.Large));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.SelectFirst), _editor.Delete());
        Assert.Empty(Layout.Spots);
    }

    [Fact]
    public void A_spot_click_while_placing_asks_for_the_floor_instead()
    {
        _editor.Add(SlotTypes.Small);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.ClickTheFloor), _editor.ClickSpot(SmallSpot.Name));
        Assert.Null(_editor.Selected);
    }

    [Fact]
    public void Every_note_the_editor_leaves_has_words_in_both_languages()
    {
        var keys = typeof(Texts.Keys).GetFields().Select(field => (string)field.GetValue(null)!);

        foreach (var key in keys)
        {
            Assert.NotEqual("", Texts.Note(key, false));
            Assert.NotEqual("", Texts.Note(key, true));
        }
    }
}
