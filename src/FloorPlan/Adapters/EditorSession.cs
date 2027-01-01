using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using ExiledToolkit.Kit;
using ExiledToolkit.Web;
using FloorPlan.Core;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>The editor's keys, each KeyCode.None when unbound.</summary>
internal sealed record EditorKeys(
    KeyCode Left, KeyCode Right, KeyCode Forward, KeyCode Back, KeyCode Up, KeyCode Down, KeyCode TurnLeft, KeyCode TurnRight, KeyCode Undo,
    KeyCode SlideLeft = KeyCode.None, KeyCode SlideRight = KeyCode.None, KeyCode SlideAway = KeyCode.None, KeyCode SlideNear = KeyCode.None, KeyCode PlaceFreely = KeyCode.None, KeyCode Redo = KeyCode.None)
{
    public static readonly EditorKeys None = new(KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None);
}

/// <summary>
/// Runs the editor frame by frame: the panel on the Layout screen, the clicks the editor catches, its keys, the spot
/// boxes it draws and the layout files it saves. Each home keeps its layout, with its undo steps, for as long as the
/// game runs.
/// </summary>
internal sealed class EditorSession
{
    private static readonly Func<bool> IsTyping = () => ExiledToolkit.Typing.IsActive;

    private readonly GameHome _game;
    private readonly WebPage _page;
    private readonly PageMailbox _inbox;
    private readonly LayoutStore _store;
    private readonly PresetStore _presets;
    private readonly Ghosts _ghosts;
    private readonly Action<string> _log;
    private readonly Dictionary<string, FloorLayout> _layouts;
    private readonly LiveSpots _live;
    private readonly FurnitureFixer _fixer;
    private readonly SpotLocks _locks;
    private readonly HashSet<int> _seenViewFloors = new();
    private readonly HashSet<string> _seenOtherSpots = new();

    private readonly WebKeyboard _keyboard = new();
    private readonly PieceCarry _carry;
    private readonly PreviewWatch _previewWatch = new();
    private readonly KeyRepeats _repeats = new();
    private readonly PanelDelta _panel = new();
    private readonly PieceBounds _bounds;
    private readonly PathSession _paths;
    private PathReport? _shownPaths;
    private PieceSize? _carrySize;

    private bool _isEnabled = true;
    private bool _isUninstalling;
    private EditorKeys _keys = EditorKeys.None;
    private WalkSettings _walk = WalkSettings.Default;
    private int _narrowGaps;
    private bool _wasInLayout;
    private Home? _home;
    private Editor? _editor;
    private string _note = Texts.Keys.ClickToSelect;
    private int _viewFloor = -1;
    private bool _isViewDirty;
    private bool _areBoxesDirty;
    private bool _isFixPending;
    private bool _snap = true;
    private bool _hasPreview;
    private bool _isPreviewDirty;
    private bool _isBuyingOn;
    private List<string> _presetNames = new();
    private string? _pickedPreset;
    private DragControl? _drag;
    private HomeWalls? _walls;
    private bool _isDragOn = true;
    private SnapSettings _snapping = SnapSettings.Default;

    public EditorSession(GameHome game, WebPage page, PageMailbox inbox, LayoutStore store, PresetStore presets, Ghosts ghosts, Dictionary<string, FloorLayout> layouts, LiveSpots live, FurnitureFixer fixer, SpotLocks locks, PieceBounds bounds, PathSession paths, Action<string> log)
    {
        _paths = paths;
        _paths.ReportChanged += report =>
        {
            _shownPaths = report;
            _areBoxesDirty = true;
        };
        _locks = locks;
        _layouts = layouts;
        _live = live;
        _fixer = fixer;
        _game = game;
        _page = page;
        _inbox = inbox;
        _store = store;
        _presets = presets;
        _ghosts = ghosts;
        _log = log;
        _carry = new PieceCarry(log);
        _bounds = bounds;
    }

    /// <summary>Called on the main thread at start and after each change of the Enabled setting.</summary>
    public void UseEnabled(bool isEnabled)
    {
        _isEnabled = isEnabled;
        _isViewDirty = true;
    }

