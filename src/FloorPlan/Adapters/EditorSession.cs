using System;
using System.Collections.Generic;
using FloorPlan.Core;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>The editor's keys, each KeyCode.None when unbound.</summary>
internal sealed record EditorKeys(KeyCode Left, KeyCode Right, KeyCode Forward, KeyCode Back, KeyCode Up, KeyCode Down, KeyCode TurnLeft, KeyCode TurnRight, KeyCode Undo)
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
    /// <summary>How often a change of the game's language is looked for while the panel is up.</summary>
    private const float LanguageCheckSeconds = 1f;

    private static readonly Func<bool> IsTyping = () => ExiledToolkit.Typing.IsActive;

    private readonly GameHome _game;
    private readonly WebPage _page;
    private readonly LayoutStore _store;
    private readonly Ghosts _ghosts;
    private readonly Action<string> _log;
    private readonly Dictionary<string, FloorLayout> _layouts;
    private readonly LiveSpots _live;
    private readonly FurnitureFixer _fixer;
    private readonly FreePlacer _free;
    private readonly HashSet<int> _seenViewFloors = new();

    private bool _isEnabled = true;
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
    private bool _wasChinese;
    private float _nextLanguageCheck;
    private bool _isFixPending;

    public EditorSession(GameHome game, WebPage page, LayoutStore store, Ghosts ghosts, Dictionary<string, FloorLayout> layouts, LiveSpots live, FurnitureFixer fixer, FreePlacer free, Action<string> log)
    {
        _layouts = layouts;
        _free = free;
        _live = live;
        _fixer = fixer;
        _game = game;
        _page = page;
        _store = store;
        _ghosts = ghosts;
        _log = log;
    }

    /// <summary>Called on the main thread at start and after each change of the Enabled setting.</summary>
    public void UseEnabled(bool isEnabled)
    {
        _isEnabled = isEnabled;
        _isViewDirty = true;
    }

    public void UseKeys(EditorKeys keys) => _keys = keys;

    /// <summary>Called on the main thread at start and after each change of the grid settings.</summary>
    public void UseWalk(WalkSettings walk)
    {
        _walk = walk;
        _areBoxesDirty = true;
    }

    public void Update()
    {
        while (PageMessages.TryTake(out var command)) Handle(command);

        KeepLive();

        var isLayoutOpen = _game.IsInLayout();

        // Free placement works with the spot editor closed, so the panel shows while a piece waits even with the editor off.
        _free.Update(isLayoutOpen, _editor != null, _walk.MinGap);

        if (_free.TakeViewChanged()) _isViewDirty = true;

        var isInLayout = (_isEnabled || _free.IsActive) && isLayoutOpen;

        if (!isInLayout)
        {
            if (_wasInLayout) LeaveLayout();
        }
        else
        {
            if (!_wasInLayout) EnterLayout();

            WatchViewFloor();

            while (ClickCatcher.TryTake(out var click)) Click(click);

            if (_editor != null) Keys();
            else if (_free.IsActive) FreeKeys();
            if (Time.unscaledTime >= _nextLanguageCheck) CheckLanguage();
            if (_isViewDirty) ShowPanel();
            if (_areBoxesDirty) DrawBoxes();
        }

        _page.KeepInstalled(Time.unscaledTime);
    }

    private void EnterLayout()
    {
        _wasInLayout = true;
        _home = Homes.Find(_game.PlayerSelectId());
        _isViewDirty = true;

        if (_home == null) _log($"Layout opened for a character Floor Plan does not know (PlayerSelect id {_game.PlayerSelectId()})");
    }

    private void LeaveLayout()
    {
        _wasInLayout = false;
        CloseEditor();
        _page.Show(null);
    }

    private void Handle(PageCommand command)
    {
        if (command is PageCommand.NoScript)
        {
            _page.Install();

            return;
        }

        if (command is PageCommand.Ready)
        {
            _isViewDirty = true;

            return;
        }

        if (command is PageCommand.Unknown unknown)
        {
            if (unknown.Text.Length > 0) _log("page: " + unknown.Text.Replace(PageCommand.Prefix, ""));

            return;
        }

        if (!_wasInLayout) return;

        if (command is PageCommand.FreeTurn freeTurn)
        {
            _free.Turn(freeTurn.Direction);

            return;
        }

        if (command is PageCommand.Toggle)
        {
            // The editor stays shut while it is turned off, and while a piece waits for a spot (its button is hidden then).
            if (!_isEnabled || (_editor == null && _free.IsActive)) return;

            if (_editor == null) OpenEditor();
            else CloseEditor();

            _isViewDirty = true;

            return;
        }

        if (_editor is not { } editor) return;

        var (x, z) = GameHome.CameraForward();

        Apply(command switch
        {
            PageCommand.Add add => editor.Add(add.Type),
            PageCommand.Move => editor.Move(),
            PageCommand.Cancel => editor.Cancel(),
            PageCommand.Step step => Stepped(editor, step.Index),
            PageCommand.Nudge nudge => editor.Nudge(nudge.Direction, x, z),
            PageCommand.Turn turn => editor.Turn(turn.Direction),
            PageCommand.Size size => editor.Resize(size.Type),
            PageCommand.Delete => editor.Delete(),
            PageCommand.Undo => editor.Undo(),
            PageCommand.Deselect => editor.Deselect(),
            _ => Outcome.Unchanged(_note),
        });
    }

    private static Outcome Stepped(Editor editor, int index)
    {
        editor.ChangeStep(index);

        return Outcome.Unchanged(Texts.Keys.Selected);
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

        _editor = new Editor(layout, spots);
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
        ClickCatcher.IsCatching = false;
        ClickCatcher.Clear();
        _ghosts.Clear();
        _isViewDirty = true;

        // Done: the spots are as saved, so what no longer fits its spot is sent away now.
        _live.Apply();
        _fixer.Fix(true);
    }

    /// <summary>
    /// Keeps the spots in the game, and after a game is loaded puts its furniture right once the home's spots are in
    /// place: a home saved with spots that have changed since loads its furniture where the spots were.
    /// </summary>
    private void KeepLive()
    {
        if (LoadHook.TryTake())
        {
            _live.Loaded();
            _isFixPending = true;
        }

        _live.Tick();

        if (!_isFixPending || !_live.IsHomeReady) return;

        _isFixPending = false;
        _free.AdoptPlaced();
        _fixer.Fix(true);
    }

    private void Click(WorldClick click)
    {
        if (_editor is not { } editor) return;

        if (editor.Mode is ClickMode.Placing)
        {
            Apply(click.Floor == 0 ? Outcome.Unchanged(Texts.Keys.NotAFloor) : editor.ClickFloor(click.FloorPoint.x, click.FloorPoint.y, click.FloorPoint.z, click.Floor));

            return;
        }

        Apply(click.Spot == null ? editor.Deselect() : editor.ClickSpot(click.Spot));
    }

    private void Keys()
    {
        var keys = _keys;

        if (Pressed(keys.Left)) Handle(new PageCommand.Nudge(NudgeDirection.Left));
        if (Pressed(keys.Right)) Handle(new PageCommand.Nudge(NudgeDirection.Right));
        if (Pressed(keys.Forward)) Handle(new PageCommand.Nudge(NudgeDirection.Forward));
        if (Pressed(keys.Back)) Handle(new PageCommand.Nudge(NudgeDirection.Back));
        if (Pressed(keys.Up)) Handle(new PageCommand.Nudge(NudgeDirection.Up));
        if (Pressed(keys.Down)) Handle(new PageCommand.Nudge(NudgeDirection.Down));
        if (Pressed(keys.TurnLeft)) Handle(new PageCommand.Turn(-1));
        if (Pressed(keys.TurnRight)) Handle(new PageCommand.Turn(1));
        if (Pressed(keys.Undo)) Handle(new PageCommand.Undo());
    }

    /// <summary>With the editor closed and a piece waiting for a spot, the turn keys turn the piece.</summary>
    private void FreeKeys()
    {
        if (Pressed(_keys.TurnLeft)) _free.Turn(-1);
        if (Pressed(_keys.TurnRight)) _free.Turn(1);
    }

    private static bool Pressed(KeyCode key) => Hotkey.Fires(key != KeyCode.None, () => Input.GetKeyDown(key), IsTyping);

    private void Apply(Outcome outcome)
    {
        _note = outcome.Note;
        _isViewDirty = true;
        _areBoxesDirty = true;

        if (!outcome.IsChanged || _editor == null) return;

        if (!_store.Save(_editor.Layout))
        {
            _note = Texts.Keys.NotSaved;

            return;
        }

        // The game takes the change at once; furniture moves with its spot, and is only sent away on Done.
        _live.Apply();
        _fixer.Fix(false);
    }

    /// <summary>The floor in view decides which boxes show. Its values are logged once each, so a floor the mod reads wrong shows in the log.</summary>
    private void WatchViewFloor()
    {
        var floor = _game.ViewFloor();

        if (floor == _viewFloor) return;

        _viewFloor = floor;
        ClickCatcher.ViewFloor = floor;
        _areBoxesDirty = true;

        if (_seenViewFloors.Add(floor)) _log($"Layout shows floor {floor} ({Floors.Label(floor)})");
    }

    private void CheckLanguage()
    {
        _nextLanguageCheck = Time.unscaledTime + LanguageCheckSeconds;

        if (GameLanguage.IsChinese() != _wasChinese) _isViewDirty = true;
    }

    private void ShowPanel()
    {
        _isViewDirty = false;
        _wasChinese = GameLanguage.IsChinese();
        _nextLanguageCheck = Time.unscaledTime + LanguageCheckSeconds;

        if (!_isEnabled && !_free.IsActive)
        {
            _page.Show(null);

            return;
        }

        var path = _home == null ? "" : LayoutStore.ShownPath(_home);

        _page.Show(EditorView.Json(new EditorScreen(_home, _editor, _note, path, _wasChinese, _narrowGaps, _walk.MinGap, _free.View, _isEnabled && !_free.IsActive)));
    }

    private void DrawBoxes()
    {
        _areBoxesDirty = false;

        var gaps = 0;

        if (_editor == null) _ghosts.Clear();
        else gaps = _ghosts.Show(_editor, _viewFloor, _walk);

        // The panel's red-gap line follows what the floor shows.
        if (gaps != _narrowGaps) _isViewDirty = true;

        _narrowGaps = gaps;
    }
}
