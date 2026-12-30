using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>A click on the world: the mouse's ray, and the spot box and the floor under it, null for none.</summary>
internal sealed record WorldClick(string? Spot, SurfaceRay Ray, SurfaceHit? Floor);

/// <summary>What the left mouse button did this frame, for a press that started on the world and not on a window.</summary>
internal enum PointerState
{
    /// <summary>No press on the world is going on.</summary>
    None,

    /// <summary>The button went down on the world this frame.</summary>
    Pressed,

    /// <summary>A press on the world is still held.</summary>
    Held,

    /// <summary>The button came up this frame after a press on the world.</summary>
    Released,
}

/// <summary>
/// While the editor is open, a click on the world belongs to it: the game's click (CameraManager.OnSelectModel, which
/// opens a spot's furniture list or picks up a piece) is skipped, and what the click landed on is queued for the next
/// frame. Presses, holds and releases are read with <see cref="Poll"/>, and while a piece is dragged the camera holds
/// still (<see cref="IsHoldingCamera"/>). Preview and drop both use the game's camera. Static because a Harmony prefix
/// has nowhere else to look.
/// </summary>
internal static class ClickCatcher
{
    /// <summary>CameraManager's own reach for a click.</summary>
    private const float Reach = 150f;

    private static readonly Queue<WorldClick> Clicks = new();

    /// <summary>Clicks for the piece being placed. Kept apart from the editor's, which are read on the Layout screen even while the editor is closed.</summary>
    private static readonly Queue<WorldClick> PlacingClicks = new();

    /// <summary>Kept and reused, so reading the floor under the mouse every frame makes no garbage.</summary>
    private static readonly Il2CppStructArray<RaycastHit> FloorHits = new(16);

    private static PatchKit? _hooks;
    private static CameraManager? _cameras;
    private static bool _isHeld;
    private static bool _isCatching;
    private static bool _isPlacing;

    /// <summary>Set by the session while the editor is open on the Layout screen.</summary>
    public static bool IsCatching
    {
        get => _isCatching;
        set
        {
            _isCatching = value;

            if (value) return;

            _isHeld = false;
            IsHoldingCamera = false;
        }
    }

    /// <summary>
    /// Set while a piece that can go anywhere waits to be placed. A click on a normal spot box still goes to the game, and
    /// so does every click while the game is busy with something else. The editor comes first when both are on.
    /// </summary>
    public static bool IsPlacing
    {
        get => _isPlacing;
        set
        {
            _isPlacing = value;
            PlacingClicks.Clear();
        }
    }

    /// <summary>Set while the piece being placed came from another mod. The game doesn't know about it, so a click on a normal spot box is for the piece too.</summary>
    public static bool IsTakingSpots { get; set; }

    /// <summary>
    /// Whether a ray meets the piece that is set down and not placed yet. Such a click is for the piece, even with one of
    /// the game's spot boxes in the same place.
    /// </summary>
    public static Func<SurfaceRay, bool>? IsOnPiece { get; set; }

    /// <summary>The floor the Layout screen shows. Only that floor counts for a click or the mouse.</summary>
    public static int ViewFloor { get; set; }

    /// <summary>
    /// Set by the session while a piece is dragged: the game's camera does not move with the mouse. It is let go when
    /// the editor stops catching.
    /// </summary>
    public static bool IsHoldingCamera { get; set; }

    public static void Apply(PatchKit hooks)
    {
        _hooks = hooks;
        hooks.Patch(typeof(ClickCatcher), typeof(CameraManager), "OnSelectModel", new[] { typeof(Vector2) }, prefix: nameof(Catch),
            done: "listening for clicks on the world",
            consequence: "clicks on spots and floors will not reach the editor");
        hooks.Patch(typeof(ClickCatcher), typeof(CameraManager), "OnTouchCameraChange", new[] { typeof(Vector2) }, prefix: nameof(HoldCamera),
            done: "holding the camera still while a piece is dragged",
            consequence: "the camera will move while a piece is dragged");
    }

    public static bool TryTake(out WorldClick click) => Clicks.TryDequeue(out click!);

    public static void Clear() => Clicks.Clear();

    /// <summary>The next click for the piece being placed.</summary>
    public static bool TryTakePlacing(out WorldClick click) => PlacingClicks.TryDequeue(out click!);

    /// <summary>
    /// What the left mouse button did this frame. Call it once a frame while the editor catches clicks. A press over one
    /// of the game's windows, or over the editor's page, is not a press on the world and gives <see cref="PointerState.None"/>
    /// until the button is let go.
    /// </summary>
    public static PointerState Poll()
    {
        if (!_isCatching)
        {
            _isHeld = false;

            return PointerState.None;
        }

        if (_isHeld)
        {
            if (Input.GetMouseButton(0)) return PointerState.Held;

            _isHeld = false;

            return PointerState.Released;
        }

        if (!Input.GetMouseButtonDown(0) || IsOverWindow()) return PointerState.None;

        _isHeld = true;

        return PointerState.Pressed;
    }

    /// <summary>Whether a press on the world is held now.</summary>
    public static bool IsHeld => _isHeld;

    /// <summary>The spot box under that screen point, the same one a click there would report, or null.</summary>
    public static string? SpotUnder(Vector3 mouse)
    {
        var camera = GameCamera();

        return camera == null ? null : SpotHit(camera.ScreenPointToRay(mouse));
    }

    /// <summary>The ray from the game's camera through that screen point, false when there is no camera.</summary>
    public static bool TryRay(Vector3 mouse, out SurfaceRay ray)
    {
        var camera = GameCamera();

        if (camera == null)
        {
            ray = default;

            return false;
        }

        ray = RayOf(camera.ScreenPointToRay(mouse));

        return true;
    }