    /// <summary>
    /// Called on the main thread at start and after each change of the UninstallPrep setting. While it is on, the game's
    /// own spots are back, the editor is hidden, and the loaded home's furniture is put right for them: moved spots take
    /// their furniture back, and what is on a new spot or no longer fits is sent away. Turning it off puts the layouts
    /// back; the furniture stays where it went.
    /// </summary>
    public void UseUninstallPrep(bool isOn)
    {
        if (isOn == _isUninstalling) return;

        _isUninstalling = isOn;
        _isViewDirty = true;
        _live.UseLayouts(!isOn);
        _isFixPending = isOn;
        _log(isOn ? "Uninstall prep is on: the default spots are back, and furniture is put right once a home is loaded" : "Uninstall prep is off: the layouts are back");
    }

    public void UseKeys(EditorKeys keys) => _keys = keys;

    /// <summary>How many times a second a held move or turn key acts. 0 acts once per press.</summary>
    public void UseRepeat(double perSecond) => _repeats.PerSecond = perSecond;

    /// <summary>Called on the main thread at start and after each change of the BuyInEditor setting.</summary>
    public void UseBuying(bool isBuyingOn)
    {
        _isBuyingOn = isBuyingOn;
        _isViewDirty = true;
    }

    /// <summary>Which spots are locked changed (the AllFree setting): the boxes and the panel are drawn again.</summary>
    public void LocksChanged()
    {
        _areBoxesDirty = true;
        _isViewDirty = true;
    }

    /// <summary>Saves the Snap setting when the panel's Snap button is clicked; the setting then calls UseSnap.</summary>
    public Action<bool> SaveSnap { get; set; } = _ => { };

    /// <summary>Called on the main thread at start and after each change of the Snap setting.</summary>
    public void UseSnap(bool snap)
    {
        _snap = snap;
        _isViewDirty = true;
        _isPreviewDirty = true;
    }

    /// <summary>Called on the main thread at start and after each change of the grid settings.</summary>
    public void UseWalk(WalkSettings walk)
    {
        _walk = walk;
        _areBoxesDirty = true;
    }

    /// <summary>Called on the main thread at start and after each change of the Drag to move setting.</summary>
    public void UseDrag(bool isOn)
    {
        _isDragOn = isOn;

        if (_drag != null) _drag.IsEnabled = isOn;
    }

    /// <summary>Called on the main thread at start and after each change of the snap distances.</summary>
    public void UseSnapping(SnapSettings snapping)
    {
        _snapping = snapping;

        if (_editor != null) _editor.Snapping = snapping;

        _previewWatch.Invalidate();
    }

    /// <summary>Writes every layout save that waits. For quitting the game.</summary>
    public void Flush() => _store.Flush();

    /// <summary>The piece being placed anywhere. Its buttons are on this session's panel while the editor is closed.</summary>
    public PlacingSession? Placing { get; private set; }

    public void UsePlacing(PlacingSession placing)
    {
        Placing = placing;
        placing.Changed += () => _isViewDirty = true;
    }

    public void Update()
    {
        while (_inbox.TryTake(out var message)) Handle(PageCommand.Parse(message));

        KeepLive();
        Tick();

        var isInLayout = _isEnabled && !_isUninstalling && _game.IsInLayout();

        if (!isInLayout)
        {
            if (_wasInLayout) LeaveLayout();
        }
        else
        {
            if (!_wasInLayout) EnterLayout();

            WatchViewFloor();

            if (_editor is { } editor && _drag is { } drag) Pointer(editor, drag);

            while (ClickCatcher.TryTake(out var click)) Click(click);

            if (_editor != null) Keys();
            if (_isViewDirty) ShowPanel();
            if (_areBoxesDirty) DrawBoxes();

            Preview();
        }

        _page.KeepInstalled(Time.unscaledTime);
    }

    /// <summary>Per frame work that only runs while something waits for it: a layout file to write, a draft to check for blocked paths.</summary>
    private void Tick()
    {
        if (_store.IsWaiting) _store.Tick(Time.unscaledTimeAsDouble);

        _paths.Tick();
    }

