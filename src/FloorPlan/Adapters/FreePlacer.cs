using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>The free placement settings, read from the config.</summary>
internal sealed record FreeSettings(bool IsEnabled, double GridStep, double DoorClearance, bool Nudge = true, bool ShowBlockerNames = false)
{
    public static readonly FreeSettings Default = new(true, FreeGrid.DefaultStep, 1.0);
}

/// <summary>
/// Free placement on the Layout screen. While a package or a move waits for a spot (the game's install plan has a
/// piece pending) and the spot editor is closed, a click on the floor puts the piece there: snapped to the room's grid,
/// turned as the player picked, and only where it fits (<see cref="FreeCheck"/>). The piece is drawn under the mouse,
/// green where it fits and red where not. A click that fits makes a spot for that one piece (<see cref="FreeSpots"/>,
/// put into the game by <see cref="LiveSpots"/>) and hands it to the game's own spot click, so the game runs its own
/// checks and its own install or move. A spot no furniture stands on any more is taken out again. Clicks on the game's
/// own spots of the waiting type go to the game as before. Everything fails soft: on any failure the click is the
/// game's, and the first failure of each kind is logged.
/// </summary>
internal sealed class FreePlacer
{
    /// <summary>How often the install plan is looked at for a waiting piece.</summary>
    private const float ModeSeconds = 0.1f;

    /// <summary>The piece under the mouse is worked out at most this often, and only when the mouse moved.</summary>
    private const float HoverSeconds = 0.066f;

    /// <summary>What stands in the home is read again this often while a piece waits.</summary>
    private const float SceneSeconds = 2f;

    /// <summary>How often spots nothing stands on are looked for.</summary>
    private const float CleanupSeconds = 5f;

    private const string HolderName = "FloorPlan_free";

    /// <summary>A package drop point is kept clear this far each way from its point.</summary>
    private const double UnloadHalf = 0.5;

    private readonly GameHome _game;
    private readonly LiveSpots _live;
    private readonly FreeSpots _free;
    private readonly BoxFootprints _boxes;
    private readonly WalkGrid _grid;
    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();
    private readonly Queue<FreeClick> _clicks = new();
    private readonly Func<Ray, bool> _route;

    private FreeSettings _settings = FreeSettings.Default;
    private double _minGap = WalkGaps.DefaultMinGap;
    private Waiting? _waiting;
    private Snapshot? _snapshot;
    private NavWalkMesh? _walk;
    private HomeShape? _shape;
    private bool _isWalkLooked;
    private int? _turn;
    private int _lastTheta;
    private int? _lastPicked;
    private GameObject? _holder;
    private (Pose Pose, FreeGridFrame Grid, FreeProblem Problem, int Gaps)? _drawn;
    private FreeProblem _shownProblem;
    private int _shownGaps;
    private string? _shownWith;
    private bool _isViewChanged;
    private Vector3 _lastMouse = new(float.NaN, float.NaN, 0);
    private bool _isHoverForced;
    private float _nextMode;
    private float _nextHover;
    private float _nextScene;
    private float _nextCleanup;

    public FreePlacer(GameHome game, LiveSpots live, FreeSpots free, BoxFootprints boxes, Action<string> log)
    {
        _game = game;
        _live = live;
        _free = free;
        _boxes = boxes;
        _log = log;
        _grid = new WalkGrid(log);
        _route = RouteClick;
    }

    /// <summary>Whether a piece waits for a spot and free placement takes the clicks on the floor.</summary>
    public bool IsActive => _waiting != null;

    /// <summary>Free placement's part of the panel, or null while no piece waits.</summary>
    public FreeView? View => _waiting == null ? null : new FreeView(_shownProblem, _shownGaps, _settings.ShowBlockerNames ? _shownWith : null);