    private static SurfaceRay RayOf(Ray ray)
    {
        var (o, d) = (ray.origin, ray.direction);

        return new SurfaceRay(o.x, o.y, o.z, d.x, d.y, d.z);
    }

    /// <summary>The floor in view under the mouse, as a hit the surface rules can weigh against a wall. Null when there is none.</summary>
    public static SurfaceHit? FloorUnder(Vector3 mouse)
    {
        var camera = GameCamera();

        return camera == null ? null : FloorUnder(camera.ScreenPointToRay(mouse));
    }

    private static SurfaceHit? FloorUnder(Ray ray)
    {
        var (floor, point) = FloorHit(ray);

        if (floor == 0) return null;

        var distance = Vector3.Distance(ray.origin, point);

        return new SurfaceHit(Surface.Floor, floor, (point.x, point.y, point.z), (0, 1, 0), null, distance);
    }

    /// <summary>
    /// The camera the game draws the home with, the same one its own clicks use. Camera.main can be another camera, so it
    /// is only the last resort.
    /// </summary>
    private static Camera? GameCamera()
    {
        if (_cameras != null && _cameras.main is { } seen && seen != null) return seen;

        if (GameSingleton.IsCreated<BattleShowWorld>() && BaseSingleton<BattleShowWorld>.Instance?.__CameraManager_k__BackingField is { } cameras)
        {
            _cameras = cameras;

            if (cameras.main is { } game && game != null) return game;
        }

        return Camera.main;
    }

    /// <summary>Whether the mouse is over a window and not the world. This is the game's check, worked out once a frame.</summary>
    public static bool IsOverWindow()
    {
        try
        {
            return MouseRaycastService.IsPointerOverUI();
        }
        catch (Exception ex)
        {
            _hooks?.Fail("checking whether the mouse is over a window, a press counts as on the world", ex);

            return false;
        }
    }

    /// <summary>Never throws into the game: on any failure the click goes on to the game as if the mod were not here.</summary>
    private static bool Catch(CameraManager __instance, Vector2 screenPosition)
    {
        if (!_isCatching && !_isPlacing) return true;

        try
        {
            _cameras = __instance;

            var camera = __instance.main;

            if (camera == null) return true;

            var ray = camera.ScreenPointToRay(new Vector3(screenPosition.x, screenPosition.y, 0f));

            var spot = SpotHit(ray);

            if (!_isCatching)
            {
                if (IsGameBusy(__instance)) return true;
                if (IsOnPiece?.Invoke(RayOf(ray)) == true) spot = null;
                if (spot != null && !IsTakingSpots) return true;
            }

            (_isCatching ? Clicks : PlacingClicks).Enqueue(new WorldClick(spot, RayOf(ray), FloorUnder(ray)));

            return false;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("reading a click, it was passed on to the game", ex);

            return true;
        }
    }

    /// <summary>Whether the game wants the click for something else: moving several pieces at once, a photo, aiming or painting.</summary>
    private static bool IsGameBusy(CameraManager cameras) =>
        cameras._batchDragging || cameras._isPhotoMode || cameras.IsPointAimMode || cameras.IsRenovationPlanMode
        || GameSingleton.Existing<BattleLogicWorld>()?._InstallPlanManager?._IsBatchLayoutActive_k__BackingField == true;

    /// <summary>The same check for the outline, which should not show when a click would go to the game.</summary>
    public static bool IsGameBusy() => _cameras != null && IsGameBusy(_cameras);

    /// <summary>Skips the game's camera move while a piece is dragged. Never throws into the game.</summary>
    private static bool HoldCamera() => !(_isCatching && IsHoldingCamera);

    /// <summary>The nearest spot box under the click: one of the game's, or one of the editor's own boxes.</summary>
    private static string? SpotHit(Ray ray)
    {
        var hits = Physics.RaycastAll(ray, Reach, GameLayer.Building_HitLayer);
        string? nearest = null;
        var best = float.MaxValue;

        foreach (var hit in hits)
        {
            if (hit.distance >= best || hit.collider == null) continue;
            if (SpotOf(hit.collider.transform) is not { } name) continue;

            (nearest, best) = (name, hit.distance);
        }

        return nearest;
    }

    private static string? SpotOf(Transform? transform)
    {
        for (var depth = 0; transform != null && depth < 6; depth++, transform = transform.parent)
        {
            if (Ghosts.SpotOf(transform.name) is { } ghost) return ghost;

            var parent = transform.parent;

            if (parent != null && parent.name == GameHome.SpotRootName) return transform.name;
        }

        return null;
    }

    /// <summary>
    /// The nearest floor in view under the ray and the point on it, 0 when the ray missed it. A floor above or below the
    /// one in view does not count, so the mouse never lands on a floor the player cannot see.
    /// </summary>
    private static (int Floor, Vector3 Point) FloorHit(Ray ray)
    {
        var count = Physics.RaycastNonAlloc(ray, FloorHits, Reach, GameLayer.GroundBox_HitLayer, QueryTriggerInteraction.UseGlobal);
        var best = float.MaxValue;
        var result = (0, Vector3.zero);
        var view = ViewFloor;
        var isViewKnown = Floors.IsKnown(view);

        for (var i = 0; i < count && i < FloorHits.Length; i++)
        {
            var hit = FloorHits[i];
            var collider = hit.collider;

            if (hit.distance >= best || collider == null) continue;

            var floor = Floors.OfGroundBox(collider.name);

            if (floor == 0 && isViewKnown) floor = view;
            if (isViewKnown && floor != view) continue;

            best = hit.distance;
            result = (floor, hit.point);
        }

        return result;
    }
}
