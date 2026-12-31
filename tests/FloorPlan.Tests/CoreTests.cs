using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>The homes, their layouts and the layout files they are saved in.</summary>
public class LayoutTests
{
    [Fact]
    public void Each_of_the_four_characters_with_a_house_has_their_own_home_and_layout_file()
    {
        Assert.Equal(Homes.WageSlave, Homes.Find(1));
        Assert.Equal(Homes.Student, Homes.Find(2));
        Assert.Equal(Homes.WarehouseManager, Homes.Find(3));
        Assert.Equal(Homes.Veteran, Homes.Find(4));
        Assert.Equal(Homes.All.Length, Homes.All.Select(home => home.FileName).Distinct().Count());
        Assert.Equal(Homes.All.Length, Homes.All.Select(home => home.Id).Distinct().Count());
        Assert.Equal(Homes.All.Length, Homes.All.Select(home => home.RowBlock).Distinct().Count());
    }

    [Fact]
    public void The_lighthouse_is_a_home_of_its_own_whoever_lives_there()
    {
        Assert.Equal(Homes.Lighthouse, Homes.Find(101));
        Assert.Equal("lighthouse.json", Homes.Lighthouse.FileName);
        Assert.Equal("Lighthouse", Homes.Lighthouse.Name(false));
        Assert.Equal("灯塔", Homes.Lighthouse.Name(true));
    }

    [Fact]
    public void The_cat_has_no_home_so_Floor_Plan_leaves_it_alone()
    {
        // The cat (PlayerSelect 5, scene CatHome_Small01) has no rows in the MapSlot table.
        Assert.Null(Homes.Find(5));
        Assert.Null(Homes.Find(0));
    }

    [Fact]
    public void The_Veteran_s_home_has_its_own_layout_file_and_name()
    {
        Assert.Equal("veteran.json", Homes.Veteran.FileName);
        Assert.Equal("Veteran's home", Homes.Veteran.Name(false));
        Assert.Equal("退伍军人的家", Homes.Veteran.Name(true));
    }

