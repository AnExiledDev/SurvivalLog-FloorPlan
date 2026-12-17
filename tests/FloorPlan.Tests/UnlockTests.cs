using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>A home's extra spots are Expansion talents: which talent opens a spot, and when the editor offers to buy it.</summary>
public class SpotTalentTests
{
    private static readonly BuffRow SpotBuff = new(320430, new[] { "WK_Slot_F2_41" });
    private static readonly BuffRow OtherBuff = new(100110, new[] { "SomethingElse" });
    private static readonly TalentRow WageSlaveSpot = new(3204, 1, 320430, 100, 13182, "Talent_Name_32043", new[] { 1 });
    private static readonly TalentRow Unrelated = new(1001, 1, 100110, 10, 0, "Talent_Name_10011", new int[0]);

    [Fact]
    public void The_talent_whose_buff_gives_the_spot_s_tag_is_the_one_that_opens_it()
    {
        Assert.Equal(WageSlaveSpot, SpotTalents.For("WK_Slot_F2_41", new[] { OtherBuff, SpotBuff }, new[] { Unrelated, WageSlaveSpot }, 1));
    }

    [Fact]
    public void Another_character_s_expansion_talent_does_not_open_this_home_s_spot()
    {
        Assert.Null(SpotTalents.For("WK_Slot_F2_41", new[] { SpotBuff }, new[] { WageSlaveSpot }, 2));
    }

    [Fact]
    public void A_spot_with_no_tag_of_its_own_or_a_tag_no_talent_gives_has_no_talent()
    {
        Assert.Null(SpotTalents.For("", new[] { SpotBuff }, new[] { WageSlaveSpot }, 1));
        Assert.Null(SpotTalents.For("TAG_AREA_GARAGE", new[] { SpotBuff }, new[] { WageSlaveSpot }, 1));
    }

    [Fact]
    public void A_talent_for_every_character_opens_the_spot_for_any_of_them()
    {
        var everyone = WageSlaveSpot with { PlayerSelectIds = new int[0] };

        Assert.Equal(everyone, SpotTalents.For("WK_Slot_F2_41", new[] { SpotBuff }, new[] { everyone }, 3));
    }

    private static readonly LockFacts Affordable = new("Expansion: 2F Medium Spot", 100, false, true, 250);

    [Fact]
    public void An_open_spot_has_nothing_to_unlock()
    {
        Assert.IsType<LockState.Open>(SpotUnlock.Decide(false, Affordable, true));
    }

    [Fact]
    public void Buying_in_the_editor_is_offered_only_with_the_setting_on()
    {
        Assert.Equal(new LockState.ShownOnly("Expansion: 2F Medium Spot", 100), SpotUnlock.Decide(true, Affordable, false));
        Assert.Equal(new LockState.Buyable("Expansion: 2F Medium Spot", 100), SpotUnlock.Decide(true, Affordable, true));
    }

    [Fact]
    public void A_spot_two_talent_levels_up_waits_for_the_level_between()
    {
        // The game learns one level at a time, so buying level 3 from level 1 would take the points and fail.
        var twoUp = LockFacts.Of("Expansion", 100, 1, 3, true, 500);
        var nextUp = LockFacts.Of("Expansion", 100, 2, 3, true, 500);

        Assert.Equal(new LockState.NeedsOtherTalents("Expansion", 100), SpotUnlock.Decide(true, twoUp, true));
        Assert.Equal(new LockState.Buyable("Expansion", 100), SpotUnlock.Decide(true, nextUp, true));
        Assert.Equal(new LockState.OwnedStillLocked("Expansion"), SpotUnlock.Decide(true, LockFacts.Of("Expansion", 100, 3, 3, true, 500), true));
        Assert.IsType<LockState.NeedsOtherTalents>(SpotUnlock.Decide(true, LockFacts.Of("Expansion", 100, 2, 3, false, 500), true));
    }

    [Fact]
    public void The_talent_screen_s_rules_hold_prerequisites_first_then_enough_points()
    {
        Assert.Equal(new LockState.NeedsOtherTalents("Expansion: 2F Medium Spot", 100), SpotUnlock.Decide(true, Affordable with { ArePrerequisitesMet = false, Points = 0 }, true));
        Assert.Equal(new LockState.TooFewPoints("Expansion: 2F Medium Spot", 100, 99), SpotUnlock.Decide(true, Affordable with { Points = 99 }, true));
        Assert.IsType<LockState.Buyable>(SpotUnlock.Decide(true, Affordable with { Points = 100 }, true));
    }