    /// <summary>
    /// The mouse on the world while the editor is open: a press on a spot and a move past the game's click distance
    /// drags it, and letting go drops it. A press that hardly moved is left to the game, which reports it as a click.
    /// The camera keeps still from the press to the release.
    /// </summary>
    private void Pointer(Editor editor, DragControl drag)
    {
        var state = ClickCatcher.Poll();

        if (state != PointerState.None)
        {
            var mouse = Input.mousePosition;
            var floor = ClickCatcher.FloorUnder(mouse);
            var hasRay = ClickCatcher.TryRay(mouse, out var ray);

            if (state == PointerState.Pressed && hasRay) drag.Press(ClickCatcher.SpotUnder(mouse), mouse.x, mouse.y, floor?.Point.X, floor?.Point.Z, ray);

            if (state == PointerState.Held && hasRay && drag.Move(mouse.x, mouse.y, ray, floor, _viewFloor, IsSnapping()) is { } started)
            {
                Apply(started);
                StartCarry(editor);
            }

            if (state == PointerState.Released && drag.Release() is { } dropped)
            {
                Apply(dropped);

                // A short drag can still reach the game as a click on the spot; it is not one.
                ClickCatcher.Clear();
            }
        }

        ClickCatcher.IsHoldingCamera = drag.IsHoldingCamera;
    }

    /// <summary>
    /// The real model of the furniture on the dragged spot follows the mouse, if there is furniture on it, with an outline
    /// as big as the piece itself. It is measured where it stands, before it moves.
    /// </summary>
    private void StartCarry(Editor editor)
    {
        _carrySize = null;

        if (editor.Hand is not { IsDrag: true, Name: { } name, Type: var type }) return;
        if (SpotPieces.On(name, _log) is not { } piece || !_carry.Begin(piece.Id)) return;

        _carrySize = _bounds.Measure(piece.ConfigId, type, _carry.Model);
    }

    /// <summary>The carry is over: the outline goes with it.</summary>
    private void StopOutline()
    {
        if (_carrySize == null) return;

        _carrySize = null;
        _ghosts.HideOutline();
    }

    private void EnterLayout()
    {
        _wasInLayout = true;
        _home = Homes.Find(_game.HomeId());
        _isViewDirty = true;

        // The cat (PlayerSelect 5) has no furniture spots, so Floor Plan has nothing to show there.
        if (_home == null) _log($"Layout opened in a home Floor Plan doesn't know (home id {_game.HomeId()}), so the panel stays hidden");
    }

    private void LeaveLayout()
    {
        _wasInLayout = false;
        _keyboard.Release();
        CloseEditor();
        Show(null);
    }

    private void Handle(PageCommand command)
    {
        if (command is PageCommand.NoScript)
        {
            _panel.Forget();
            _page.Install();

            return;
        }

        if (command is PageCommand.Focus focus)
        {
            if (focus.IsTyping && _wasInLayout) _keyboard.Claim();
            else _keyboard.Release();

            return;
        }

        if (command is PageCommand.Ready)
        {
            _keyboard.Release();
            _panel.Forget();
            _isViewDirty = true;

            return;
        }

        if (command is PageCommand.Unknown unknown)
        {
            if (unknown.Text.Length > 0) _log("page: " + unknown.Text.Replace(PageCommand.Prefix, ""));

            return;
        }

        if (!_wasInLayout) return;

        if (command is PageCommand.Toggle)
        {
            if (_editor == null) OpenEditor();
            else CloseEditor();

            _isViewDirty = true;

            return;
        }

        if (_editor is not { } editor)
        {
            Placing?.Handle(command);

            return;
        }

        var (x, z) = GameHome.CameraForward();

        Apply(command switch
        {
            PageCommand.Add add => editor.Add(add.Type),
            PageCommand.Move => editor.Move(),
            PageCommand.Cancel => editor.Cancel(),
            PageCommand.Step step => Stepped(editor, step.Index, _note),
            PageCommand.Nudge nudge => editor.Nudge(nudge.Direction, x, z),
            PageCommand.Turn turn => editor.Turn(turn.Direction),
            PageCommand.Size size => editor.Resize(size.Type),
            PageCommand.Delete => editor.Delete(),
            PageCommand.Slide slide => editor.Slide(slide.Direction, x, z),
            PageCommand.Beside beside => editor.AddBeside(beside.Side, x, z, _walk.MinGap > 0 ? _walk.MinGap : WalkGaps.DefaultMinGap),
            PageCommand.Align => editor.StartAlign(),
            PageCommand.Check => Check(editor),
            PageCommand.Next => editor.NextProblem(),
            PageCommand.Snap => ToggleSnap(!_snap),
            PageCommand.Undo => editor.Undo(),
            PageCommand.Redo => editor.Redo(),
            PageCommand.PutBack => PutBack(editor),
            PageCommand.ResetAll => ResetAll(editor),
            PageCommand.Buy => Buy(editor),
            PageCommand.Deselect => editor.Deselect(),
            PageCommand.PresetPick pick => PickPreset(pick.Name),
            PageCommand.PresetLoad => LoadPreset(editor),
            PageCommand.PresetUpdate => UpdatePreset(editor),
            PageCommand.PresetNew made => NewPreset(editor, made.Name),
            _ => Outcome.Unchanged(_note),
        });
    }

