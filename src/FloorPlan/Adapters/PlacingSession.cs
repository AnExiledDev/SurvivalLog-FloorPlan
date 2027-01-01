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
internal sealed record PlacingKeys(KeyCode Left, KeyCode Right, KeyCode Away, KeyCode Near, KeyCode Up, KeyCode Down, KeyCode TurnLeft, KeyCode TurnRight, KeyCode Ceiling)
{
    public static readonly PlacingKeys None = new(KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None, KeyCode.None);

    public PlacingKeyNames Names() => PlacingKeyNames.Of(
        new[] { Left.ToString(), Right.ToString(), Away.ToString(), Near.ToString() },
        new[] { TurnLeft.ToString(), TurnRight.ToString() },
        new[] { Down.ToString(), Up.ToString() },
        Ceiling.ToString());
}

/// <summary>
/// Placing a piece that can go anywhere, from its package or with its Move button. An outline as big as the piece follows
/// the mouse over the walls, the floor and the ceiling, and a click sets it down. The panel's buttons and the keys then
/// move and turn it, and a click on it or the Place here button places the piece. The normal spot boxes still work: over
/// one of them the outline goes away and the click is the game's. It does nothing until such a piece waits.
/// Another mod can hand over a piece of its own (<see cref="HandOver"/>). One click places it, and it stays in the hand
/// for the next one until a right click.
/// </summary>
internal sealed class PlacingSession
{
    private readonly GameHome _game;
    private readonly LiveSpots _live;
    private readonly PieceBounds _bounds;
    private readonly Ghosts _ghosts;
    private readonly Func<bool> _isSnapping;
    private readonly Func<bool> _isFine;
    private readonly Action<string> _log;
    private readonly PreviewWatch _watch = new();
    private readonly KeyRepeats _repeats = new();
    private readonly Handoff _handoff = new();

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
    private int _step = BigStep.Index;
    private BigStep _big = BigStep.Default;
    private PlacingKeyNames _names = PlacingKeys.None.Names();
    private Held? _held;

    /// <summary>Where the right button went down, to tell a click from turning the camera.</summary>
    private Vector3 _rightPress;

    /// <summary>How the last piece from another mod was held, for the next one of its kind.</summary>
    private (int FurnitureId, HandStart Start) _next;

    /// <summary>Raised when what the panel shows of the piece may have changed.</summary>
    public event Action? Changed;

    public PlacingSession(GameHome game, LiveSpots live, PieceBounds bounds, Ghosts ghosts, Func<bool> isSnapping, Func<bool> isFine, Action<string> log)
    {
        _game = game;
        _live = live;
        _bounds = bounds;
        _ghosts = ghosts;
        _isSnapping = isSnapping;
        _isFine = isFine;
        _log = log;
        PendingPlace.Changed += () => _isDirty = true;
        PendingPlace.Cleared += EndHanded;
        _handoff.Changed += () => _isDirty = true;
        ClickCatcher.IsOnPiece = ray => _held?.Hand?.IsHit(ray) == true;
    }

    /// <summary>Whether a piece from another mod is being placed.</summary>
    public bool IsHanded => _handoff.Piece != null;

    /// <summary>Whether a piece from another mod could be placed now.</summary>
    public bool CanTake(int furnitureId) => _isEnabled && WaitingFor(furnitureId) != null;

    /// <summary>Puts a piece from another mod in the hand. False when it can't be placed now.</summary>
    public bool HandOver(int furnitureId, Func<string, bool> place, Action ended)
    {
        if (!CanTake(furnitureId)) return false;

        _handoff.Begin(new HandedPiece(furnitureId, place, ended));

        return true;
    }

    public void EndHanded()
    {
        try
        {
            _handoff.End();
        }
        catch (Exception ex)
        {
            _log("telling the other mod that placing stopped: " + ex);
        }
    }

    private static WaitingPiece? WaitingFor(int furnitureId)
    {
        if (!HomeCheck.IsHome() || GameSingleton.Existing<ConfigManager>() is not { } config) return null;

        var surfaces = MovePatches.FreeSurfaces(config, furnitureId);

        return surfaces == SurfaceSet.None ? null : new WaitingPiece(furnitureId, 0, false, surfaces);
    }

    /// <summary>What the panel shows of the piece being placed, or null when there is none. A piece from another mod has that mod's screen.</summary>
    public PlacingView? View()
    {
        if (_held is not { IsHanded: false, Hand: { } hand, Scene: { } scene } held) return null;

        var place = hand.IsSet ? hand.Last : null;
        var bottom = place == null ? 0 : place.Pose.Y + held.Piece.Size.Tilted(place.Pose.Rx, place.Pose.Rz).MinY - scene.Walls.FloorY;

        return new PlacingView(place?.Pose, bottom, hand.CanTurn, hand.CanRaise, _step, _big, _names);
    }