    [Fact]
    public void New_spot_names_carry_the_home_so_the_three_homes_never_share_one()
    {
        var wage = new FloorLayout(Homes.WageSlave);
        var student = new FloorLayout(Homes.Student);

        Assert.Equal("FloorPlan_wage-slave_01", wage.Add(SlotTypes.Small, Floors.Ground, 1, default));
        Assert.Equal("FloorPlan_wage-slave_02", wage.Add(SlotTypes.Small, Floors.Ground, 1, default));
        Assert.Equal("FloorPlan_student_01", student.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Fact]
    public void A_deleted_spot_s_name_is_not_given_to_the_next_one()
    {
        // Another save of the character can still have furniture on the deleted spot.
        var layout = new FloorLayout(Homes.Student);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Remove("FloorPlan_student_02");

        Assert.Equal("FloorPlan_student_03", layout.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Fact]
    public void An_undone_add_does_not_give_its_name_back()
    {
        var layout = new FloorLayout(Homes.Student);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Undo();

        Assert.Equal("FloorPlan_student_02", layout.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Fact]
    public void Redo_puts_back_what_undo_took_away()
    {
        var layout = new FloorLayout(Homes.Student);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, new Pose(1, 0, 2, 0, 0, 0));
        layout.Put(layout.Find("FloorPlan_student_01")! with { Pose = new Pose(3, 0, 2, 0, 90, 0) });

        Assert.False(layout.CanRedo);
        Assert.True(layout.Undo());
        Assert.True(layout.CanRedo);
        Assert.Equal(new Pose(1, 0, 2, 0, 0, 0), layout.Find("FloorPlan_student_01")!.Pose);
        Assert.True(layout.Undo());
        Assert.Empty(layout.Spots);

        Assert.True(layout.Redo());
        Assert.True(layout.Redo());
        Assert.Equal(new Pose(3, 0, 2, 0, 90, 0), layout.Find("FloorPlan_student_01")!.Pose);
        Assert.False(layout.Redo());
        Assert.True(layout.CanUndo);
    }

    [Fact]
    public void A_new_change_after_an_undo_clears_redo()
    {
        var layout = new FloorLayout(Homes.Student);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Undo();
        layout.Add(SlotTypes.Medium, Floors.Ground, 1, default);

        Assert.False(layout.CanRedo);
        Assert.False(layout.Redo());
        Assert.Equal(SlotTypes.Medium, Assert.Single(layout.Spots).Type);
    }

    [Fact]
    public void The_highest_number_survives_the_file()
    {
        var layout = new FloorLayout(Homes.Student);

        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Add(SlotTypes.Small, Floors.Ground, 1, default);
        layout.Remove("FloorPlan_student_02");

        var read = LayoutFile.Read(LayoutFile.Write(layout));
        var again = new FloorLayout(Homes.Student, read.Spots, read.HighestNumber);

        Assert.Equal("FloorPlan_student_03", again.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Fact]
    public void A_file_from_before_the_highest_number_was_kept_goes_on_after_its_spots()
    {
        var spots = new[] { new EditedSpot("FloorPlan_student_07", true, SlotTypes.Small, Floors.Ground, 1, default) };
        var layout = new FloorLayout(Homes.Student, spots);

        Assert.Equal("FloorPlan_student_08", layout.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Fact]
    public void Past_the_last_number_a_free_lower_one_is_used_and_a_full_home_takes_no_more()
    {
        var layout = new FloorLayout(Homes.Student, null, FloorLayout.MaxNumber);

        Assert.Equal("FloorPlan_student_01", layout.Add(SlotTypes.Small, Floors.Ground, 1, default));

        var full = new List<EditedSpot>();

        for (var number = 1; number <= FloorLayout.MaxNumber; number++) full.Add(new EditedSpot(layout.NameOf(number), true, SlotTypes.Small, Floors.Ground, 1, default));

        var crowded = new FloorLayout(Homes.Student, full, FloorLayout.MaxNumber);

        Assert.Null(crowded.Add(SlotTypes.Small, Floors.Ground, 1, default));
        Assert.False(crowded.CanUndo);
    }

    [Fact]
    public void Every_number_a_layout_hands_out_gets_a_row_in_the_game()
    {
        var layout = new FloorLayout(Homes.Student);

        Assert.NotNull(LiveRows.IdOf(Homes.Student, layout.NameOf(FloorLayout.MaxNumber)));
        Assert.NotNull(LiveRows.IdOf(Homes.Student, layout.NameOf(1)));
    }

    [Fact]
    public void Undo_keeps_at_most_its_limit_of_steps()
    {
        var layout = new FloorLayout(Homes.Student);

        for (var i = 0; i < FloorLayout.MaxUndo + 5; i++) layout.Add(SlotTypes.Small, Floors.Ground, 1, default);

        var undone = 0;

        while (layout.Undo()) undone++;

        Assert.Equal(FloorLayout.MaxUndo, undone);
        Assert.Equal(5, layout.Spots.Count);
    }

    [Fact]
    public void A_layout_file_reads_back_as_it_was_written()
    {
        var layout = new FloorLayout(Homes.WarehouseManager);

        layout.Add(SlotTypes.Bed, Floors.Upstairs, 2, new Pose(1.23456, 3, -4.5, 0, 271.257, 0));
        layout.Put(new EditedSpot("Map1_Small_1", false, SlotTypes.Large, Floors.Basement, 4, new Pose(1, 2, 3, 0, 90, 0)));

        var read = LayoutFile.Read(LayoutFile.Write(layout));

        Assert.Null(read.Error);
        Assert.Equal(0, read.Skipped);
        Assert.Equal(new[]
        {
            new EditedSpot("FloorPlan_warehouse-manager_01", true, SlotTypes.Bed, Floors.Upstairs, 2, new Pose(1.2346, 3, -4.5, 0, 271.26, 0)),
            new EditedSpot("Map1_Small_1", false, SlotTypes.Large, Floors.Basement, 4, new Pose(1, 2, 3, 0, 90, 0)),
        }, read.Spots);
        Assert.Contains("\"home\": \"warehouse-manager\"", LayoutFile.Write(layout));
    }

    [Fact]
    public void Entries_that_cannot_be_used_are_left_out_and_counted()
    {
        const string text = """
        {"format": 1, "spots": [
          {"name": "ok", "type": 1, "map": 1, "room": 1, "position": [0, 0, 0], "rotation": [0, 0, 0]},
          {"name": "door", "type": 8, "map": 1, "room": 1, "position": [0, 0, 0], "rotation": [0, 0, 0]},
          {"name": "yard", "type": 1, "map": 5, "room": 1, "position": [0, 0, 0], "rotation": [0, 0, 0]},
          {"name": "short", "type": 1, "map": 1, "room": 1, "position": [0, 0], "rotation": [0, 0, 0]},
          {"name": "renamed", "original": "other", "type": 1, "map": 1, "room": 1, "position": [0, 0, 0], "rotation": [0, 0, 0]},
          {"name": "ok", "type": 2, "map": 1, "room": 1, "position": [0, 0, 0], "rotation": [0, 0, 0]},
          "not a spot"
        ]}
        """;

        var read = LayoutFile.Read(text);

        Assert.Null(read.Error);
        Assert.Equal("ok", Assert.Single(read.Spots).Name);
        Assert.Equal(SlotTypes.Small, read.Spots[0].Type);
        Assert.Equal(6, read.Skipped);
    }

    [Theory]
    [InlineData("{", "not valid JSON")]
    [InlineData("[]", "not a layout file")]
    [InlineData("{\"format\": 2, \"spots\": []}", "unknown format")]
    public void A_file_that_cannot_be_read_says_why(string text, string error)
    {
        var read = LayoutFile.Read(text);

        Assert.StartsWith(error, read.Error);
        Assert.Empty(read.Spots);
    }

    [Theory]
    [InlineData("{\"format\": 2, \"spots\": []}", 2)]
    [InlineData("{\"format\": 0, \"spots\": []}", 0)]
    [InlineData("{\"spots\": []}", null)]
    public void A_file_in_a_format_this_version_does_not_know_is_reported_as_such_and_not_as_an_empty_layout(string text, int? format)
    {
        var read = LayoutFile.Read(text);

        Assert.True(read.IsUnknownFormat);
        Assert.Equal(format, read.FileFormat);
        Assert.NotNull(read.Error);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"format\": 1, \"spots\": []}")]
    public void A_broken_file_or_one_this_version_wrote_is_not_an_unknown_format(string text)
    {
        Assert.False(LayoutFile.Read(text).IsUnknownFormat);
    }

    [Fact]
    public void A_changed_spot_in_the_lamp_room_is_kept_in_the_file()
    {
        var layout = new FloorLayout(Homes.Lighthouse);
        var spot = new EditedSpot("BeaconIsland3FPos01", false, SlotTypes.Medium, Floors.LampRoom, 1, new Pose(1, 26, 20, 0, 90, 0));

        layout.Put(spot);

        var read = LayoutFile.Read(LayoutFile.Write(layout));

        Assert.Equal(new[] { spot }, read.Spots.ToArray());
        Assert.Equal(0, read.Skipped);
        Assert.Equal("3F", Floors.Label(Floors.LampRoom));
    }

    [Fact]
    public void The_home_s_floors_are_known_by_their_ground_colliders()
    {
        Assert.Equal(Floors.Ground, Floors.OfGroundBox("GroudBox_F1"));
        Assert.Equal(Floors.Basement, Floors.OfGroundBox("GroudBox_B1"));
        Assert.Equal(Floors.Upstairs, Floors.OfGroundBox("GroudBox_F2"));
        Assert.Equal(Floors.LampRoom, Floors.OfGroundBox("GroudBox_F3"));
        Assert.Equal(0, Floors.OfGroundBox("Terrain"));
        Assert.Equal(0, Floors.OfGroundBox(null));
    }

    [Fact]
    public void Angles_stay_within_a_full_turn()
    {
        Assert.Equal(350, Pose.Angle(-10));
        Assert.Equal(0, Pose.Angle(359.99999));
        Assert.Equal(10, Pose.Angle(730));
    }
}

/// <summary>What the panel may ask for, and what it sends that is ignored.</summary>
public class PageCommandTests
{
    [Theory]
    [InlineData("toggle")]
    [InlineData("move")]
    [InlineData("cancel")]
    [InlineData("delete")]
    [InlineData("undo")]
    [InlineData("redo")]
    [InlineData("putback")]
    [InlineData("deselect")]
    public void Plain_verbs_parse(string verb)
    {
        Assert.IsNotType<PageCommand.Unknown>(PageCommand.Parse(PageCommand.Prefix + verb));
    }

    [Fact]
    public void Verbs_with_an_argument_parse_it()
    {
        Assert.Equal(new PageCommand.Add(SlotTypes.Bed), PageCommand.Parse("slmod|floorplan|add|7"));
        Assert.Equal(new PageCommand.Step(2), PageCommand.Parse("slmod|floorplan|step|2"));
        Assert.Equal(new PageCommand.Nudge(NudgeDirection.Back), PageCommand.Parse("slmod|floorplan|nudge|back"));
        Assert.Equal(new PageCommand.Turn(-1), PageCommand.Parse("slmod|floorplan|turn|-1"));
        Assert.Equal(new PageCommand.Size(SlotTypes.Large), PageCommand.Parse("slmod|floorplan|size|3"));
    }

    [Theory]
    [InlineData("slmod|floorplan|add|8")]
    [InlineData("slmod|floorplan|add|10")]
    [InlineData("slmod|floorplan|add|-1")]
    [InlineData("slmod|floorplan|step|3")]
    [InlineData("slmod|floorplan|nudge|sideways")]
    [InlineData("slmod|floorplan|turn|2")]
    [InlineData("slmod|floorplan|size|4")]
    [InlineData("slmod|floorplan|toggle|now")]
    [InlineData("slmod|floorplan|diag|panel placed")]
    [InlineData("slmod|pkgbank|toggle")]
    public void Anything_else_is_unknown_and_not_acted_on(string message)
    {
        Assert.IsType<PageCommand.Unknown>(PageCommand.Parse(message));
    }
}

/// <summary>The panel's view: every word in the game's language, the selection described, the counts and the file named.</summary>
public class EditorViewTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0.5, 0, -2.25, 0, 90, 0));

