using System;
using System.Collections.Generic;
using ExiledToolkit;
using ExiledToolkit.Game;
using ExiledToolkit.Kit;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>The keys that work while a piece is being placed.</summary>
internal sealed record PlacingKeys(KeyCode Up, KeyCode Down, KeyCode TurnLeft, KeyCode TurnRight, KeyCode Ceiling)
{
    public static readonly PlacingKeys None = new(KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None);
}

/// <summary>
/// Placing a piece that can go anywhere, from its package or with its Move button. An outline as big as the piece follows
/// the mouse over the walls, the floor and the ceiling, and a click puts the piece there. The normal spot boxes still
/// work: over one of them the outline goes away and the click is the game's. It does nothing until such a piece waits.
/// </summary>
internal sealed class PlacingSession
{
    private readonly GameHome _game;
    private readonly LiveSpots _live;
    private readonly PieceBounds _bounds;
    private readonly Ghosts _ghosts;
    private readonly Func<bool> _isSnapping;
    private readonly Action<string> _log;
    private readonly PreviewWatch _watch = new();
    private readonly KeyRepeats _repeats = new();

    /// <summary>How far the height keys moved the ceiling on each floor, for as long as the game runs.</summary>
    private readonly Dictionary<int, double> _lifts = new();

    private PlacingKeys _keys = PlacingKeys.None;
    private SnapSettings _snapping = SnapSettings.Default;
    private double _ceiling = 3.0;
    private bool _isEnabled;
    private bool _isDirty = true;
    private bool _hasHinted;
    private bool _isOutlined;
    private bool _hasWarnedOfStanding;
    private Held? _held;

    public PlacingSession(GameHome game, LiveSpots live, PieceBounds bounds, Ghosts ghosts, Func<bool> isSnapping, Action<string> log)
    {
        _game = game;
        _live = live;
        _bounds = bounds;
        _ghosts = ghosts;
        _isSnapping = isSnapping;
        _log = log;
        PendingPlace.Changed += () => _isDirty = true;
    }

    public void UseEnabled(bool isEnabled)
    {
        _isEnabled = isEnabled;
        _isDirty = true;
    }

    public void UseKeys(PlacingKeys keys) => _keys = keys;

    public void UseRepeat(double perSecond) => _repeats.PerSecond = perSecond;

    public void UseCeiling(double height)
    {
        _ceiling = height;
        _lifts.Clear();
        _isDirty = true;
    }

    public void UseSnapping(SnapSettings snapping)
    {
        _snapping = snapping;
        _watch.Invalidate();

        if (_held?.Hand is { } hand) hand.Snapping = snapping;
    }

    public void Update()
    {
        if (_isDirty)
        {
            _isDirty = false;
            Begin();
        }

        if (_held is not { } held) return;

        // The spot editor has the mouse while it is open.
        if (ClickCatcher.IsCatching)
        {
            Hide();

            return;
        }

        if (!Show(held))
        {
            Hide();

            return;
        }

        while (ClickCatcher.TryTakePlacing(out var click))
        {
            Click(held, click);

            // The piece was placed, so the clicks behind this one are not for it.
            if (_isDirty) return;
        }

        Keys(held);
        Preview(held);
    }

    /// <summary>Takes up the piece that waits now, or lets go when none does.</summary>
    private void Begin()
    {
        End();

        if (!_isEnabled || PendingPlace.Waiting is not { Surfaces: not SurfaceSet.None } waiting) return;
        if (Homes.Find(_game.PlayerSelectId()) is not { } home || GameSingleton.Existing<ConfigManager>() is not { } config) return;
        if (MovePatches.Row(config, waiting.FurnitureId) is not { } row || _game.ReadSpots(_live) is not { } spots) return;

        var type = row._SlotType_k__BackingField;
        var size = _bounds.MeasurePrefab(waiting.FurnitureId, type, row._ResName_k__BackingField);
        var aimType = waiting.Surfaces.Has(Surface.Wall) || type == 0 ? SlotTypes.Wall : type;

        _held = new Held(waiting, home.Key, type, row._BagId_k__BackingField > 0, new AimPiece(aimType, size, waiting.Surfaces), new HomeWalls(spots, _log), ReadStanding(config, spots, waiting));
        ClickCatcher.IsPlacing = true;

        if (_hasHinted) return;

        _hasHinted = true;
        Toast(string.Format(Text(Texts.Keys.PlaceHint), Label(_keys.Up), Label(_keys.Down), Label(_keys.TurnLeft), Label(_keys.TurnRight), Label(_keys.Ceiling)), ToastKind.Info);
    }