    /// <summary>A button of the panel, while the spot editor is closed.</summary>
    public void Handle(PageCommand command)
    {
        if (_held is not { IsHanded: false, Hand: { } hand } held) return;

        switch (command)
        {
            case PageCommand.Step step:
                _step = Nudge.ClampStep(step.Index);
                break;
            case PageCommand.Nudge nudge when hand.IsSet:
                var (x, z) = GameHome.CameraForward();

                hand.Move(nudge.Direction, _step, x, z);
                break;
            case PageCommand.Turn turn when hand.IsSet:
                hand.Turn(turn.Direction, _step);
                break;
            case PageCommand.Place when hand.IsSet:
                Place(held);
                break;
            default:
                return;
        }

        Moved(held);
    }

    /// <summary>After the piece moved: the outline and the panel are out of date, and the ceiling height is kept.</summary>
    private void Moved(Held held)
    {
        if (held is { Hand: { } hand, Scene: { } scene }) _lifts[scene.Map] = hand.Lift;

        _watch.Invalidate();
        Changed?.Invoke();
    }

    public void UseEnabled(bool isEnabled)
    {
        _isEnabled = isEnabled;
        _isDirty = true;
    }

    public void UseKeys(PlacingKeys keys)
    {
        _keys = keys;
        _names = keys.Names();
        Changed?.Invoke();
    }

    /// <summary>How far one press of the biggest step moves and turns the piece.</summary>
    public void UseBigStep(BigStep big)
    {
        _big = big;

        if (_held?.Hand is { } hand) hand.Big = big;

        Changed?.Invoke();
    }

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

        if (held.IsHanded && (IsRightClick() || !HomeCheck.IsHome()))
        {
            EndHanded();

            return;
        }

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

        // A package or a move the player just started in the game comes first.
        if (!_isEnabled || PendingPlace.Waiting != null) EndHanded();
        if (!_isEnabled) return;