    /// <summary>Learns the talent that opens the selected spot, then shows its box the way the game shows an open spot's.</summary>
    private Outcome Buy(Editor editor)
    {
        if (!_isBuyingOn || editor.Selected is not { } name || !editor.IsGameSpot(name)) return Outcome.Unchanged(Texts.Keys.NotBuyable);

        var note = _locks.Buy(name);

        UnlockPatches.Refresh();

        return Outcome.Unchanged(note);
    }

    private Outcome ResetAll(Editor editor)
    {
        var (added, changed) = (editor.Layout.NewCount, editor.Layout.ChangedCount);
        var outcome = editor.ResetAll();

        if (outcome.IsChanged) _log($"reset all in {editor.Layout.Home.English}: {added} new spot(s) removed, {changed} changed spot(s) back to default");

        return outcome;
    }

    /// <summary>The Check floor button, with what the path check found when it has a report on the floor in view.</summary>
    private Outcome Check(Editor editor)
    {
        var map = Floors.IsKnown(_viewFloor) ? _viewFloor : editor.Current?.Map ?? 0;

        return editor.Check(map, _walk.MinGap, _paths.LatestFloor?.Map == map ? _paths.Problems() : null);
    }

    /// <summary>The Put back button: the furniture on the selected spot goes back to where the game first put it.</summary>
    private Outcome PutBack(Editor editor)
    {
        if (editor.Selected is not { } name || SpotPieces.On(name, _log) is not { } piece) return Outcome.Unchanged(Texts.Keys.PutBackNoFirst);

        return Outcome.Unchanged(_fixer.PutBack(piece.Id) switch
        {
            PutBackResult.Allowed or PutBackResult.AlreadyThere => Texts.Keys.PutBack,
            PutBackResult.Taken => Texts.Keys.PutBackTaken,
            PutBackResult.Busy => Texts.Keys.PutBackBusy,
            PutBackResult.Failed => Texts.Keys.PutBackFailed,
            _ => Texts.Keys.PutBackNoFirst,
        });
    }

    /// <summary>Whether the furniture on the selected spot can be sent back to a first place it is not on now.</summary>
    private bool CanPutBack()
    {
        if (_editor?.Selected is not { } name || SpotPieces.On(name, _log) is not { } piece) return false;

        return _fixer.CanPutBack(piece.Id) is not (PutBackResult.NoFirstPlace or PutBackResult.AlreadyThere);
    }

    private Outcome PickPreset(string name)
    {
        _pickedPreset = Presets.Find(_presetNames, name);

        return Outcome.Unchanged(_pickedPreset == null ? Texts.Keys.PresetPickFirst : Texts.Keys.PresetPicked);
    }

    /// <summary>Loads the picked preset into the layout. Apply then saves it and puts it in the game like any other edit.</summary>
    private Outcome LoadPreset(Editor editor)
    {
        if (_pickedPreset is not { } name) return Outcome.Unchanged(Texts.Keys.PresetPickFirst);
        if (_presets.Read(editor.Layout.Home, name) is not { } spots) return Outcome.Unchanged(Texts.Keys.PresetUnreadable);

        var outcome = editor.LoadPreset(spots);

        _log($"preset {name} loaded for {editor.Layout.Home.English}: {editor.Layout.NewCount} new and {editor.Layout.ChangedCount} changed, {spots.Count - editor.Layout.Spots.Count} left out");

        return outcome;
    }

    private Outcome UpdatePreset(Editor editor)
    {
        if (_pickedPreset is not { } name) return Outcome.Unchanged(Texts.Keys.PresetPickFirst);

        return Outcome.Unchanged(_presets.Save(editor.Layout, name) ? Texts.Keys.PresetUpdated : Texts.Keys.PresetNotSaved);
    }

    private Outcome NewPreset(Editor editor, string typed)
    {
        var (name, note) = Presets.CheckNew(typed, _presetNames);

        if (name == null) return Outcome.Unchanged(note);
        if (!_presets.Save(editor.Layout, name)) return Outcome.Unchanged(Texts.Keys.PresetNotSaved);

        _presetNames = _presets.Names(editor.Layout.Home);
        _pickedPreset = Presets.Find(_presetNames, name);

        return Outcome.Unchanged(note);
    }