    /// <summary>
    /// What free placement checks a piece against right now, for a floor dump: the waiting piece's, or a small piece's
    /// when none waits (then every room takes it). Null, with the reason, when the home can't be read.
    /// </summary>
    public FreeContext? DumpContext(out string reason)
    {
        reason = "";

        var waiting = _waiting;
        var isWaiting = waiting != null;

        if (waiting == null)
        {
            if (Homes.Find(_game.PlayerSelectId()) is not { } home)
            {
                reason = "not in one of the homes";

                return null;
            }

            waiting = new Waiting(false, -1, -1, SlotTypes.Small, null, null, home.Key);
        }

        Snapshot? snapshot;

        try
        {
            snapshot = Build(waiting);
        }
        finally
        {
            // The walkable floor is read once per waiting piece; one read for a dump is not kept for the next piece.
            if (!isWaiting)
            {
                _walk = null;
                _isWalkLooked = false;
                _shape = null;
            }
        }

        if (snapshot == null)
        {
            reason = "the home's spots can't be read";

            return null;
        }

        return isWaiting ? snapshot.Context : snapshot.Context with { IsRoomAllowed = null };
    }

    /// <summary>Called on the main thread at start and after each change of the free placement settings.</summary>
    public void UseSettings(FreeSettings settings)
    {
        _settings = settings;

        if (!settings.IsEnabled) Stop();
        else ForceRefresh();
    }

    /// <summary>True once after what the panel shows of free placement changed.</summary>
    public bool TakeViewChanged()
    {
        var was = _isViewChanged;

        _isViewChanged = false;

        return was;
    }

    /// <summary>Called every frame, in the Layout screen or not.</summary>
    public void Update(bool isInLayout, bool isEditorOpen, double minGap)
    {
        var now = Time.unscaledTime;

        if (minGap != _minGap)
        {
            _minGap = minGap;
            ForceRefresh();
        }

        if (now >= _nextMode || (isEditorOpen && _waiting != null))
        {
            _nextMode = now + ModeSeconds;
            Watch(isInLayout, isEditorOpen);
        }

        if (_waiting != null)
        {
            if (now >= _nextScene) Refresh(now);

            while (_clicks.Count > 0) Take(_clicks.Dequeue());

            Hover(now);
        }
        else
        {
            _clicks.Clear();
        }

        if (now >= _nextCleanup)
        {
            _nextCleanup = now + CleanupSeconds;
            Cleanup(now);
        }
    }

    /// <summary>Turns the waiting piece a quarter turn left (-1) or right (+1).</summary>
    public void Turn(int direction)
    {
        if (_waiting == null) return;

        var (x, z) = CameraForward();

        _turn = FreePlacement.Turned(_turn ?? FreePlacement.StartTurn(_lastTheta, _waiting.SelfPose, _lastPicked, x, z), direction);
        _lastPicked = _turn;
        _isHoverForced = true;
        _nextHover = 0;
    }

    /// <summary>
    /// Makes a spot for every free spot's name a piece of the loaded home stands on and free placement does not know,
    /// so furniture saved on one keeps its spot when the save was read some other way. Called before furniture is put
    /// right after a load.
    /// </summary>
    public void AdoptPlaced()
    {
        try
        {
            if (FurnitureFixer.LoadedHome() is not { } game || game.Agents.GetAllFurnitures() is not { } all) return;

            var adopted = 0;

            foreach (var furniture in all)
            {
                if (furniture == null || SlotNameOf(furniture) is not { } name) continue;

                if (_free.Adopt(FreeSpotName.Root(name), Time.unscaledTime)) adopted++;
            }

            if (adopted == 0) return;

            _log($"made {adopted} free spot(s) found on furniture in the home");
            _live.Apply();
        }
        catch (Exception ex)
        {
            ReportOnce("reading free spots off furniture", ex);
        }
    }

    // ---- the waiting piece ----

    private void Watch(bool isInLayout, bool isEditorOpen)
    {
        Waiting? waiting = null;

        try
        {
            if (_settings.IsEnabled && isInLayout && !isEditorOpen) waiting = ReadWaiting();
        }
        catch (Exception ex)
        {
            ReportOnce("reading the piece waiting for a spot", ex);
        }

        if (waiting == _waiting) return;

        if (waiting == null)
        {
            Stop();

            return;
        }

        Start(waiting);
    }

