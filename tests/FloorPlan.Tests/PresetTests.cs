using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Presets: a home's layout saved under a name, loaded back later as one undo step. A name becomes a Windows file name,
/// so it must be one, and capitals don't make two presets different. A preset can come from a game where more spots
/// were open, so loading it never puts a spot on top of one that is locked now.
/// </summary>
public class PresetTests
{
    private static readonly GameSpot Open = new("Open_1", SlotTypes.Medium, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
    private static readonly GameSpot Locked = new("Locked_1", SlotTypes.Medium, Floors.Ground, 1, new Pose(5, 0, 0, 0, 0, 0));

    private static Editor NewEditor() => new(new FloorLayout(Homes.WageSlave), new[] { Open, Locked }, null, name => name == Locked.Name);

    private static EditedSpot NewSpotAt(string name, double x) => new(name, true, SlotTypes.Small, Floors.Ground, 1, new Pose(x, 0, 2, 0, 0, 0));

    [Theory]
    [InlineData("Kitchen", "Kitchen")]
    [InlineData("  Big bedroom  ", "Big bedroom")]
    [InlineData("仓库布局", "仓库布局")]
    public void A_name_that_works_as_a_file_name_is_kept_trimmed(string typed, string name) => Assert.Equal(name, Presets.Clean(typed));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    [InlineData("a|b")]
    [InlineData("what?")]
    [InlineData("ends with a dot.")]
    [InlineData("con")]
    [InlineData("12345678901234567890123456789012345678901")]
    public void A_name_that_cannot_be_a_file_name_is_refused(string typed) => Assert.Null(Presets.Clean(typed));

    [Fact]
    public void A_new_preset_may_not_take_a_name_already_used_with_other_capitals()
    {
        Assert.Equal((null, Texts.Keys.PresetNameTaken), Presets.CheckNew("kitchen", new[] { "Kitchen" }));
        Assert.Equal((null, Texts.Keys.PresetNameBad), Presets.CheckNew("a:b", new[] { "Kitchen" }));
        Assert.Equal(("Bedroom", Texts.Keys.PresetCreated), Presets.CheckNew(" Bedroom ", new[] { "Kitchen" }));
        Assert.Equal("Kitchen", Presets.Find(new[] { "Kitchen" }, "KITCHEN"));
    }

    [Fact]
    public void Loading_a_preset_makes_the_layout_its_spots_and_undo_brings_the_old_layout_back()
    {
        var editor = NewEditor();
        var moved = new EditedSpot(Open.Name, false, Open.Type, Open.Map, Open.Room, new Pose(1, 0, 1, 0, 90, 0));

        editor.Add(SlotTypes.Small);
        editor.ClickFloor(0, 0, 3, Floors.Ground);

        var before = editor.Layout.Spots.ToList();

        Assert.Equal(Outcome.Changed(Texts.Keys.PresetLoaded), editor.LoadPreset(new[] { moved, NewSpotAt("FloorPlan_wage-slave_07", -2) }));
        Assert.Equal(new[] { moved, NewSpotAt("FloorPlan_wage-slave_07", -2) }, editor.Layout.Spots);
        Assert.Null(editor.Selected);

        editor.Undo();

        Assert.Equal(before, editor.Layout.Spots);
    }

    [Fact]
    public void A_preset_spot_that_would_sit_on_a_spot_locked_now_is_left_out_and_the_note_says_so()
    {
        var editor = NewEditor();
        var onLocked = NewSpotAt("FloorPlan_wage-slave_01", 5) with { Pose = new Pose(5.1, 0, 0, 0, 0, 0) };
        var clear = NewSpotAt("FloorPlan_wage-slave_02", -3);

        Assert.Equal(Outcome.Changed(Texts.Keys.PresetLoadedSome), editor.LoadPreset(new[] { onLocked, clear }));
        Assert.Equal(new[] { clear }, editor.Layout.Spots);
    }

    [Fact]
    public void A_locked_spot_the_preset_moved_is_checked_where_the_preset_puts_it()
    {
        var editor = NewEditor();
        var lockedMovedAway = new EditedSpot(Locked.Name, false, Locked.Type, Locked.Map, Locked.Room, new Pose(20, 0, 0, 0, 0, 0));
        var whereLockedWas = NewSpotAt("FloorPlan_wage-slave_01", 5) with { Pose = new Pose(5, 0, 0, 0, 0, 0) };

        Assert.Equal(Outcome.Changed(Texts.Keys.PresetLoaded), editor.LoadPreset(new[] { lockedMovedAway, whereLockedWas }));
        Assert.Equal(2, editor.Layout.Spots.Count);
    }

    [Fact]
    public void A_changed_game_spot_this_home_does_not_have_is_left_out()
    {
        var editor = NewEditor();
        var stranger = new EditedSpot("Map9_Small_9", false, SlotTypes.Small, Floors.Ground, 1, new Pose(-5, 0, -5, 0, 0, 0));

        Assert.Equal(Outcome.Changed(Texts.Keys.PresetLoadedSome), editor.LoadPreset(new[] { stranger }));
        Assert.Empty(editor.Layout.Spots);
    }

    [Fact]
    public void A_preset_saved_from_a_layout_loads_back_the_same_spots()
    {
        var saved = NewEditor();

        saved.Add(SlotTypes.Small);
        saved.ClickFloor(-1.25, 0, 2.5, Floors.Ground);

        var loaded = NewEditor();
        var read = LayoutFile.Read(LayoutFile.Write(saved.Layout));

        Assert.Null(read.Error);
        loaded.LoadPreset(read.Spots);
        Assert.Equal(saved.Layout.Spots, loaded.Layout.Spots);
    }

    [Fact]
    public void Preset_names_travel_encoded_so_a_bar_in_one_cannot_split_the_message()
    {
        Assert.Equal(new PageCommand.PresetPick("a|b c"), PageCommand.Parse(PageCommand.Prefix + "presetpick|a%7Cb%20c"));
        Assert.Equal(new PageCommand.PresetNew("仓库"), PageCommand.Parse(PageCommand.Prefix + "presetnew|" + System.Uri.EscapeDataString("仓库")));
        Assert.IsType<PageCommand.PresetLoad>(PageCommand.Parse(PageCommand.Prefix + "presetload"));
        Assert.IsType<PageCommand.PresetUpdate>(PageCommand.Parse(PageCommand.Prefix + "presetupdate"));
    }
}
