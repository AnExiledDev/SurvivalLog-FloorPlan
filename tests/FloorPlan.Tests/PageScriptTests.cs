using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>page.js fed the real EditorView the way the plugin feeds it: the editor panel on the game's Layout screen.</summary>
public class PageScriptTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));
    private static readonly GameSpot WallSpot = new("Map1_Wall_1", SlotTypes.Wall, Floors.Ground, 1, new Pose(5, 1.5, 0, 0, 180, 0));

    private static Editor NewEditor() => new(new FloorLayout(Homes.Student), new[] { SmallSpot, WallSpot });

    private static string ViewOf(Editor? editor, string note = Texts.Keys.ClickToSelect, Home? home = null) =>
        EditorView.Json(new EditorScreen(home ?? Homes.Student, editor, note, "BepInEx/config/FloorPlan/student.json", false));

    /// <summary>The Layout screen up, the view sent and one page check run.</summary>
    private static PageScript OnLayout(string view)
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(view);
        page.Poll();

        return page;
    }

    [Fact]
    public void The_closed_panel_names_the_home_and_its_button_opens_the_editor()
    {
        var page = OnLayout(ViewOf(null));

        Assert.Contains("Student's home", page.Text("panel().textContent"));
        Assert.Equal("Edit spots", page.Text("panelButton('toggle').textContent"));
        Assert.False(page.Is("panelButton('add|1')"));

        page.Click("panelButton('toggle')");

        Assert.IsType<PageCommand.Toggle>(Assert.Single(page.Sent));
    }

    private static readonly BigStep Big = new(0.25, 45);

    private static readonly PlacingKeyNames Keys = PlacingKeyNames.Of(new[] { "LeftArrow", "RightArrow", "UpArrow", "DownArrow" }, new[] { "Q", "R" }, new[] { "LeftBracket", "RightBracket" }, "Backslash");

    [Fact]
    public void The_panel_names_the_keys_and_the_big_step_while_a_piece_is_placed()
    {
        var page = OnLayout(PlacingViewOf(new PlacingView(new Pose(1, 0, 2, 0, 30, 0), 0, true, false, BigStep.Index, Big, Keys)));
        var text = page.Text("panel().textContent");

        Assert.Contains("Move: arrow keys. Turn: Q / R. Height: [ / ]. Ceiling: \\.", text);
        Assert.Contains("One press moves 25 cm or turns 45 degrees.", text);
        Assert.Equal("25 cm", page.Text("panelButton('step|2').textContent"));
    }

    [Fact]
    public void Changed_keys_are_named_and_unbound_ones_left_out()
    {
        var names = PlacingKeyNames.Of(new[] { "J", "L", "I", "K" }, new[] { "None", "R" }, new[] { "None", "None" }, "None");

        Assert.Equal("Move: J / L / I / K. Turn: R. Height: -. Ceiling: -.", names.Line(false));
    }

    private static string PlacingViewOf(PlacingView piece) =>
        EditorView.Json(new EditorScreen(Homes.Student, null, Texts.Keys.ClickToSelect, "x", false, Placing: piece));

    [Fact]
    public void A_piece_that_is_set_down_is_moved_turned_and_placed_from_the_closed_panel()
    {
        var page = OnLayout(PlacingViewOf(new PlacingView(new Pose(1, 0, 2, 0, 30, 0), 0, true, false, 1, Big, Keys)));

        page.Click("panelButton('nudge|left')");
        page.Click("panelButton('turn|1')");
        page.Click("panelButton('step|0')");
        page.Click("panelButton('nudge|up')");
        page.Click("panelButton('place')");

        Assert.Equal(new PageCommand[] { new PageCommand.Nudge(NudgeDirection.Left), new PageCommand.Turn(1), new PageCommand.Step(0), new PageCommand.Place() }, page.Sent);
        Assert.False(page.Is("panelButton('slide|left')"));
    }

    [Fact]
    public void The_move_buttons_do_nothing_while_the_piece_still_follows_the_mouse()
    {
        var page = OnLayout(PlacingViewOf(new PlacingView(null, 0, true, true, 1, Big, Keys)));

        page.Click("panelButton('nudge|left')");
        page.Click("panelButton('turn|1')");
        page.Click("panelButton('nudge|up')");
        page.Click("panelButton('place')");

        Assert.Empty(page.Sent);
        Assert.Contains("Click where you want it.", page.Text("panel().textContent"));
    }

    [Fact]
    public void The_panel_says_what_a_step_is_in_grid_squares_and_warns_about_red_floor()
    {
        var editor = NewEditor();

        editor.ClickSpot(SmallSpot.Name);

        var plain = OnLayout(ViewOf(editor));
        var red = OnLayout(EditorView.Json(new EditorScreen(Homes.Student, editor, Texts.Keys.ClickToSelect, "x", false, 1, 0.5)));

        plain.Click("panelButton('local|fine')");

        Assert.Contains("One press moves 10 cm (one grid square) or turns 15 degrees.", plain.Text("panel().textContent"));
        Assert.DoesNotContain("too narrow", plain.Text("panel().textContent"));
        Assert.Contains("too narrow to walk through (under 5 squares)", red.Text("panel().textContent"));
    }

    [Fact]
    public void A_home_the_mod_does_not_know_gets_a_note_and_no_editor_button()
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(EditorView.Json(new EditorScreen(null, null, Texts.Keys.ClickToSelect, "", false)));
        page.Poll();

        Assert.Contains("doesn't support this character's home", page.Text("panel().textContent"));
        Assert.False(page.Is("panelButton('toggle')"));
    }

    [Fact]
    public void The_whole_panel_is_marked_for_the_game_so_a_click_on_it_never_reaches_the_world()
    {
        var page = OnLayout(ViewOf(NewEditor()));

        Assert.True(page.Is("isCoveredForClicks(panel())"));
        Assert.True(page.Is("isCoveredForClicks(panel().querySelector('.fp-note'))"));
    }

    [Fact]
    public void The_open_editor_offers_every_placeable_type_and_no_door_window_or_defense()
    {
        var page = OnLayout(ViewOf(NewEditor()));

        Assert.False(page.Is("panelButton('add|1')"));

        page.Click("panelButton('local|add')");

        foreach (var type in SlotTypes.Placeable) Assert.True(page.Is($"panelButton('add|{type}')"), "no button for type " + type);

        foreach (var type in new[] { SlotTypes.Door, SlotTypes.Window, SlotTypes.Defense }) Assert.False(page.Is($"panelButton('add|{type}')"));

        page.Click("panelButton('add|3')");

        Assert.Equal(new PageCommand.Add(SlotTypes.Large), Assert.Single(page.Sent));
    }

    [Fact]
    public void A_selected_spot_shows_where_it_is_and_its_buttons_send_the_edits()
    {
        var editor = NewEditor();

        editor.ClickSpot(SmallSpot.Name);

        var page = OnLayout(ViewOf(editor, Texts.Keys.Selected));

        Assert.False(page.Is("panelButton('nudge|up')"));

        page.Click("panelButton('local|fine')");

        Assert.Empty(page.Sent);
        Assert.Contains("Map1_Small_1", page.Text("panel().textContent"));
        Assert.Contains("x 0.00  y 0.00  z 0.00", page.Text("panel().textContent"));
        Assert.Contains("turned 90 degrees", page.Text("panel().textContent"));

        page.Click("panelButton('nudge|up')");
        page.Click("panelButton('turn|-1')");
        page.Click("panelButton('size|2')");
        page.Click("panelButton('step|0')");
        page.Click("panelButton('move')");

        Assert.Equal(new PageCommand[] { new PageCommand.Nudge(NudgeDirection.Up), new PageCommand.Turn(-1), new PageCommand.Size(SlotTypes.Medium), new PageCommand.Step(0), new PageCommand.Move() }, page.Sent);
    }

    [Fact]
    public void Every_button_has_a_word_on_it()
    {
        var editor = NewEditor();

        editor.ClickSpot(SmallSpot.Name);

        var page = OnLayout(ViewOf(editor, Texts.Keys.Selected));

        page.Click("panelButton('local|add')");
        page.Click("panelButton('local|fine')");

        var bare = page.Text("panel().querySelectorAll('[data-act]').filter(function (node) { return !(node.textContent || '').trim() && !node.getAttribute('aria-label'); }).map(function (node) { return node.getAttribute('data-act'); }).join(' ')");

        Assert.Equal("", bare);
        Assert.DoesNotContain("undefined", page.Text("panel().textContent"));
    }

    [Fact]
    public void A_click_on_a_button_s_icon_counts_as_a_click_on_the_button()
    {
        var page = OnLayout(ViewOf(NewEditor()));

        page.Click("panelButton('check').querySelector('svg')");

        Assert.IsType<PageCommand.Check>(Assert.Single(page.Sent));
    }

    [Fact]
    public void Grayed_buttons_send_nothing()
    {
        var editor = NewEditor();

        editor.ClickSpot(SmallSpot.Name);

        var page = OnLayout(ViewOf(editor));

        Assert.True(page.Is("panelButton('delete').disabled"));
        Assert.True(page.Is("panelButton('undo').disabled"));

        page.Click("panelButton('delete')");
        page.Click("panelButton('undo')");

        Assert.Empty(page.Sent);
    }

    [Fact]
    public void A_wall_spot_offers_no_sizes()
    {
        var editor = NewEditor();

        editor.ClickSpot(WallSpot.Name);

        var page = OnLayout(ViewOf(editor));

        page.Click("panelButton('local|fine')");

        Assert.True(page.Is("panelButton('nudge|left')"));
        Assert.False(page.Is("panelButton('size|1')"));
    }

    [Fact]
    public void The_panel_goes_when_the_view_does_and_comes_back_on_a_new_Layout_screen()
    {
        var page = OnLayout(ViewOf(NewEditor()));

        page.Show(null);
        Assert.False(page.Is("panel()"));

        page.Run("document.body.removeChild(document.querySelector('iframe'))");
        page.OpenLayout();
        page.Show(ViewOf(null));
        page.Poll();

        Assert.True(page.Is("panel()"));
    }

    [Fact]
    public void The_panel_is_drawn_again_only_when_a_new_view_comes()
    {
        var page = OnLayout(ViewOf(null));

        page.Run("var first = panel()");
        page.Poll();
        page.Poll();

        Assert.True(page.Is("panel() === first"));

        page.Show(ViewOf(NewEditor()));

        Assert.False(page.Is("panel() === first"));
        Assert.True(page.Is("panelButton('check')"));
    }

    [Fact]
    public void A_panel_the_game_took_out_of_the_Layout_page_is_put_back_at_the_next_check()
    {
        var page = OnLayout(ViewOf(null));

        page.Run("panel().remove()");
        page.Poll();

        Assert.Contains("Student's home", page.Text("panel().textContent"));
    }

    [Fact]
    public void Run_before_the_Toolkit_the_panel_waits_for_it_and_keeps_the_view_sent_meanwhile()
    {
        var page = new PageScript(isToolkitFirst: false);

        page.OpenLayout();
        page.Show(ViewOf(null));
        page.Poll();

        Assert.False(page.Is("panel()"));
        Assert.DoesNotContain("slmod|floorplan|ready", page.Messages);

        page.LoadToolkit();

        Assert.Contains("Student's home", page.Text("panel().textContent"));
        Assert.Contains("slmod|floorplan|ready", page.Messages);

        page.Click("panelButton('toggle')");

        Assert.IsType<PageCommand.Toggle>(Assert.Single(page.Sent));
    }

    [Fact]
    public void Nothing_is_drawn_outside_the_Layout_screen()
    {
        var page = new PageScript();

        page.Show(ViewOf(null));
        page.Poll();

        Assert.Equal(0, page.Count("document.querySelectorAll('.fp-btn')"));
        Assert.Contains("slmod|floorplan|ready", page.Messages);
    }

    [Fact]
    public void A_redrawn_panel_stays_scrolled_where_it_was()
    {
        var editor = NewEditor();
        var page = OnLayout(ViewOf(editor));

        page.Run("panel().scrollTop = 120");
        editor.ClickSpot(SmallSpot.Name);
        page.Show(ViewOf(editor, Texts.Keys.Selected));
        page.Poll();

        Assert.Contains("Spot selected.", page.Text("panel().textContent"));
        Assert.True(page.Is("panel().scrollTop === 120"));
    }

    [Fact]
    public void Redo_lights_up_after_an_undo_and_sends_redo()
    {
        var editor = NewEditor();

        editor.ClickSpot(SmallSpot.Name);
        editor.Nudge(NudgeDirection.Left, 0, 1);

        Assert.True(OnLayout(ViewOf(editor)).Is("panelButton('redo').disabled"));

        editor.Undo();

        var page = OnLayout(ViewOf(editor));

        Assert.False(page.Is("panelButton('redo').disabled"));

        page.Click("panelButton('redo')");

        Assert.IsType<PageCommand.Redo>(Assert.Single(page.Sent));
    }

    [Fact]
    public void Put_back_shows_only_for_furniture_with_a_first_place_and_says_how_high_the_spot_is()
    {
        var editor = NewEditor();

        editor.ClickSpot(WallSpot.Name);

        var without = OnLayout(ViewOf(editor));
        var with = OnLayout(EditorView.Json(new EditorScreen(Homes.Student, editor, Texts.Keys.Selected, "x", false, CanPutBack: true)));

        Assert.False(without.Is("panelButton('putback')"));
        Assert.Equal("Put back", with.Text("panelButton('putback').textContent"));
        Assert.Contains("Height 1.50 m, on a wall", with.Text("panel().textContent"));

        with.Click("panelButton('putback')");

        Assert.IsType<PageCommand.PutBack>(Assert.Single(with.Sent));
    }

    [Fact]
    public void A_view_sent_in_parts_draws_the_same_as_the_whole_view()
    {
        var editor = NewEditor();
        var delta = new PanelDelta();
        var before = ViewOf(editor);
        var page = OnLayout(delta.Next(before)!.Value.Json!);

        editor.ClickSpot(SmallSpot.Name);

        var after = ViewOf(editor, Texts.Keys.Selected);
        var part = delta.Next(after)!.Value;

        Assert.False(part.IsWhole);

        page.Run($"window.__slfloorplan.update({part.Json})");

        // The panel carries how many views it has drawn, so the whole view is sent second too.
        var whole = OnLayout(before);

        whole.Show(after);

        Assert.Equal(whole.Text("drawingOf(panel())"), page.Text("drawingOf(panel())"));
        Assert.Contains("Spot selected.", page.Text("panel().textContent"));
    }
}