    /// <summary>The piece the install plan waits to put somewhere, when free placement handles its type at home.</summary>
    private Waiting? ReadWaiting()
    {
        if (_game.World() is not { } world || world._InstallPlanManager is not { } plans) return null;

        var moveId = plans._PendingMoveFurnitureId_k__BackingField;
        var bagId = plans._PendingBagFurnitureId_k__BackingField;

        if (moveId <= 0 && bagId <= 0) return null;
        if (Homes.Find(_game.PlayerSelectId()) is not { } home) return null;
        if (FurnitureFixer.LoadedHome() is not { } game || game.Config._Config_Furniture_Dict is not { } designs) return null;

        // The game handles a waiting move before a waiting package, so free placement does too.
        if (moveId > 0)
        {
            if (game.Agents.GetAgent(moveId)?.TryCast<Furniture>() is not { } furniture) return null;

            var configId = furniture.AgentConfigId;
            var type = TypeOf(designs, configId);

            if (!SlotTypes.StandsOnFloor(type)) return null;

            var self = SlotNameOf(furniture);

            return new Waiting(true, moveId, configId, type, self, self == null ? null : _live.CurrentPose(self), home.Key);
        }

        var bagConfig = plans.GetPendingBagFurnitureConfigId();
        var bagType = TypeOf(designs, bagConfig);

        return SlotTypes.StandsOnFloor(bagType) ? new Waiting(false, bagId, bagConfig, bagType, null, null, home.Key) : null;
    }

    private void Start(Waiting waiting)
    {
        var isSamePiece = _waiting is { } was && was.IsMove == waiting.IsMove && was.Id == waiting.Id;

        _waiting = waiting;
        _clicks.Clear();

        if (!isSamePiece) _turn = null;

        _snapshot = null;
        _nextScene = 0;
        _isHoverForced = true;
        _nextHover = 0;
        ClickCatcher.FreeRoute = _route;
        _isViewChanged = true;

        if (isSamePiece) return;

        _log($"free placement on: {(waiting.IsMove ? "moving" : "placing")} a piece of type {waiting.Type} ({Texts.SlotType(waiting.Type, false)}), furniture {waiting.ConfigId}");
    }

    private void Stop()
    {
        if (_waiting == null && _holder == null) return;

        _waiting = null;
        _snapshot = null;
        _walk = null;
        _isWalkLooked = false;
        _shape = null;
        _clicks.Clear();
        ClickCatcher.FreeRoute = null;
        ClearDrawing();
        _shownProblem = FreeProblem.None;
        _shownGaps = 0;
        _shownWith = null;
        _isViewChanged = true;
    }

    private void ForceRefresh()
    {
        _nextScene = 0;
        _isHoverForced = true;
        _nextHover = 0;
        _drawn = null;
    }

    // ---- what stands in the home ----

    private void Refresh(float now)
    {
        _nextScene = now + SceneSeconds;

        try
        {
            _snapshot = _waiting is { } waiting ? Build(waiting) : null;
        }
        catch (Exception ex)
        {
            ReportOnce("reading what stands in the home", ex);
            _snapshot = null;
        }

        _isHoverForced = true;
    }

    private Snapshot? Build(Waiting waiting)
    {
        if (FurnitureFixer.LoadedHome() is not { } game || GameHome.SpotRoot() is not { } root) return null;
        if (_game.ReadSpots(_live) is not { } spots || spots.Count == 0) return null;

        var config = game.Config;
        var templates = new Dictionary<int, Transform>();
        var gameTypes = new Dictionary<string, int>();

        foreach (var spot in spots) gameTypes[spot.Name] = spot.Type;

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);