    private Outcome ToggleSnap(bool snap)
    {
        SaveSnap(snap);
        UseSnap(snap);

        return Outcome.Unchanged(snap ? Texts.Keys.SnapOn : Texts.Keys.SnapOff);
    }

    private static Outcome Stepped(Editor editor, int index, string note)
    {
        editor.ChangeStep(index);

        return Outcome.Unchanged(note);
    }

    private void OpenEditor()
    {
        if (_home is not { } home) return;

        var spots = _game.ReadSpots(_live);

        if (spots == null)
        {
            _log("the editor could not open: no spots found in the loaded home");

            return;
        }

        if (!_layouts.TryGetValue(home.Key, out var layout)) _layouts[home.Key] = layout = _store.Load(home);

        var walls = new HomeWalls(spots, _log);

        _walls = walls;

        // Before anything moves: the path check compares the draft with the home as it is now.
        _shownPaths = null;
        _paths.Open(walls);
        _editor = new Editor(layout, spots, new Surroundings(_ghosts.FootprintOf, walls.WallsOf) { WallSetOf = walls.SetOf }, _locks.IsLocked) { Snapping = _snapping };
        _drag = new DragControl(_editor) { IsEnabled = _isDragOn };
        _presetNames = _presets.Names(home);
        _pickedPreset = Presets.Find(_presetNames, _pickedPreset);
        _note = Texts.Keys.ClickToSelect;
        _areBoxesDirty = true;
        ClickCatcher.Clear();
        ClickCatcher.IsCatching = true;
        _log($"editor opened for {home.English}: {spots.Count} game spots, {layout.NewCount} new and {layout.ChangedCount} changed in the layout");
    }

    private void CloseEditor()
    {
        if (_editor == null) return;

        _editor = null;
        _drag = null;
        _paths.Close();
        _shownPaths = null;
        _walls = null;
        _carry.PutBack();
        StopOutline();
        ClickCatcher.IsHoldingCamera = false;
        ClickCatcher.IsCatching = false;
        ClickCatcher.Clear();
        _ghosts.Clear();
        _isViewDirty = true;

        // Done: the spots are as saved, so what no longer fits its spot is sent away now.
        _live.Apply();
        _fixer.Fix(true);

        if (!_store.Flush()) _log("a layout file could not be saved on Done; it is tried again later");
    }

    /// <summary>Called when the Layout screen opens. The furniture is checked on the next frame, once the screen is up.</summary>
    public void LayoutShown() => _isFixPending |= _live.LayoutShown();

    /// <summary>
    /// Keeps the spots in the game, and after a game is loaded puts its furniture right once the home's spots are in
    /// place: a home saved with spots that have changed since loads its furniture where the spots were.
    /// </summary>
    private void KeepLive()
    {
        if (LoadHook.TryTake())
        {
            _live.Loaded();
            _paths.Close();
            _shownPaths = null;
            _isFixPending = true;
        }

        _live.Tick();

        if (!_isFixPending || !_live.IsHomeReady) return;

        _isFixPending = false;

        // First, so a lamp on a spot Floor Plan added goes home and isn't packed up: without the mod no spot takes its
        // package. Again after, because the fix can clear the spot a crate first stood on.
        if (_isUninstalling) _fixer.SendFixturesBack();

        // While the player edits spots nothing is sent away: Done does that.
        _fixer.Fix(_isUninstalling || _editor == null);

        if (_isUninstalling) _fixer.SendFixturesBack();
    }

    private void Click(WorldClick click)
    {
        if (_keyboard.IsClaimed) _page.Call("stopTyping()");
        if (_editor is not { } editor) return;

        if (editor.Mode is ClickMode.Placing)
        {
            Apply(editor.Click(click.Ray, click.Floor, _viewFloor, IsSnapping()));

            return;
        }

        if (editor.Mode is ClickMode.Aligning)
        {
            Apply(click.Spot == null ? Outcome.Unchanged(Texts.Keys.AlignClickSpot) : editor.ClickSpot(click.Spot));

            return;
        }

        var outcome = click.Spot == null ? editor.Deselect() : editor.ClickSpot(click.Spot);

        if (outcome.Note is Texts.Keys.PackageBankSpot or Texts.Keys.UnknownSpot && _seenOtherSpots.Add(click.Spot!)) _log($"clicked {click.Spot}, a spot Floor Plan can't change, at {click.Floor?.ToString() ?? "no floor under it"} on floor {_viewFloor}");

        Apply(outcome);
    }

