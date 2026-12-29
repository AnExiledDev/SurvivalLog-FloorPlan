using System.Collections.Generic;
using System.Linq;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Dragging spots in the editor: a press and a move take a spot in the hand, it follows the mouse from where it was
/// grabbed, and letting go puts it down as one undo step. Keys act on the spot in the hand, Esc puts it all back.
/// </summary>
public class DragTests
{
    private static readonly GameSpot SmallSpot = new("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 90, 0));
    private static readonly GameSpot OtherSmall = new("Map1_Small_2", SlotTypes.Small, Floors.Ground, 1, new Pose(8, 0, 0, 0, 90, 0));
    private static readonly GameSpot LockedSpot = new("Map1_Medium_1", SlotTypes.Medium, Floors.Ground, 1, new Pose(0, 0, 10, 0, 90, 0));
    private static readonly GameSpot DoorSpot = new("Map1_Door_1", SlotTypes.Door, Floors.Ground, 0, new Pose(-9, 0, -9, 0, 0, 0));

    private readonly Editor _editor = new(new FloorLayout(Homes.WageSlave), new[] { SmallSpot, OtherSmall, LockedSpot, DoorSpot }, null, name => name == LockedSpot.Name);

    private readonly DragControl _drag;

    public DragTests() => _drag = new DragControl(_editor);

    private Pose PoseOf(string name) => _editor.AllSpots.First(spot => spot.Name == name).Pose;

    /// <summary>Presses on a spot at floor point (x, z) and pulls the mouse far enough to start a drag, without aiming yet.</summary>
    private Outcome? StartDrag(string spot, double x, double z)
    {
        _drag.Press(spot, 100, 100, x, z);

        return _drag.Move(100 + DragControl.Threshold, 100, x, 0, z, 0, false);
    }

    private void DragTo(double x, double z, bool snap = false) => _drag.Move(300, 300, x, 0, z, Floors.Ground, snap);

    [Fact]
    public void A_spot_grabbed_near_its_edge_keeps_that_point_under_the_mouse()
    {
        Assert.Equal(Outcome.Unchanged(Texts.Keys.Dragging), StartDrag(SmallSpot.Name, 0.4, 0.3));

        DragTo(2.4, 1.3);

        Assert.True(_drag.IsDragging);
        Assert.Equal(new Pose(2, 0, 1, 0, 90, 0), _editor.Hand!.Aimed!.Pose);

        Assert.Equal(Outcome.Changed(Texts.Keys.Moved), _drag.Release());
        Assert.Equal(2, PoseOf(SmallSpot.Name).X, 9);
        Assert.Equal(1, PoseOf(SmallSpot.Name).Z, 9);
        Assert.Equal(SmallSpot.Name, _editor.Selected);
        Assert.IsType<ClickMode.Picking>(_editor.Mode);
    }

    [Fact]
    public void A_whole_drag_is_one_undo_step_and_redo_puts_it_back()
    {
        StartDrag(SmallSpot.Name, 0, 0);
        DragTo(1, 0);
        DragTo(2, 0);
        DragTo(3, 1);
        _drag.Release();

        Assert.Equal(Outcome.Changed(Texts.Keys.Undone), _editor.Undo());
        Assert.Equal(SmallSpot.Pose, PoseOf(SmallSpot.Name));
        Assert.False(_editor.Layout.CanUndo);

        Assert.Equal(Outcome.Changed(Texts.Keys.Redone), _editor.Redo());
        Assert.Equal(new Pose(3, 0, 1, 0, 90, 0), PoseOf(SmallSpot.Name));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.NothingToRedo), _editor.Redo());
    }

    [Fact]
    public void Esc_during_a_drag_puts_the_spot_back_and_changes_nothing()
    {
        StartDrag(SmallSpot.Name, 0, 0);
        DragTo(3, 1);
        _editor.Turn(1);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.ClickToSelect), _drag.Escape());
        Assert.False(_drag.IsDragging);
        Assert.Null(_editor.Hand);
        Assert.IsType<ClickMode.Picking>(_editor.Mode);
        Assert.Equal(SmallSpot.Pose, PoseOf(SmallSpot.Name));
        Assert.Empty(_editor.Layout.Spots);
        Assert.False(_editor.Layout.CanUndo);
        Assert.Null(_drag.Release());
    }

    [Fact]
    public void A_drop_onto_a_locked_spot_keeps_the_spot_in_the_hand_and_says_why()
    {
        StartDrag(SmallSpot.Name, 0, 0);
        DragTo(0, 10);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.OnLocked), _drag.Release());
        Assert.NotNull(_editor.Hand);
        Assert.Equal(new ClickMode.Placing(null), _editor.Mode);
        Assert.Empty(_editor.Layout.Spots);

        Assert.True(_editor.ClickFloor(2, 0, 2, Floors.Ground).IsChanged);
        Assert.Equal(new Pose(2, 0, 2, 0, 90, 0), PoseOf(SmallSpot.Name));
    }

    [Fact]
    public void A_drop_over_an_open_spot_is_placed_with_a_warning()
    {
        StartDrag(SmallSpot.Name, 0, 0);
        DragTo(8, 0);

        Assert.Equal(Outcome.Changed(Texts.Keys.MovedOverlapping), _drag.Release());
        Assert.Equal(8, PoseOf(SmallSpot.Name).X, 9);
    }

    [Fact]
    public void A_press_that_hardly_moves_is_a_click_and_never_takes_the_spot()
    {
        _drag.Press(SmallSpot.Name, 100, 100, 0, 0);

        Assert.True(_drag.IsHoldingCamera);
        Assert.Null(_drag.Move(110, 105, 3, 0, 1, Floors.Ground, false));
        Assert.False(_drag.IsDragging);
        Assert.Null(_editor.Hand);
        Assert.Null(_drag.Release());
        Assert.False(_drag.IsHoldingCamera);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.Selected), _editor.ClickSpot(SmallSpot.Name));
        Assert.Equal(SmallSpot.Pose, PoseOf(SmallSpot.Name));
        Assert.Empty(_editor.Layout.Spots);
    }

    [Fact]
    public void A_press_on_a_door_or_on_nothing_never_starts_a_drag()
    {
        _drag.Press(null, 100, 100, 0, 0);
        Assert.False(_drag.IsHoldingCamera);

        _drag.Press(DoorSpot.Name, 100, 100, 0, 0);
        Assert.Null(_drag.Move(400, 400, 3, 0, 1, Floors.Ground, false));
        Assert.Null(_editor.Hand);
    }

    [Fact]
    public void Turning_the_drag_setting_off_and_on_takes_effect_on_the_next_press()
    {
        _drag.IsEnabled = false;

        Assert.Null(StartDrag(SmallSpot.Name, 0, 0));
        Assert.Null(_editor.Hand);

        _drag.IsEnabled = true;

        Assert.Equal(Outcome.Unchanged(Texts.Keys.Dragging), StartDrag(SmallSpot.Name, 0, 0));
        Assert.NotNull(_editor.Hand);
    }

    [Fact]
    public void Turning_while_adding_turns_the_new_spot_and_leaves_the_selected_one_alone()
    {
        _editor.ClickSpot(SmallSpot.Name);
        _editor.Add(SlotTypes.Small);
        _editor.Aim(2, 0, 3, Floors.Ground, false);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.HandTurned), _editor.Turn(1));
        Assert.Equal(Outcome.Unchanged(Texts.Keys.HandMoved), _editor.Nudge(NudgeDirection.Up, 0, 1));
        Assert.Equal(SmallSpot.Pose, PoseOf(SmallSpot.Name));
        Assert.Empty(_editor.Layout.Spots);

        var turn = Nudge.Turns[_editor.Step];

        Assert.Equal(Outcome.Changed(Texts.Keys.Added), _editor.Drop());
        Assert.Equal(Pose.Angle(90 + turn), PoseOf(_editor.Selected!).Ry, 9);
        Assert.Equal(SmallSpot.Pose, PoseOf(SmallSpot.Name));
    }

    [Fact]
    public void Nudging_while_dragging_moves_the_spot_in_the_hand_and_no_other()
    {
        _editor.ClickSpot(OtherSmall.Name);
        StartDrag(SmallSpot.Name, 0, 0);
        DragTo(2, 2);

        var (dx, _, dz) = Nudge.Delta(NudgeDirection.Right, _editor.Step, 0, 1);

        Assert.Equal(Outcome.Unchanged(Texts.Keys.HandMoved), _editor.Nudge(NudgeDirection.Right, 0, 1));
        _drag.Release();

        Assert.Equal(OtherSmall.Pose, PoseOf(OtherSmall.Name));
        Assert.Equal(2 + dx, PoseOf(SmallSpot.Name).X, 9);
        Assert.Equal(2 + dz, PoseOf(SmallSpot.Name).Z, 9);
    }

    [Fact]
    public void The_snap_settings_change_how_near_a_dragged_spot_must_come_to_line_up()
    {
        var a = new GameSpot("Map1_Small_1", SlotTypes.Small, Floors.Ground, 1, new Pose(0, 0, 0, 0, 0, 0));
        var b = new GameSpot("Map1_Small_2", SlotTypes.Small, Floors.Ground, 1, new Pose(5, 0, 0, 0, 0, 0));
        var footprint = FloorDump.FootprintOf(SlotTypes.Small);
        var touching = footprint.MaxX + Align.SpotGap - footprint.MinX;
        var rawX = touching + 0.3;

        double DroppedX(SnapSettings settings)
        {
            var editor = new Editor(new FloorLayout(Homes.WageSlave), new[] { a, b }) { Snapping = settings };
            var drag = new DragControl(editor);

            drag.Press(b.Name, 0, 0, 5, 0);
            drag.Move(100, 0, rawX, 0, 0, Floors.Ground, true);

            return editor.Hand!.Aimed!.Pose.X;
        }

        Assert.Equal(rawX, DroppedX(new SnapSettings(0, 0)), 9);
        Assert.Equal(touching, DroppedX(new SnapSettings(0.5, 0.6)), 9);
    }
}