            if (gameTypes.TryGetValue(child.name, out var type) && !templates.ContainsKey(type)) templates[type] = child;
        }

        var footprints = new Dictionary<int, Footprint>();

        Footprint FootprintOf(int type)
        {
            if (footprints.TryGetValue(type, out var known)) return known;

            var measured = _boxes.Of(type, templates.TryGetValue(type, out var template) ? template : null) ?? FreeGrid.DefaultFootprint(type);

            footprints[type] = measured;

            return measured;
        }

        var obstacles = new List<FreeObstacle>();
        var stands = new List<StandPoint>();
        var freeObstacles = new List<FreeObstacle>();
        var freeStands = new List<StandPoint>();
        var clearance = double.IsNaN(_settings.DoorClearance) ? 0 : Math.Clamp(_settings.DoorClearance, 0, 2);

        foreach (var spot in spots)
        {
            if (spot.Type == SlotTypes.Door) obstacles.Add(new FreeObstacle(spot.Name, ObstacleKind.Door, spot.Pose.Y, FreeCheck.DoorArea(FootprintOf(SlotTypes.Door), spot.Pose, clearance)));
            else if (spot.Type == SlotTypes.Defense) obstacles.Add(new FreeObstacle(spot.Name, ObstacleKind.Defense, spot.Pose.Y, FloorQuad.Of(FootprintOf(SlotTypes.Defense), spot.Pose)));
        }

        foreach (var name in Taken(game, waiting))
        {
            var type = config.GetMapSlotTypeByName(name);
            var isFree = FreeSpotName.IsFree(name);

            if (SlotTypes.StandsOnFloor(type) && _live.CurrentPose(name) is { } pose)
            {
                var obstacle = new FreeObstacle(name, ObstacleKind.Furniture, pose.Y, FloorQuad.Of(FootprintOf(type), pose));

                obstacles.Add(obstacle);

                if (isFree) freeObstacles.Add(obstacle);
            }

            if (type is SlotTypes.Door or SlotTypes.Window or SlotTypes.Defense || _live.StandAt(name) is not { } at) continue;

            var stand = new StandPoint(name, at.X, at.Y, at.Z);

            stands.Add(stand);

            if (isFree) freeStands.Add(stand);
        }

        AddUnloadPoints(game.Map, obstacles);

        var walk = Walk(game);

        // The home's own walls and floor don't change while a piece waits: read once per piece.
        var selfAgent = waiting.IsMove ? waiting.Id : 0;

        if (_shape == null || _shape.SelfAgent != selfAgent) _shape = new HomeShape(spots, selfAgent, _log);
        var openCache = new Dictionary<(long, long, long), bool>();
        var roomCache = new Dictionary<int, bool>();
        var configId = waiting.ConfigId;

        // By where the point is, as the game checks a spot of ours: a spot of the game's own may wait on an unlock of
        // its own (an extra spot bought later) while the floor around it is open.
        bool IsOpenAt(double x, double y, double z)
        {
            var key = ((long)Math.Round(x * 100), (long)Math.Round(y * 100), (long)Math.Round(z * 100));

            if (openCache.TryGetValue(key, out var known)) return known;

            bool isOpen;

            try
            {
                isOpen = AreaUnlockConstants.IsPositionAreaUnlocked(new Vector3((float)x, (float)y, (float)z));
            }
            catch (Exception ex)
            {
                ReportOnce("checking whether a part of the home is open", ex);
                isOpen = true;
            }

            return openCache[key] = isOpen;
        }

        bool IsRoomAllowed(int room)
        {
            if (roomCache.TryGetValue(room, out var known)) return known;

            var isAllowed = true;

            try
            {
                if (RoomSpot(config, spots, room) is { } name) isAllowed = config.IsFurnitureRoomAllowed(configId, name);
            }
            catch (Exception ex)
            {
                ReportOnce("checking the rooms a piece may go in", ex);
            }

            return roomCache[room] = isAllowed;
        }

        var context = new FreeContext(
            waiting.HomeKey,
            waiting.Type,
            waiting.Self,
            spots,
            new FreeScene(obstacles, stands),
            walk,
            FootprintOf,
            (type, pose) => _live.StandOf(type, pose),
            FreeGrid.ClampStep(_settings.GridStep),
            walk?.AgentRadius ?? FreeCheck.DefaultAgentRadius,
            _minGap,
            IsRoomAllowed,
            IsOpenAt,
            _shape,
            _settings.Nudge);

        var layer = root.childCount > 0 ? root.GetChild(0).gameObject.layer : 0;

        return new Snapshot(context, freeObstacles, freeStands, FootprintOf, layer);
    }

    /// <summary>
    /// Every spot furniture stands on or is on its way to, but the waiting piece's own way there: furniture on a piece
    /// of furniture counts as that piece's spot.
    /// </summary>
    private static HashSet<string> Taken(FurnitureFixer.Game game, Waiting waiting)
    {
        var taken = new HashSet<string>();

        if (game.Agents.GetAllFurnitures() is { } all)
        {
            foreach (var furniture in all)
            {
                if (furniture == null || !furniture._IsShow_k__BackingField || SlotNameOf(furniture) is not { } name) continue;

                if (IsWhole(name)) taken.Add(name);
            }
        }

        if (game.World._InstallPlanManager is not { } plans) return taken;

        AddTargets(plans.PendingInstallTargets, waiting.IsMove ? -1 : waiting.Id, taken);
        AddTargets(plans.PendingMoveTargets, waiting.IsMove ? waiting.Id : -1, taken);

        return taken;
    }

    private static void AddTargets(Il2CppSystem.Collections.Generic.Dictionary<long, string>? targets, long except, HashSet<string> taken)
    {
        if (targets == null) return;

        foreach (var pair in targets)
        {
            if (pair.Key != except && pair.Value is { } name && IsWhole(name)) taken.Add(name);
        }
    }

    private static bool IsWhole(string name) => name.Length > 0 && name.IndexOf('/') < 0 && name.IndexOf(':') < 0;

    /// <summary>Where packages are put down when they arrive by the door: kept clear, so a delivery has room.</summary>
    private void AddUnloadPoints(Config_Map map, List<FreeObstacle> obstacles)
    {
        try
        {
            if (map._PackageNodeMap_k__BackingField is not { } points) return;

            foreach (var point in points)
            {
                if (point.Key == null || !VehicleConfig.IsDoorBoxUnloadPoint(point.Key)) continue;

                var at = point.Value;

                obstacles.Add(new FreeObstacle(point.Key, ObstacleKind.Unload, at.y, FloorQuad.Square(at.x, at.z, UnloadHalf, 0)));
            }
        }
        catch (Exception ex)
        {
            ReportOnce("reading where packages are put down", ex);
        }
    }

    /// <summary>A game spot of that room whose row in the game has that room now, to ask the game about the room.</summary>
    private static string? RoomSpot(ConfigManager config, IReadOnlyList<GameSpot> spots, int room)
    {
        if (room <= 0 || config._mapSlotByName is not { } rows) return null;

        foreach (var spot in spots)
        {
            if (spot.Room != room || !rows.TryGetValue(spot.Name, out var row) || row == null || row.Room != room) continue;

            return spot.Name;
        }

        return null;
    }

    /// <summary>The walkable floor, read once for each waiting piece, to tell which room a click is in; without it the nearest spot decides, and the log says why.</summary>
    private NavWalkMesh? Walk(FurnitureFixer.Game game)
    {
        if (_isWalkLooked) return _walk;

        _isWalkLooked = true;
        _walk = NavWalkMesh.Around(game.Role, _log, out var reason);

        if (_walk == null)
        {
            if (_reported.Add("walk " + reason)) _log("free placement finds rooms without the walkable floor: " + reason);
        }
        else if (_reported.Add("walk ok"))
        {
            _log($"free placement reads the walkable floor (character radius {_walk.AgentRadius:0.00} m)");
        }

        return _walk;
    }

    // ---- clicks ----

    /// <summary>
    /// Runs inside the game's click, so it only decides and queues: true when free placement takes the click. Never
    /// throws; the click catcher passes the click on to the game when it does.
    /// </summary>
    private bool RouteClick(Ray ray)
    {
        if (_waiting == null || _snapshot is not { } snapshot) return false;

        var route = RouteOf(ray, snapshot, out var floor, out var point);

        if (route == ClickRoute.Game) return false;

        _clicks.Enqueue(new FreeClick(route, floor, point));

        return true;
    }

    private ClickRoute RouteOf(Ray ray, Snapshot snapshot, out int floor, out Vector3 point)
    {
        var waiting = _waiting!;
        var spot = ClickCatcher.SpotHit(ray);
        int? boxType = null;
        var isBlocked = false;

        if (spot != null && TypeOfSpot(spot) is { } type)
        {
            boxType = type;

            if (type == waiting.Type) isBlocked = IsBlocked(snapshot, spot, type, waiting.Self);
        }

        var furniture = ClickCatcher.FurnitureHit(ray);
        var (hitFloor, hitPoint, distance) = ClickCatcher.FloorHit(ray);

        floor = hitFloor;
        point = hitPoint;

        return FreePlacement.Route(waiting.Type, new ClickHits(boxType, isBlocked, furniture, hitFloor == 0 ? null : distance));
    }

    /// <summary>The type the game has for a spot now, as its row says; a free spot's from its name when the row is not there.</summary>
    private static int? TypeOfSpot(string name)
    {
        var type = GameSingleton.Existing<ConfigManager>()?.GetMapSlotTypeByName(name) ?? 0;

        if (type > 0) return type;

        return FreeSpotName.TryParse(name, out var spot) ? spot.Type : null;
    }

    private bool IsBlocked(Snapshot snapshot, string name, int type, string? self)
    {
        if (_live.CurrentPose(name) is not { } pose) return false;

        var area = FloorQuad.Of(snapshot.FootprintOf(type), pose);
        var free = snapshot.FreeObstacles.FindAll(o => o.Name != name && o.Name != self);
        var stands = snapshot.FreeStands.FindAll(s => s.Name != name && s.Name != self);

        return FreePlacement.IsBlockedByFree(area, pose.Y, free, stands, _live.StandAt(name));
    }

    private void Take(FreeClick click)
    {
        if (click.Route == ClickRoute.Blocked)
        {
            Pop(Texts.FreeBlockedSpot.Pick(GameLanguage.IsChinese()));

            return;
        }

        if (_waiting is not { } waiting || _snapshot is not { } snapshot || !Floors.IsKnown(click.Floor)) return;

        var aim = AimAt(snapshot, click.Floor, click.Point);

        Show(aim);

        if (!aim.Verdict.IsOk)
        {
            _log($"free placement refused at ({aim.Spot.Pose.X:0.00}, {aim.Spot.Pose.Z:0.00}) on floor {click.Floor}: {aim.Verdict.Problem}{(aim.Verdict.With is { } with ? " (" + with + ")" : "")}");
            Pop(Texts.FreeProblemText(aim.Verdict.Problem, GameLanguage.IsChinese()));

            return;
        }

        Place(waiting, aim);
    }

    /// <summary>
    /// Makes the spot, puts it into the game, and clicks it the way the game's own spot box does. The game then runs its
    /// own checks and shows its own message when it refuses; the log says whether it took the spot.
    /// </summary>
    private void Place(Waiting waiting, FreeAim aim)
    {
        var name = FreeSpotName.Encode(aim.Spot);

        try
        {
            if (!_live.IsHomeReady || FurnitureFixer.LoadedHome() is not { } game || game.World._InstallPlanManager is not { } plans)
            {
                _log($"free spot {name} not made: the home is not ready");
                Pop(Texts.FreeNoSpot.Pick(GameLanguage.IsChinese()));

                return;
            }

            _free.Add(aim.Spot, Time.unscaledTime);
            _live.Apply();

            var nodes = game.Map._BuildingNodeMap_k__BackingField;

            if (nodes == null || !nodes.ContainsKey(name) || game.Config._mapSlotByName is not { } rows || !rows.ContainsKey(name))
            {
                _log($"free spot {name} did not go into the game (no row or no point for it), so it was taken out again");
                _free.Remove(name);
                _live.Apply();
                Pop(Texts.FreeNoSpot.Pick(GameLanguage.IsChinese()));

                return;
            }

            var pose = aim.Spot.Pose;

            plans.OnSelectBuildingPos(name, new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z));

            var isTaken = waiting.IsMove ? IsMoveAimed(game, plans, waiting.Id, name) : plans._InstallNodeName_k__BackingField == name;

            if (isTaken) _lastPicked = _turn;

            _log(isTaken
                ? $"{(waiting.IsMove ? "moving" : "placing")} furniture {waiting.ConfigId} on free spot {name}"
                : $"the game did not take free spot {name} for furniture {waiting.ConfigId}; its own message says why");
        }
        catch (Exception ex)
        {
            ReportOnce("placing a piece freely", ex);
            Pop(Texts.FreeNoSpot.Pick(GameLanguage.IsChinese()));
        }

        _nextScene = 0;
    }

    private static bool IsMoveAimed(FurnitureFixer.Game game, InstallPlanManager plans, long id, string name)
    {
        if (plans._MoveTargetNodeName_k__BackingField == name || plans.GetMoveTargetNode(id) == name) return true;

        // The game's instant move puts the piece there at once.
        return game.Agents.GetAgent(id)?.TryCast<Furniture>() is { } furniture && SlotNameOf(furniture) == name;
    }

    // ---- the piece under the mouse ----

    private void Hover(float now)
    {
        if (now < _nextHover) return;

        var mouse = Input.mousePosition;

        if (!_isHoverForced && mouse == _lastMouse) return;

        _nextHover = now + HoverSeconds;
        _lastMouse = mouse;
        _isHoverForced = false;

        FreeAim? aim = null;

        try
        {
            if (_snapshot is { } snapshot && Camera() is { } camera)
            {
                var ray = camera.ScreenPointToRay(mouse);

                if (RouteOf(ray, snapshot, out var floor, out var point) == ClickRoute.Free && Floors.IsKnown(floor)) aim = AimAt(snapshot, floor, point);
            }
        }
        catch (Exception ex)
        {
            ReportOnce("following the mouse", ex);
        }

        Show(aim);
    }

    private FreeAim AimAt(Snapshot snapshot, int floor, Vector3 point)
    {
        var context = snapshot.Context;

        if (_turn == null)
        {
            var (x, z) = CameraForward();
            var theta = FreePlacement.ThetaAt(context, floor, point.x, point.y, point.z);

            _lastTheta = theta;
            _turn =FreePlacement.StartTurn(theta, _waiting?.SelfPose, _lastPicked, x, z);
        }

        return FreePlacement.Aim(context, floor, point.x, point.y, point.z, _turn.Value);
    }

    /// <summary>Draws the piece where it would go, only when where it goes or whether it fits changed; null takes it away.</summary>
    private void Show(FreeAim? aim)
    {
        var problem = aim?.Verdict.Problem ?? FreeProblem.None;
        var gaps = aim?.Verdict.Gaps.Count ?? 0;
        var with = aim?.Verdict.With;

        if (problem != _shownProblem || gaps != _shownGaps || with != _shownWith)
        {
            _shownProblem = problem;
            _shownGaps = gaps;
            _shownWith = with;
            _isViewChanged = true;
        }

        if (aim == null)
        {
            ClearDrawing();

            return;
        }

        var key = (aim.Spot.Pose, aim.Grid, problem, gaps);

        if (_drawn == key && _holder != null) return;

        ClearDrawing();
        _drawn = key;

        try
        {
            var pose = aim.Spot.Pose;
            var box = aim.Piece.Box;
            var (cx, cz) = Footprint.ToWorld(pose, (box.MinX + box.MaxX) / 2, (box.MinZ + box.MaxZ) / 2);
            var cells = _snapshot is { } snapshot ? FreePlacement.Cells(snapshot.Context, aim.Spot.Map, aim.Grid, cx, pose.Y, cz) : new List<FreeCell>();
            var arrow = FacingArrow.Triangles(pose, box.MaxZ);

            _holder = new GameObject(HolderName);
            _grid.DrawFree(_holder.transform, _snapshot?.Layer ?? 0, new FreeDrawing(aim.Piece.Area, aim.Verdict.IsOk, pose.Y, cells, aim.Verdict.Gaps, aim.Piece.Stand, arrow, aim.Verdict.At));
        }
        catch (Exception ex)
        {
            ReportOnce("drawing the piece under the mouse", ex);
        }
    }

    private void ClearDrawing()
    {
        _drawn = null;

        try
        {
            if (_holder != null) Object.Destroy(_holder);

            _grid.Clear();
        }
        catch (Exception ex)
        {
            ReportOnce("taking away the piece under the mouse", ex);
        }

        _holder = null;
    }

    /// <summary>The camera the game's clicks go through, else the main camera.</summary>
    private Camera? Camera()
    {
        try
        {
            if (GameSingleton.IsCreated<BattleShowWorld>() && BaseSingleton<BattleShowWorld>.Instance?.__CameraManager_k__BackingField?.main is { } camera && camera != null) return camera;
        }
        catch (Exception ex)
        {
            ReportOnce("finding the game's camera", ex);
        }

        var main = UnityEngine.Camera.main;

        return main != null ? main : null;
    }

    private (double X, double Z) CameraForward()
    {
        var camera = Camera();

        if (camera == null) return (0, 1);

        var forward = camera.transform.forward;

        return (forward.x, forward.z);
    }

    // ---- spots nothing stands on ----

    /// <summary>
    /// Takes out this home's free spots that no furniture stands on or is on its way to, once their grace time is over.
    /// Not while a game is loading, nor until the furniture of the home can be read.
    /// </summary>
    private void Cleanup(float now)
    {
        if (_free.Count == 0 || now - FreeLoadHook.LastLoadAt < FreePlacement.GraceSeconds || !_live.IsHomeReady) return;

        try
        {
            if (FurnitureFixer.LoadedHome() is not { } game || Homes.Find(_game.PlayerSelectId()) is not { } home) return;
            if (InUse(game) is not { } inUse) return;

            var unused = _free.Unused(home.Key, inUse, now, FreePlacement.GraceSeconds);

            if (unused.Count == 0) return;

            foreach (var name in unused) _free.Remove(name);

            _log($"took out {unused.Count} free spot(s) nothing stands on: {string.Join(", ", unused)}");
            _live.Apply();

            if (_waiting != null) _nextScene = 0;
        }
        catch (Exception ex)
        {
            ReportOnce("taking out free spots nothing stands on", ex);
        }
    }

    /// <summary>The free spots furniture of the loaded home refers to, shown or not; null when the furniture can't be read.</summary>
    private static HashSet<string>? InUse(FurnitureFixer.Game game)
    {
        if (game.Agents.GetAllFurnitures() is not { } all) return null;

        var inUse = new HashSet<string>();

        foreach (var furniture in all)
        {
            if (furniture != null && SlotNameOf(furniture) is { } name) inUse.Add(FreeSpotName.Root(name));
        }

        if (game.World._InstallPlanManager is { } plans)
        {
            AddRoots(plans.PendingInstallTargets, inUse);
            AddRoots(plans.PendingMoveTargets, inUse);

            if (plans._InstallNodeName_k__BackingField is { Length: > 0 } install) inUse.Add(FreeSpotName.Root(install));
            if (plans._MoveTargetNodeName_k__BackingField is { Length: > 0 } move) inUse.Add(FreeSpotName.Root(move));
        }

        return inUse;
    }

    private static void AddRoots(Il2CppSystem.Collections.Generic.Dictionary<long, string>? targets, HashSet<string> inUse)
    {
        if (targets == null) return;

        foreach (var pair in targets)
        {
            if (pair.Value is { Length: > 0 } name) inUse.Add(FreeSpotName.Root(name));
        }
    }

    // ---- the game ----

    /// <summary>The building spot a piece of furniture stands on, or null.</summary>
    private static string? SlotNameOf(Furniture furniture)
    {
        var slot = AgentTools.GetAgentComponent<SlotComponent>(furniture);

        if (slot == null || slot._SlotType_k__BackingField != PosType.Building) return null;

        var name = slot._SlotName_k__BackingField;

        return string.IsNullOrEmpty(name) ? null : name;
    }

    private static int TypeOf(Il2CppSystem.Collections.Generic.Dictionary<int, Config_Furniture> designs, int configId) =>
        designs.TryGetValue(configId, out var design) && design != null ? design._SlotType_k__BackingField : 0;

    private void Pop(string text)
    {
        if (text.Length == 0) return;

        try
        {
            GameCore.HotUpdate.ReduxUI.Ac_PopText_AddPopText.SendAction(text);
        }
        catch (Exception ex)
        {
            ReportOnce("showing a message", ex);
        }
    }

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }

    /// <summary>The piece waiting for a spot: a move of furniture already placed, or a package.</summary>
    private sealed record Waiting(bool IsMove, long Id, int ConfigId, int Type, string? Self, Pose? SelfPose, string HomeKey);

    /// <summary>A click free placement took, to be handled after the game's click is over.</summary>
    private readonly record struct FreeClick(ClickRoute Route, int Floor, Vector3 Point);

    /// <summary>What stands in the home while a piece waits, and the pieces placed freely among it.</summary>
    private sealed record Snapshot(FreeContext Context, List<FreeObstacle> FreeObstacles, List<StandPoint> FreeStands, Func<int, Footprint> FootprintOf, int Layer);
}