    private void End()
    {
        ClickCatcher.IsPlacing = false;
        _held = null;
        Hide();
    }

    /// <summary>Follows the floor in view. False while no floor is.</summary>
    private bool Show(Held held)
    {
        var floor = _game.ViewFloor();

        if (!Floors.IsKnown(floor)) return false;

        if (held.Scene?.Map == floor) return true;

        ClickCatcher.ViewFloor = floor;
        held.Scene = PlacingScene.Of(floor, held.Walls.SetOf(floor), held.Walls.WallsOf(floor), held.Standing.TryGetValue(floor, out var pieces) ? pieces : new List<PlacedPiece>(), held.Piece.Size, _ceiling);
        held.Hand = new PlacingHand(held.Piece, _snapping, _lifts.TryGetValue(floor, out var lift) ? lift : 0);
        _watch.Invalidate();

        return true;
    }

    private void Keys(Held held)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        var isTyping = Typing.IsActive;

        // Holding the key that turns snapping off also makes the steps small, for the last centimeter.
        var step = _isSnapping() ? Nudge.DefaultStep : 0;
        var isMoved = false;

        if (_repeats.Fires(_keys.Up, isTyping)) isMoved |= hand.Raise(1, step);
        if (_repeats.Fires(_keys.Down, isTyping)) isMoved |= hand.Raise(-1, step);
        if (_repeats.Fires(_keys.TurnLeft, isTyping)) isMoved |= hand.Turn(-1, step);
        if (_repeats.Fires(_keys.TurnRight, isTyping)) isMoved |= hand.Turn(1, step);
        if (Hotkey.Fires(_keys.Ceiling != KeyCode.None, () => Input.GetKeyDown(_keys.Ceiling), () => isTyping)) isMoved |= hand.SwitchCeiling();

        if (!isMoved) return;