    [Fact]
    public void A_spot_no_talent_opens_is_not_for_sale_and_an_owned_talent_is_never_bought_twice()
    {
        Assert.IsType<LockState.NotForSale>(SpotUnlock.Decide(true, null, true));
        Assert.Equal(new LockState.OwnedStillLocked("Expansion: 2F Medium Spot"), SpotUnlock.Decide(true, Affordable with { IsOwned = true }, true));
    }
}

/// <summary>No spot may be put into a locked spot: the game would hide one under the other until it opens.</summary>
public class LockedOverlapTests
{
    private static readonly GameSpot Open = new("Open_1", SlotTypes.Medium, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
    private static readonly GameSpot Locked = new("Locked_1", SlotTypes.Medium, Floors.Ground, 1, new Pose(5, 0, 0, 0, 0, 0));

    private static Editor NewEditor() => new(new FloorLayout(Homes.WageSlave), new[] { Open, Locked }, null, name => name == Locked.Name);

    [Fact]
    public void A_new_spot_on_top_of_a_locked_spot_is_refused_and_nothing_is_added()
    {
        var editor = NewEditor();

        editor.Add(SlotTypes.Small);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), editor.ClickFloor(5.1, 0, 0, Floors.Ground));
        Assert.Equal(0, editor.Layout.NewCount);
    }

    [Fact]
    public void A_new_spot_on_top_of_an_open_spot_is_still_allowed()
    {
        var editor = NewEditor();

        editor.Add(SlotTypes.Small);

        Assert.True(editor.ClickFloor(0.1, 0, 0, Floors.Ground).IsChanged);
    }

    [Fact]
    public void Moving_a_spot_into_a_locked_one_is_refused()
    {
        var editor = NewEditor();

        editor.ClickSpot(Open.Name);
        editor.Move();

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), editor.ClickFloor(5, 0, 0.2, Floors.Ground));
        Assert.Equal(Open.Pose, editor.Current!.Pose);
    }

    [Fact]
    public void Nudging_into_a_locked_spot_is_refused_but_nudging_out_of_one_is_not()
    {
        var editor = NewEditor();

        editor.ClickSpot(Open.Name);
        editor.ChangeStep(2);

        for (var i = 0; i < 3; i++) Assert.True(editor.Nudge(NudgeDirection.Right, 0, 1).IsChanged);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), editor.Nudge(NudgeDirection.Right, 0, 1));
        Assert.Equal(3, editor.Current!.Pose.X, 6);

        // A spot a layout already put into a locked one can always be moved back out.
        editor.Layout.Put(EditedSpot.From(Open) with { Pose = Locked.Pose.At(4.5, 0, 0) });

        Assert.True(editor.Nudge(NudgeDirection.Left, 0, 1).IsChanged);
    }

    [Fact]
    public void Growing_a_spot_into_a_locked_one_is_refused()
    {
        var editor = NewEditor();

        editor.Layout.Put(EditedSpot.From(Open) with { Type = SlotTypes.Small, Pose = Open.Pose.At(3.4, 0, 0) });
        editor.ClickSpot(Open.Name);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), editor.Resize(SlotTypes.Large));
        Assert.Equal(SlotTypes.Small, editor.Current!.Type);
    }

    [Fact]
    public void Add_beside_stops_at_a_locked_spot()
    {
        var editor = NewEditor();

        editor.Layout.Put(EditedSpot.From(Open) with { Pose = Open.Pose.At(3, 0, 0) });
        editor.ClickSpot(Open.Name);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), editor.AddBeside(BesideSide.Right, 0, 1, 0.5));
        Assert.Equal(0, editor.Layout.NewCount);
    }

    [Fact]
    public void The_locked_spot_itself_can_be_moved_like_any_other()
    {
        var editor = NewEditor();

        editor.ClickSpot(Locked.Name);

        Assert.True(editor.Nudge(NudgeDirection.Left, 0, 1).IsChanged);
    }
}

