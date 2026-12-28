using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>The Presets part of the editor panel: page.js fed the real EditorView, and what it sends parsed with the real PageCommand.</summary>
public class PresetPageTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));

    private static string ViewOf(PresetList presets) =>
        EditorView.Json(new EditorScreen(Homes.Student, new Editor(new FloorLayout(Homes.Student), new[] { SmallSpot }), Texts.Keys.ClickToSelect, "x", false, Presets: presets));

    private static PresetList List(string? picked, params string[] names) => new(names, picked, "BepInEx/config/FloorPlan/presets/student");

    /// <summary>The panel up with the Presets part opened.</summary>
    private static PageScript WithPresetsOpen(string view)
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(view);
        page.Poll();
        page.Click("panelButton('local|presets')");
        page.Poll();

        return page;
    }

    [Fact]
    public void The_presets_stay_folded_until_opened_and_then_list_every_preset_of_the_home()
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(ViewOf(List(null, "Kitchen", "a|b")));
        page.Poll();

        Assert.False(page.Is("panelButton('presetload')"));

        page.Click("panelButton('local|presets')");
        page.Poll();

        Assert.Equal("Kitchen", page.Text("panelButton('presetpick|Kitchen').textContent"));
        Assert.Contains("BepInEx/config/FloorPlan/presets/student", page.Text("panel().textContent"));
        Assert.Empty(page.Sent);
    }

    [Fact]
    public void Picking_a_preset_sends_its_name_whole_even_with_a_bar_in_it()
    {
        var page = WithPresetsOpen(ViewOf(List(null, "a|b")));

        page.Click("panelButton('presetpick|a%7Cb')");

        Assert.Equal(new PageCommand.PresetPick("a|b"), Assert.Single(page.Sent));
    }

    [Fact]
    public void Load_and_Update_wait_for_a_picked_preset()
    {
        var none = WithPresetsOpen(ViewOf(List(null, "Kitchen")));
        var picked = WithPresetsOpen(ViewOf(List("Kitchen", "Kitchen")));

        Assert.True(none.Is("panelButton('presetload').disabled"));
        Assert.True(none.Is("panelButton('presetupdate').disabled"));

        picked.Click("panelButton('presetload')");
        picked.Click("panelButton('presetupdate')");

        Assert.Equal(new PageCommand[] { new PageCommand.PresetLoad(), new PageCommand.PresetUpdate() }, picked.Sent);
    }

    [Fact]
    public void Save_as_new_sends_the_typed_name_and_the_box_clears_once_that_preset_comes_back_picked()
    {
        var page = WithPresetsOpen(ViewOf(List(null)));

        Assert.Contains("No presets for this home yet", page.Text("panel().textContent"));

        page.Run("typeInto(panel().querySelector('.fp-input'), 'Bed room')");
        page.Click("panelButton('presetnew')");

        Assert.Equal(new PageCommand.PresetNew("Bed room"), Assert.Single(page.Sent));

        page.Show(ViewOf(List(null, "Kitchen")));
        page.Poll();

        Assert.Equal("Bed room", page.Text("panel().querySelector('.fp-input').value"));

        page.Show(ViewOf(List("Bed room", "Bed room", "Kitchen")));
        page.Poll();

        Assert.Equal("", page.Text("panel().querySelector('.fp-input').value"));
    }

    private static readonly PageCommand Took = new PageCommand.Focus(true);
    private static readonly PageCommand GaveBack = new PageCommand.Focus(false);

    private static PageScript WithTheNameBoxInUse()
    {
        var page = WithPresetsOpen(ViewOf(List(null, "Kitchen")));

        page.Run("panel().querySelector('.fp-input').focus()");

        return page;
    }

    [Fact]
    public void The_name_box_asks_for_the_keyboard_and_gives_it_back_when_the_player_leaves_it()
    {
        var page = WithTheNameBoxInUse();

        Assert.Equal(new[] { Took }, page.Sent);

        page.Run("panel().querySelector('.fp-input').blur()");

        Assert.Equal(new[] { Took, GaveBack }, page.Sent);
    }

    [Fact]
    public void A_redraw_while_typing_keeps_the_box_and_the_keyboard()
    {
        var page = WithTheNameBoxInUse();

        page.Show(ViewOf(List(null, "Kitchen", "Bedroom")));
        page.Poll();

        Assert.True(page.Is("layoutPage().activeElement === panel().querySelector('.fp-input')"));
        Assert.Equal(Took, page.Sent[^1]);
    }

    [Fact]
    public void Folding_the_presets_shut_while_typing_gives_the_keyboard_back()
    {
        var page = WithTheNameBoxInUse();

        page.Click("panelButton('local|presets')");
        page.Poll();

        Assert.Equal(GaveBack, page.Sent[^1]);
    }

    [Fact]
    public void Leaving_the_Layout_screen_while_typing_gives_the_keyboard_back_and_the_box_can_ask_again()
    {
        var page = WithTheNameBoxInUse();

        page.Run("layoutPage().body.children.length = 0; document.querySelector('iframe').remove()");
        page.Show(null);

        Assert.Equal(GaveBack, page.Sent[^1]);

        page.OpenLayout();
        page.Show(ViewOf(List(null, "Kitchen")));
        page.Poll();
        page.Run("panel().querySelector('.fp-input').focus()");

        Assert.Equal(Took, page.Sent[^1]);
    }

    [Fact]
    public void A_click_on_the_floor_takes_the_player_out_of_the_name_box()
    {
        var page = WithTheNameBoxInUse();

        page.Run("window.__slfloorplan.stopTyping()");

        Assert.Equal(new[] { Took, GaveBack }, page.Sent);
        Assert.False(page.Is("layoutPage().activeElement === panel().querySelector('.fp-input')"));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void A_focus_message_is_read(string argument, bool isTyping) =>
        Assert.Equal(new PageCommand.Focus(isTyping), PageCommand.Parse("slmod|floorplan|focus|" + argument));

    [Fact]
    public void A_focus_message_with_any_other_value_is_not_read() =>
        Assert.IsType<PageCommand.Unknown>(PageCommand.Parse("slmod|floorplan|focus|2"));
}