        _lifts[scene.Map] = hand.Lift;
        _watch.Invalidate();
    }

    /// <summary>Draws the outline where a click would put the piece. Only when the mouse, the camera or the piece moved.</summary>
    private void Preview(Held held)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        var mouse = Input.mousePosition;
        var isSnapping = _isSnapping();
        var hasRay = ClickCatcher.TryRay(mouse, out var ray);

        if (!_watch.IsDue(new PreviewInput(hasRay ? ray : default, !isSnapping))) return;

        if (!hasRay || ClickCatcher.IsOverWindow() || ClickCatcher.IsGameBusy() || ClickCatcher.SpotUnder(mouse) != null || hand.Aim(ray, ClickCatcher.FloorUnder(mouse), scene, isSnapping) is not { } place)
        {
            HideOutline();

            return;
        }

        _isOutlined = true;
        _ghosts.ShowOutline(place.Pose, held.Piece.Size, place.IsAllowed);
        _ghosts.ShowGuides(place.Guides);
    }

    private void Click(Held held, WorldClick click)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        _watch.Invalidate();

        if (hand.Aim(click.Ray, click.Floor, scene, _isSnapping()) is not { } place || MoveRules.FreeSpotType(held.Type, place.Surface) is not { } type)
        {
            Warn(Texts.Keys.CantPlace);

            return;
        }

        if (!place.IsAllowed)
        {
            Warn(place.Problem == AimProblem.CoversWindow ? Texts.Keys.CoversWindow : Texts.Keys.TooTall);

            return;
        }

        var spot = new FreeSpot(held.HomeKey, type, scene.Map, place.Surface, place.Pose);
        var canStand = _live.HasRoomToStand(spot);

        if (!canStand && held.HasStorage)
        {
            Warn(Texts.Keys.CantReach);

            return;
        }

        var isOverlapping = PlacingHand.Overlaps(place.Pose, held.Piece.Size, scene.Around);

        if (PendingPlace.Place(spot, _live.AddFree, _live.RemoveFree) != PlaceResult.Placed)
        {
            Warn(Texts.Keys.CantPlace);

            return;
        }

        if (isOverlapping) Warn(Texts.Keys.PlacedOverlapping);

        if (canStand || _hasWarnedOfStanding) return;

        _hasWarnedOfStanding = true;
        Warn(Texts.Keys.PlacedNoStand);
    }

    /// <summary>The furniture standing on each floor, without the piece in the hand.</summary>
    private Dictionary<int, List<PlacedPiece>> ReadStanding(ConfigManager config, IReadOnlyList<GameSpot> spots, WaitingPiece waiting)
    {
        var standing = new Dictionary<int, List<PlacedPiece>>();

        if (GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAllFurnitures() is not { } all) return standing;

        var models = GameSingleton.Existing<BattleShowWorld>()?._AgentModelManager;
        var typeOf = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var spot in spots) typeOf[spot.Name] = spot.Type;

        foreach (var furniture in all)
        {
            if (furniture == null || !furniture._IsShow_k__BackingField || (waiting.IsMove && furniture.InstanceId == waiting.AgentId)) continue;
            if (AgentTools.GetAgentComponent<SlotComponent>(furniture) is not { _SlotType_k__BackingField: PosType.Building } slot) continue;
            if (slot._SlotName_k__BackingField is not { Length: > 0 } name || AgentTools.GetAgentComponent<TransformComponent>(furniture) is not { } transform) continue;

            var angles = transform.Rotation.eulerAngles;
            var pose = new Pose(transform.Position.x, transform.Position.y, transform.Position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
            var type = typeOf.TryGetValue(name, out var known) ? known : config.GetMapSlotTypeByName(name);
            var size = _bounds.Measure(furniture.AgentConfigId, type, models?.GetAgentModelByLogicInstanceId(furniture.InstanceId)?.Obj);
            var floor = config.GetMapSlotFloorByName(name);

            if (!standing.TryGetValue(floor, out var pieces)) standing[floor] = pieces = new List<PlacedPiece>();

            // A window or door in its frame can't be covered. The windows are in the wall set already.
            if (type is SlotTypes.Window) continue;

            pieces.Add(new PlacedPiece(pose, size, type is SlotTypes.Door));
        }

        return standing;
    }

    private void HideOutline()
    {
        if (!_isOutlined) return;

        _isOutlined = false;
        _ghosts.HideOutline();
        _ghosts.ShowGuides(Array.Empty<SurfaceGuide>());
    }

    private void Hide()
    {
        HideOutline();
        _watch.Invalidate();
    }

    private static string Label(KeyCode key) => KeyLabels.Of(key.ToString());

    private static string Text(string key) => Texts.Notes[key].Pick(GameLanguage.IsChinese());

    private void Warn(string key) => Toast(Text(key), ToastKind.Warning);

    private void Toast(string text, ToastKind kind)
    {
        if (Toasts.Show(new ToastRequest(Texts.Title.Pick(GameLanguage.IsChinese()), text) { Kind = kind }).IsNone) _log("toast not shown: " + text);
    }

    /// <summary>The piece in the hand and what it is placed among.</summary>
    private sealed record Held(WaitingPiece Waiting, string HomeKey, int Type, bool HasStorage, AimPiece Piece, HomeWalls Walls, Dictionary<int, List<PlacedPiece>> Standing)
    {
        /// <summary>The floor in view, read when it comes into view.</summary>
        public AimScene? Scene { get; set; }

        public PlacingHand? Hand { get; set; }
    }
}