/// <summary>The selected spot's lock on the panel, and its Unlock button.</summary>
public class LockPanelTests
{
    private static readonly GameSpot Locked = new("Locked_1", SlotTypes.Medium, Floors.Upstairs, 4, new Pose(5, 0, 0, 0, 0, 0));

    private static PageScript PanelFor(LockState state)
    {
        var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { Locked }, null, _ => true);
        var page = new PageScript();

        editor.ClickSpot(Locked.Name);
        page.OpenLayout();
        page.Show(EditorView.Json(new EditorScreen(Homes.WageSlave, editor, Texts.Keys.Selected, "x", false, Lock: state)));
        page.Poll();

        return page;
    }

    [Fact]
    public void A_buyable_spot_shows_its_price_and_the_button_buys_it()
    {
        var page = PanelFor(new LockState.Buyable("Expansion: 2F Medium Spot", 100));

        Assert.Contains("The talent Expansion: 2F Medium Spot unlocks it", page.Text("panel().textContent"));
        Assert.Equal("Unlock for 100 Planning Points", page.Text("panelButton('buy').textContent"));

        page.Click("panelButton('buy')");

        Assert.IsType<PageCommand.Buy>(Assert.Single(page.Sent));
    }

    [Fact]
    public void Without_enough_points_the_button_is_grayed_and_says_how_many_you_have()
    {
        var page = PanelFor(new LockState.TooFewPoints("Expansion: 2F Medium Spot", 100, 40));

        Assert.Contains("costs 100 Planning Points, and you have 40", page.Text("panel().textContent"));
        Assert.True(page.Is("panelButton('buy').disabled"));
    }

    [Fact]
    public void With_buying_off_the_panel_only_names_the_talent()
    {
        var page = PanelFor(new LockState.ShownOnly("Expansion: 2F Medium Spot", 100));

        Assert.Contains("The talent Expansion: 2F Medium Spot (100 Planning Points) opens it", page.Text("panel().textContent"));
        Assert.False(page.Is("panelButton('buy')"));
    }

    [Fact]
    public void With_buying_off_the_panel_says_the_talent_screen_no_longer_has_it_and_points_to_BuyInEditor()
    {
        // Since game version 1.2 the spot talents are hidden on the talent screen, so sending the player there is a dead end.
        var text = PanelFor(new LockState.ShownOnly("Expansion: 2F Medium Spot", 100)).Text("panel().textContent");

        Assert.Contains("no longer on the talent screen", text);
        Assert.Contains("BuyInEditor", text);
        Assert.DoesNotContain("Learn the talent", text);
    }

    [Fact]
    public void A_spot_waiting_on_other_talents_is_not_sent_to_the_talent_screen()
    {
        var text = PanelFor(new LockState.NeedsOtherTalents("Expansion: 2F Medium Spot", 100)).Text("panel().textContent");

        Assert.Contains("Unlock this home's other locked spots here first", text);
        Assert.Contains("Spots bought with Survival Points don't count", text);
        Assert.DoesNotContain("on the talent screen", text);
    }

    [Fact]
    public void A_spot_no_talent_opens_points_to_the_Survival_Points_price()
    {
        var text = PanelFor(new LockState.NotForSale()).Text("panel().textContent");

        Assert.Contains("buy it there with Survival Points", text);
    }

    [Fact]
    public void An_open_spot_shows_no_lock()
    {
        var page = PanelFor(new LockState.Open());

        Assert.DoesNotContain("Locked", page.Text("panel().textContent"));
    }

    [Fact]
    public void The_buy_verb_parses()
    {
        Assert.IsType<PageCommand.Buy>(PageCommand.Parse("slmod|floorplan|buy"));
        Assert.IsType<PageCommand.Unknown>(PageCommand.Parse("slmod|floorplan|buy|now"));
    }
}

/// <summary>AllFree also covers the spots bought with Survival Points, or clicking one opens the buy prompt.</summary>
public class SpotSaleTests
{
    [Theory]
    [InlineData(SpotSale.Buyable)]
    [InlineData(SpotSale.Hidden)]
    public void With_AllFree_on_a_spot_for_sale_counts_as_bought(int state)
    {
        Assert.Equal(SpotSale.Unlocked, SpotSale.WithAllFree(state, true, true));
    }