    private void Keys()
    {
        var keys = _keys;

        // Escape lets go of what is in the hand and puts it back. Nothing is saved.
        if (_editor is { Hand: not null } && _drag is { } drag && Pressed(KeyCode.Escape)) Apply(drag.Escape());

        RepeatNudge(keys.Left, NudgeDirection.Left);
        RepeatNudge(keys.Right, NudgeDirection.Right);
        RepeatNudge(keys.Forward, NudgeDirection.Forward);
        RepeatNudge(keys.Back, NudgeDirection.Back);
        RepeatNudge(keys.Up, NudgeDirection.Up);
        RepeatNudge(keys.Down, NudgeDirection.Down);
        RepeatTurn(keys.TurnLeft, -1);
        RepeatTurn(keys.TurnRight, 1);
        if (Pressed(keys.Undo)) Handle(new PageCommand.Undo());
        if (Pressed(keys.Redo)) Handle(new PageCommand.Redo());
        if (Pressed(keys.SlideLeft)) Handle(new PageCommand.Slide(NudgeDirection.Left));
        if (Pressed(keys.SlideRight)) Handle(new PageCommand.Slide(NudgeDirection.Right));
        if (Pressed(keys.SlideAway)) Handle(new PageCommand.Slide(NudgeDirection.Forward));
        if (Pressed(keys.SlideNear)) Handle(new PageCommand.Slide(NudgeDirection.Back));
    }

    /// <summary>Snapping is on unless the Place freely key is held (and the player is not typing).</summary>
    public bool IsSnapping()
    {
        return _snap && !IsPlacingFreely();
    }

    /// <summary>Whether the Place freely key is held (and the player is not typing).</summary>
    public bool IsPlacingFreely()
    {
        var key = _keys.PlaceFreely;

        return key != KeyCode.None && Input.GetKey(key) && !IsTyping();
    }

    /// <summary>
    /// While a spot is being placed, shows where a click or a drop would put it. Drawn again only when the ray from the
    /// camera through the mouse changes (the mouse or the camera moved), the Place freely key changes or the boxes were
    /// drawn again. A carried piece's model follows the outline.
    /// </summary>
    private void Preview()
    {
        if (_editor is not { Mode: ClickMode.Placing } editor)
        {
            if (_hasPreview)
            {
                _ghosts.ShowPreview(null);
                _ghosts.HideOutline();
            }

            _hasPreview = false;
            _previewWatch.Invalidate();

            return;
        }

        var mouse = Input.mousePosition;
        var isFree = !IsSnapping();
        var hasRay = ClickCatcher.TryRay(mouse, out var ray);
        var isDue = _previewWatch.IsDue(new PreviewInput(hasRay ? ray : default, isFree));

        if (_hasPreview && !_isPreviewDirty && !isDue) return;

        _isPreviewDirty = false;
        _hasPreview = true;

        // Off every surface the spot stays where it was last aimed.
        var place = (hasRay ? editor.Aim(ray, ClickCatcher.FloorUnder(mouse), _viewFloor, !isFree) : null) ?? editor.Hand?.Aimed;

        _ghosts.ShowPreview(place);

        if (place == null)
        {
            _ghosts.HideOutline();

            return;
        }

        var isAllowed = place.Problem == AimProblem.None;

        if (_carry.IsCarrying) _carry.MoveTo(place.Pose);

        // A red outline says it can't go there, for an empty spot too.
        if (_carry.IsCarrying && _carrySize is { } size) _ghosts.ShowOutline(place.Pose, size, isAllowed);
        else if (!isAllowed) _ghosts.ShowOutline(place.Pose, PieceSize.OfType(place.Type), false);
        else _ghosts.HideOutline();
    }

    /// <summary>
    /// The Hotkey rule written out. This runs for several keys every frame the editor is open, and a lambda capturing
    /// the key would allocate each time.
    /// </summary>
    private static bool Pressed(KeyCode key) => key != KeyCode.None && Input.GetKeyDown(key) && !IsTyping();

    /// <summary>Moves the selected spot when the key is pressed, and again and again while it is held.</summary>
    private void RepeatNudge(KeyCode key, NudgeDirection direction)
    {
        if (!_repeats.Fires(key, IsTyping()) || !_wasInLayout || _editor is not { } editor) return;

        var (x, z) = GameHome.CameraForward();

        Apply(editor.Nudge(direction, x, z, isRepeat: !Input.GetKeyDown(key)));
    }

