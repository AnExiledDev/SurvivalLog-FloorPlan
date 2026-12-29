using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>The Reset all button in the editor panel: page.js fed the real EditorView, and what it sends parsed with the real PageCommand.</summary>
public class ResetAllPageTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));

    private static string View(bool isChanged)
    {
        var editor = new Editor(new FloorLayout(Homes.Student), new[] { SmallSpot });

        if (isChanged)
        {
            editor.ClickSpot(SmallSpot.Name);
            editor.Turn(1);
        }

        return EditorView.Json(new EditorScreen(Homes.Student, editor, Texts.Keys.ClickToSelect, "x", false));
    }

    private static PageScript Panel(bool isChanged)
    {
        var page = new PageScript();

        page.OpenLayout();
        page.Show(View(isChanged));
        page.Poll();

        return page;
    }

    private static PageScript Asked()
    {
        var page = Panel(true);

        page.Click("panelButton('local|askreset')");
        page.Poll();

        return page;
    }

    [Fact]
    public void Reset_all_is_off_while_nothing_is_changed()
    {
        Assert.True(Panel(false).Is("panelButton('local|askreset').disabled"));
        Assert.False(Panel(true).Is("panelButton('local|askreset').disabled"));
    }

    [Fact]
    public void The_first_click_only_asks_and_the_second_one_resets()
    {
        var page = Asked();

        Assert.Empty(page.Sent);
        Assert.Contains("Spots you added are deleted", page.Text("panel().textContent"));

        page.Click("panelButton('resetall')");
        page.Poll();

        Assert.Equal(new PageCommand.ResetAll(), Assert.Single(page.Sent));
        Assert.False(page.Is("panelButton('resetall')"));
    }

    [Fact]
    public void Cancel_takes_the_question_away_and_sends_nothing()
    {
        var page = Asked();

        page.Click("panelButton('local|keep')");
        page.Poll();

        Assert.Empty(page.Sent);
        Assert.False(page.Is("panelButton('resetall')"));
        Assert.True(page.Is("panelButton('local|askreset')"));
    }

    [Fact]
    public void Any_other_button_takes_the_question_away()
    {
        var page = Asked();

        page.Click("panelButton('check')");
        page.Poll();

        Assert.Equal(new PageCommand.Check(), Assert.Single(page.Sent));
        Assert.False(page.Is("panelButton('resetall')"));
    }

    [Fact]
    public void Closing_the_panel_takes_the_question_away()
    {
        var page = Asked();

        page.Run("window.__slfloorplan.show(null)");
        page.Poll();
        page.Show(View(true));
        page.Poll();

        Assert.False(page.Is("panelButton('resetall')"));
    }
}
