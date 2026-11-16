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
}