        if (_handoff.Piece is { } handed)
        {
            if (WaitingFor(handed.FurnitureId) is { } piece) TakeUp(piece, true);
            if (_held == null) EndHanded();
        }
        else if (PendingPlace.Waiting is { Surfaces: not SurfaceSet.None } waiting)
        {
            TakeUp(waiting, false);
        }
    }

    private void TakeUp(WaitingPiece waiting, bool isHanded)
    {
        if (Homes.Find(_game.HomeId()) is not { } home || GameSingleton.Existing<ConfigManager>() is not { } config) return;
        if (MovePatches.Row(config, waiting.FurnitureId) is not { } row || _game.ReadSpots(_live) is not { } spots) return;

        var type = row._SlotType_k__BackingField;
        var size = _bounds.MeasurePrefab(waiting.FurnitureId, type, row._ResName_k__BackingField);
        var aimType = waiting.Surfaces.Has(Surface.Wall) || type == 0 ? SlotTypes.Wall : type;

        _held = new Held(waiting, home.Key, type, row._BagId_k__BackingField > 0, new AimPiece(aimType, size, waiting.Surfaces), new HomeWalls(spots, _log), ReadStanding(config, spots, waiting), StandsOn(waiting), isHanded);
        ClickCatcher.IsPlacing = true;
        ClickCatcher.IsTakingSpots = isHanded;

        if (_hasHinted || isHanded) return;

        _hasHinted = true;
        Toast(string.Format(Text(Texts.Keys.PlaceHint), _names.Line(GameLanguage.IsChinese())), ToastKind.Info);
    }

    private void End()
    {
        ClickCatcher.IsPlacing = false;
        ClickCatcher.IsTakingSpots = false;
        _held = null;
        Hide();
        Changed?.Invoke();
    }

    /// <summary>Follows the floor in view. False while no floor is.</summary>
    private bool Show(Held held)
    {
        var floor = _game.ViewFloor();

        if (!Floors.IsKnown(floor)) return false;

        if (held.Scene?.Map == floor) return true;

        ClickCatcher.ViewFloor = floor;
        held.Scene = PlacingScene.Of(floor, held.Walls.SetOf(floor), held.Walls.WallsOf(floor), held.Standing.TryGetValue(floor, out var pieces) ? pieces : new List<PlacedPiece>(), held.Piece.Size, _ceiling);
        held.Hand = new PlacingHand(held.Piece, _snapping, _lifts.TryGetValue(floor, out var lift) ? lift : 0, StartOf(held)) { Big = _big };

        // A piece moved from a spot made for it starts where it stands, ready to be shifted.
        if (held.Now is { } now && now.Map == floor && now.HomeKey == held.HomeKey) held.Hand.SetDownAt(now.Surface, now.Pose, held.Scene);

        _watch.Invalidate();
        Changed?.Invoke();

        return true;
    }

    private HandStart StartOf(Held held) => held.IsHanded && _next.FurnitureId == held.Waiting.FurnitureId ? _next.Start : default;

    /// <summary>A right click that didn't move. Holding the right button and moving turns the camera.</summary>
    private bool IsRightClick()
    {
        if (Input.GetMouseButtonDown(1)) _rightPress = Input.mousePosition;

        return Input.GetMouseButtonUp(1) && (Input.mousePosition - _rightPress).sqrMagnitude < 36f && !ClickCatcher.IsOverWindow();
    }

    private void Keys(Held held)
    {
        if (held.Hand is not { } hand) return;

        var isTyping = Typing.IsActive;

        // Holding the Place freely key also makes the steps small, for the last centimeter.
        var step = _isFine() ? 0 : _step;

        // A big turn is one per press. Held down, it would spin the piece.
        var isTurnRepeating = step != BigStep.Index;
        var isMoved = false;

        Shift(_keys.Left, NudgeDirection.Left);
        Shift(_keys.Right, NudgeDirection.Right);
        Shift(_keys.Away, NudgeDirection.Forward);
        Shift(_keys.Near, NudgeDirection.Back);

        if (_repeats.Fires(_keys.Up, isTyping)) isMoved |= hand.Raise(1, step);
        if (_repeats.Fires(_keys.Down, isTyping)) isMoved |= hand.Raise(-1, step);
        if (_repeats.Fires(_keys.TurnLeft, isTyping, isTurnRepeating)) isMoved |= hand.Turn(-1, step);
        if (_repeats.Fires(_keys.TurnRight, isTyping, isTurnRepeating)) isMoved |= hand.Turn(1, step);
        // The Hotkey rule written out: a lambda here would capture isTyping, and that costs an allocation every frame.
        if (_keys.Ceiling != KeyCode.None && Input.GetKeyDown(_keys.Ceiling) && !isTyping) isMoved |= hand.SwitchCeiling();

        if (isMoved) Moved(held);

        void Shift(KeyCode key, NudgeDirection direction)
        {
            // Without an outline there is no place to start from.
            if (!_repeats.Fires(key, isTyping) || (!hand.IsSet && !_isOutlined)) return;

            var (x, z) = GameHome.CameraForward();

            isMoved |= hand.Move(direction, step, x, z);
        }
    }

    /// <summary>Draws the outline where a click would put the piece. Only when the mouse, the camera or the piece moved.</summary>
    private void Preview(Held held)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        var mouse = Input.mousePosition;
        var isSnapping = _isSnapping();
        var hasRay = ClickCatcher.TryRay(mouse, out var ray);

        if (!_watch.IsDue(new PreviewInput(hasRay ? ray : default, !isSnapping))) return;

        // A piece that is set down shows wherever the mouse is, on the panel's buttons most of all.
        var isHidden = ClickCatcher.IsGameBusy() || (!hand.IsSet && (!hasRay || ClickCatcher.IsOverWindow() || (!held.IsHanded && ClickCatcher.SpotUnder(mouse) != null)));

        if (isHidden || hand.Aim(ray, ClickCatcher.FloorUnder(mouse), scene, isSnapping) is not { } place)
        {
            HideOutline();

            return;
        }

        _isOutlined = true;
        _ghosts.ShowOutline(place.Pose, held.Piece.Size, place.IsAllowed);
        _ghosts.ShowGuides(place.Guides);
    }

    /// <summary>A click on the piece that is set down places it. Any other click sets it down there.</summary>
    private void Click(Held held, WorldClick click)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        if (hand.IsHit(click.Ray))
        {
            Place(held);

            return;
        }

        if (held.IsHanded)
        {
            PlaceAt(held, hand, scene, click);

            return;
        }

        var before = hand.IsSet ? hand.Last : null;

        hand.PickUp();

        if (hand.Aim(click.Ray, click.Floor, scene, _isSnapping()) is { } place)
        {
            hand.SetDown();
            WarnOf(place);
        }
        else
        {
            // A click on nothing leaves a piece that was set down where it was.
            if (before != null) hand.SetDownAt(before.Surface, before.Pose, scene);

            Warn(Texts.Keys.CantPlace);
        }

        Moved(held);
    }

    /// <summary>One click places a piece from another mod. When it can't go there it follows the mouse again.</summary>
    private void PlaceAt(Held held, PlacingHand hand, AimScene scene, WorldClick click)
    {
        hand.PickUp();
        hand.Aim(click.Ray, click.Floor, scene, _isSnapping());
        hand.SetDown();
        Place(held);
        hand.PickUp();
        Moved(held);
    }

    /// <summary>Says why it can't go there. False when it can.</summary>
    private bool WarnOf(AimResult place)
    {
        if (place.IsAllowed) return false;

        Warn(place.Problem == AimProblem.CoversWindow ? Texts.Keys.CoversWindow : Texts.Keys.TooTall);

        return true;
    }

    /// <summary>Places the piece where it is set down. When it can't go there it stays set down, and a message says why.</summary>
    private void Place(Held held)
    {
        if (held.Hand is not { } hand || held.Scene is not { } scene) return;

        if (!hand.IsSet || hand.Last is not { } place || MoveRules.FreeSpotType(held.Type, place.Surface) is not { } type)
        {
            Warn(Texts.Keys.CantPlace);

            return;
        }

        if (WarnOf(place)) return;

        var spot = new FreeSpot(held.HomeKey, type, scene.Map, place.Surface, place.Pose);
        var canStand = _live.HasRoomToStand(spot);

        if (!canStand && held.HasStorage)
        {
            Warn(Texts.Keys.CantReach);

            return;
        }

        // A piece lowered onto a shelf is inside the shelf's box, and is meant to be.
        var isOverlapping = place.TopY == null && PlacingHand.Overlaps(place.Pose, held.Piece.Size, scene.Around);

        if (held.IsHanded)
        {
            // The other mod says why when it refuses.
            if (!PlaceHanded(held, hand, spot)) return;
        }
        else if (PendingPlace.Place(spot, _live.AddFree, _live.RemoveFree) != PlaceResult.Placed)
        {
            Warn(Texts.Keys.CantPlace);

            return;
        }

        if (isOverlapping) Warn(Texts.Keys.PlacedOverlapping);

        if (canStand || _hasWarnedOfStanding) return;

        _hasWarnedOfStanding = true;
        Warn(Texts.Keys.PlacedNoStand);
    }

    /// <summary>Has the other mod put its piece on the new spot. The room is read again after that, with the new piece in it.</summary>
    private bool PlaceHanded(Held held, PlacingHand hand, FreeSpot spot)
    {
        _next = (held.Waiting.FurnitureId, hand.Start);

        try
        {
            var (result, _) = FreePlacing.Place(spot, _live.AddFree, _handoff.Place, _live.RemoveFree);

            if (result == PlaceResult.NoSpot) Warn(Texts.Keys.CantPlace);
            if (result != PlaceResult.Placed) return false;

            _isDirty = true;

            return true;
        }
        catch (Exception ex)
        {
            _log("another mod failed to place its piece: " + ex);

            return false;
        }
    }

    /// <summary>The spot made for the piece that it stands on now, or null when it stands on a normal spot or is in its package.</summary>
    private static FreeSpot? StandsOn(WaitingPiece waiting)
    {
        if (!waiting.IsMove || GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAgent(waiting.AgentId)?.TryCast<Furniture>() is not { } furniture) return null;

        return FreeSpotName.Read(AgentTools.GetAgentComponent<SlotComponent>(furniture)?._SlotName_k__BackingField);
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

    private static string Text(string key) => Texts.Notes[key].Pick(GameLanguage.IsChinese());

    private void Warn(string key) => Toast(Text(key), ToastKind.Warning);

    private void Toast(string text, ToastKind kind)
    {
        if (Toasts.Show(new ToastRequest(Texts.Title.Pick(GameLanguage.IsChinese()), text) { Kind = kind }).IsNone) _log("toast not shown: " + text);
    }

    /// <summary>The piece in the hand and what it is placed among.</summary>
    private sealed record Held(WaitingPiece Waiting, string HomeKey, int Type, bool HasStorage, AimPiece Piece, HomeWalls Walls, Dictionary<int, List<PlacedPiece>> Standing, FreeSpot? Now, bool IsHanded)
    {
        /// <summary>The floor in view, read when it comes into view.</summary>
        public AimScene? Scene { get; set; }

        public PlacingHand? Hand { get; set; }
    }
}