    [Fact]
    public void A_spot_that_is_never_sold_keeps_the_game_s_answer()
    {
        Assert.Equal(SpotSale.NotSold, SpotSale.WithAllFree(SpotSale.NotSold, true, true));
    }

    [Fact]
    public void With_AllFree_off_the_spot_stays_for_sale()
    {
        Assert.Equal(SpotSale.Buyable, SpotSale.WithAllFree(SpotSale.Buyable, false, true));
    }

    [Fact]
    public void A_spot_whose_floor_is_not_built_stays_for_sale_even_with_AllFree()
    {
        Assert.Equal(SpotSale.Buyable, SpotSale.WithAllFree(SpotSale.Buyable, true, false));
    }

    [Fact]
    public void Changing_AllFree_with_the_Layout_screen_open_draws_it_again()
    {
        // The Layout screen draws each box and price tag once, so without this the change shows only after reopening it.
        Assert.True(SpotSale.NeedsRedraw(true, 12));
    }

    [Fact]
    public void Nothing_is_drawn_again_while_the_Layout_screen_is_closed_or_AllFree_did_not_change()
    {
        Assert.False(SpotSale.NeedsRedraw(true, 0));
        Assert.False(SpotSale.NeedsRedraw(false, 12));
    }
}

/// <summary>
/// AllFree gives away the tag a spot is bought with, but never the tag of a part of the home the story builds later, like
/// the yards that open from day 42.
/// </summary>
public class FreeSpotsTests
{
    // AreaUnlockConstants.IsFurnitureSlotTag: a tag that starts with one of FurnitureSlotTagPrefixes.
    private static readonly string[] BoughtPrefixes = { "WK_Slot_", "NG_Slot_", "WH_Slot_", "VET_Slot_" };

    private static bool Opens(string spotTag, string areaTag, params string[] held) =>
        FreeSpots.Opens(spotTag, areaTag, tag => held.Contains(tag), tag => BoughtPrefixes.Any(prefix => tag.StartsWith(prefix, StringComparison.Ordinal)));

    [Fact]
    public void A_spot_bought_with_a_talent_or_points_opens_without_its_tag()
    {
        Assert.True(Opens("WK_Slot_F2_41", ""));
    }

    [Fact]
    public void A_spot_in_a_yard_not_built_yet_stays_shut()
    {
        // HomeBuildingPos62 has no tag of its own; the Wage Slave's yard box gives it WK_YardOpen.
        Assert.False(Opens("", "WK_YardOpen"));
    }

    [Fact]
    public void A_spot_in_a_yard_that_is_built_opens()
    {
        Assert.True(Opens("", "WK_YardOpen", "WK_YardOpen"));
    }

    [Fact]
    public void A_spot_whose_own_tag_is_the_yard_stays_shut_until_the_yard_is_built()
    {
        // The Student's yard spots (NeighborGirlBuildingPos59 and on) name NG_YardOpen on their row, not in a box.
        Assert.False(Opens("NG_YardOpen", ""));
        Assert.True(Opens("NG_YardOpen", "", "NG_YardOpen"));
    }

    [Fact]
    public void A_bought_spot_in_an_area_not_built_yet_stays_shut()
    {
        Assert.False(Opens("WK_Slot_F1_30", "WH_ExpandOpen"));
        Assert.True(Opens("WK_Slot_F1_30", "WH_ExpandOpen", "WH_ExpandOpen"));
    }

    [Fact]
    public void The_Veteran_s_bought_spots_open_without_their_tag()
    {
        Assert.True(Opens("VET_Slot_1F_26", ""));
        Assert.True(Opens("VET_Slot_B1_09", ""));
    }

    [Fact]
    public void The_Veteran_s_playground_stays_shut_until_his_story_opens_it()
    {
        // Veterans1FPos85 to 104 name VET_PlaygroundSlotOpen on their row. The game lists it with the area tags, not the bought ones.
        Assert.False(Opens("VET_PlaygroundSlotOpen", ""));
        Assert.True(Opens("VET_PlaygroundSlotOpen", "", "VET_PlaygroundSlotOpen"));
    }
}