    /// <summary>Turns it the same way.</summary>
    private void RepeatTurn(KeyCode key, int direction)
    {
        if (_repeats.Fires(key, IsTyping()) && _wasInLayout && _editor is { } editor) Apply(editor.Turn(direction, isRepeat: !Input.GetKeyDown(key)));
    }

    /// <summary>Saves a layout that changed outside the editor.</summary>
    public void SaveSoon(FloorLayout layout) => _store.SaveSoon(layout, Time.unscaledTimeAsDouble);

    private void Apply(Outcome outcome)
    {
        _note = outcome.Note;
        _isViewDirty = true;
        _areBoxesDirty = true;

        EndCarry(outcome);

        if (!outcome.IsChanged || _editor == null) return;

        // Saved a moment later, so a run of edits writes the file once. Done, leaving and quitting write it at once.
        _store.SaveSoon(_editor.Layout, Time.unscaledTimeAsDouble);

        // The game takes the change at once; furniture moves with its spot, and is only sent away on Done.
        _live.Apply();
        _fixer.Fix(false);
    }

    /// <summary>
    /// Once the hand is empty, a carried model stays where it was dropped when the layout changed, and goes back to where
    /// it stood when the drag was cancelled.
    /// </summary>
    private void EndCarry(Outcome outcome)
    {
        if (!_carry.IsCarrying || _editor?.Hand != null) return;

        if (outcome.IsChanged) _carry.Drop();
        else _carry.PutBack();

        StopOutline();
    }

    /// <summary>The floor in view decides which boxes show. Its values are logged once each, so a floor the mod reads wrong shows in the log.</summary>
    private void WatchViewFloor()
    {
        var floor = _game.ViewFloor();

        if (floor == _viewFloor) return;

        _viewFloor = floor;
        ClickCatcher.ViewFloor = floor;
        _areBoxesDirty = true;
        _walls?.Forget();

        if (_seenViewFloors.Add(floor)) _log($"Layout shows floor {floor} ({Floors.Label(floor)})");
    }

    private void ShowPanel()
    {
        _isViewDirty = false;

        if (!_isEnabled || _isUninstalling || _home is not { } home)
        {
            Show(null);

            return;
        }

        var path = LayoutStore.ShownPath(home);
        var presets = new PresetList(_presetNames, _pickedPreset, PresetStore.ShownFolder(home));

        Show(EditorView.Json(new EditorScreen(home, _editor, _note, path, GameLanguage.IsChinese(), _narrowGaps, _walk.MinGap, _snap, SelectedLock(), presets, CanPutBack(), Placing?.View())));
    }

    /// <summary>Where the selected spot stands on being unlocked, or null when nothing of the game's is selected.</summary>
    private LockState? SelectedLock()
    {
        if (_editor?.Selected is not { } name || !_editor.IsGameSpot(name)) return null;

        return _locks.StateOf(name, _isBuyingOn);
    }

    /// <summary>
    /// The view the panel on the Layout screen draws from, or null to take the panel away. The page is sent only the
    /// parts that changed since the last one; a whole view the first time and after the page loads again.
    /// </summary>
    private void Show(string? viewJson)
    {
        if (_panel.Next(viewJson) is not { } sent) return;

        _page.Call((sent.IsWhole ? "show(" : "update(") + (sent.Json ?? "null") + ")");
    }

    private void DrawBoxes()
    {
        _areBoxesDirty = false;

        var gaps = 0;

        if (_editor == null) _ghosts.Clear();
        else
        {
            _paths.DraftChanged(_editor.AllSpots, _viewFloor);

            // While a new draft is checked the last answer stays up, so the floor does not blink on every move. On a floor
            // with no answer yet the plain red gaps stay away too, or they would flash and go.
            var walk = _paths.IsFirstLook ? _walk with { MinGap = 0 } : _walk;

            gaps = _ghosts.Show(_editor, _viewFloor, walk, _shownPaths, _paths.LatestFloor);
        }

        // Drawing the boxes takes the preview away; it comes back on this frame.
        _isPreviewDirty = true;

        // The panel's red-gap line follows what the floor shows.
        if (gaps != _narrowGaps) _isViewDirty = true;

        _narrowGaps = gaps;
    }
}