    [Fact]
    public void A_moved_game_spot_reads_as_changed_with_its_floor_room_and_place()
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { SmallSpot });

        editor.ClickSpot(SmallSpot.Name);
        editor.Nudge(NudgeDirection.Up, 0, 1);

        using var view = System.Text.Json.JsonDocument.Parse(EditorView.Json(new EditorScreen(Homes.WageSlave, editor, Texts.Keys.Moved, "BepInEx/config/FloorPlan/wage-slave.json", false)));
        var root = view.RootElement;
        var sel = root.GetProperty("sel");

        Assert.Equal("Wage Slave's home", root.GetProperty("home").GetString());
        Assert.Equal("Spot moved.", root.GetProperty("note").GetString());
        Assert.Equal("changed", sel.GetProperty("state").GetString());
        Assert.Equal("1F, room 1", sel.GetProperty("where").GetString());
        Assert.Equal("x 0.50  y 0.10  z -2.25", sel.GetProperty("pos").GetString());
        Assert.Equal("Reset", sel.GetProperty("del").GetString());
        Assert.True(sel.GetProperty("canDel").GetBoolean());
        Assert.Equal(3, sel.GetProperty("sizes").GetArrayLength());
        Assert.Equal("0 new, 1 changed. Saved to BepInEx/config/FloorPlan/wage-slave.json", root.GetProperty("summary").GetString());
        Assert.True(root.GetProperty("canUndo").GetBoolean());
    }

    [Fact]
    public void In_Chinese_every_word_is_Chinese()
    {
        var editor = new Editor(new FloorLayout(Homes.Student), new[] { SmallSpot });

        using var view = System.Text.Json.JsonDocument.Parse(EditorView.Json(new EditorScreen(Homes.Student, editor, Texts.Keys.ClickToSelect, "x", true)));
        var root = view.RootElement;

        Assert.Equal("大学生的家", root.GetProperty("home").GetString());
        Assert.Equal("户型规划", root.GetProperty("words").GetProperty("title").GetString());
        Assert.Equal("小", root.GetProperty("types")[0].GetProperty("label").GetString());
        Assert.Equal(JsonNull, root.GetProperty("sel").ValueKind);
    }

    [Fact]
    public void The_closed_editor_sends_only_the_title_and_the_home()
    {
        using var view = System.Text.Json.JsonDocument.Parse(EditorView.Json(new EditorScreen(Homes.Student, null, Texts.Keys.ClickToSelect, "x", false)));

        Assert.False(view.RootElement.GetProperty("open").GetBoolean());
        Assert.False(view.RootElement.TryGetProperty("types", out _));
    }

    private const System.Text.Json.JsonValueKind JsonNull = System.Text.Json.JsonValueKind.Null;
}