/// <summary>The outline of the spot in the hand is drawn again when the camera moves, not only when the mouse does.</summary>
public class PreviewWatchTests
{
    private static PreviewInput Input(double cameraX, double dx = 0) => new(new SurfaceRay(cameraX, 10, 0, dx, -1, 0), false);

    [Fact]
    public void A_camera_move_under_a_still_mouse_draws_the_outline_again()
    {
        var watch = new PreviewWatch();

        Assert.True(watch.IsDue(Input(0)));
        Assert.False(watch.IsDue(Input(0)));
        Assert.True(watch.IsDue(Input(1)));
        Assert.True(watch.IsDue(Input(1, 0.2)));
        Assert.True(watch.IsDue(Input(1, 0.2) with { IsFree = true }));
    }

    [Fact]
    public void Invalidate_draws_again_on_the_same_input()
    {
        var watch = new PreviewWatch();

        watch.IsDue(Input(0));
        watch.Invalidate();

        Assert.True(watch.IsDue(Input(0)));
    }
}

/// <summary>The panel gets the whole view once, then only the parts that changed.</summary>
public class PanelDeltaTests
{
    [Fact]
    public void Only_changed_parts_are_sent_after_the_first_view()
    {
        var delta = new PanelDelta();

        Assert.Equal(("{\"a\":1,\"b\":[2]}", true), delta.Next("{\"a\":1,\"b\":[2]}"));
        Assert.Null(delta.Next("{\"a\":1,\"b\":[2]}"));
        Assert.Equal(("{\"b\":[3]}", false), delta.Next("{\"a\":1,\"b\":[3]}"));
        Assert.Equal(("{\"c\":true,\"a\":null}", false), delta.Next("{\"b\":[3],\"c\":true}"));
    }

    [Fact]
    public void A_closed_panel_and_a_reloaded_page_get_the_whole_view_again()
    {
        var delta = new PanelDelta();

        delta.Next("{\"a\":1}");
        Assert.Equal(((string?)null, true), delta.Next(null));
        Assert.Null(delta.Next(null));
        Assert.Equal(("{\"a\":1}", true), delta.Next("{\"a\":1}"));

        delta.Forget();

        Assert.Equal(("{\"a\":1}", true), delta.Next("{\"a\":1}"));
    }
}

/// <summary>The stock cabinets Floor Plan marks itself hang on walls, and keep that mark whatever another mod says.</summary>
public class StockMarksTests
{
    [Theory]
    [InlineData(80068)]
    [InlineData(80081)]
    [InlineData(80083)]
    [InlineData(80084)]
    public void Each_stock_cabinet_is_offered_walls_and_no_floor(int id)
    {
        var marks = new PieceMarks();
        var log = new List<string>();

        Assert.Equal(4, marks.Read(StockMarks.Mod, StockMarks.Pieces, log.Add));
        marks.Read("Other", () => new Dictionary<int, string> { [id] = "floor" }, log.Add);

        var surfaces = MoveRules.FreeSurfaces(id, SlotTypes.Medium, false, marks.Of(id));

        Assert.Equal(SurfaceSet.Wall, surfaces);
        Assert.False(surfaces.Has(Surface.Floor));
        Assert.Equal(SlotTypes.Wall, MoveRules.FreeSpotType(SlotTypes.Medium, Surface.Wall));
        Assert.Contains(log, line => line.Contains("Other") && line.Contains(StockMarks.Mod));
    }
}
