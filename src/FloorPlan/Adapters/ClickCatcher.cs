using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Show;
using HarmonyLib;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>What a click on the world landed on while the editor was open: a spot's box, a floor, both or neither.</summary>
internal sealed record WorldClick(string? Spot, int Floor, Vector3 FloorPoint);

/// <summary>
/// While the editor is open, a click on the world belongs to it: the game's own click (CameraManager.OnSelectModel, which
/// opens a spot's furniture list or picks up a piece) is skipped, and what the click landed on is queued for the next
/// frame. While it is closed, free placement may take a click instead (FreeRoute). Static because a Harmony prefix has
/// nowhere else to look.
/// </summary>
internal static class ClickCatcher
{
    /// <summary>CameraManager's own reach for a click.</summary>
    private const float Reach = 150f;

    private static readonly Queue<WorldClick> Clicks = new();
    private static Action<string> _log = _ => { };
    private static bool _hasReportedFailure;

    /// <summary>Set by the session while the editor is open on the Layout screen.</summary>
    public static bool IsCatching { get; set; }

    /// <summary>The floor the Layout screen shows, for a floor click whose collider is not named after one.</summary>
    public static int ViewFloor { get; set; }

    /// <summary>
    /// Set by free placement while a package or a move waits and the editor is closed: given the click's ray, true when
    /// it took the click, so the game's own is skipped.
    /// </summary>
    public static Func<Ray, bool>? FreeRoute { get; set; }

    public static void Apply(Harmony harmony, Action<string> log)
    {
        _log = log;

        try
        {
            harmony.Patch(AccessTools.Method(typeof(CameraManager), "OnSelectModel", new[] { typeof(Vector2) }), prefix: new HarmonyMethod(typeof(ClickCatcher), nameof(Catch)));
            log("listening for clicks on the world");
        }
        catch (Exception ex)
        {
            log(HookFailure.Prefix + " CameraManager.OnSelectModel, clicks on spots and floors will not reach the editor: " + ex.Message);
        }
    }

    public static bool TryTake(out WorldClick click) => Clicks.TryDequeue(out click!);

    public static void Clear() => Clicks.Clear();

    /// <summary>Never throws into the game: on any failure the click goes on to the game as if the mod were not here.</summary>
    private static bool Catch(CameraManager __instance, Vector2 screenPosition)
    {
        if (!IsCatching && FreeRoute == null) return true;

        try
        {
            var camera = __instance.main;

            if (camera == null) return true;

            var ray = camera.ScreenPointToRay(new Vector3(screenPosition.x, screenPosition.y, 0f));

            if (!IsCatching) return FreeRoute is not { } route || !route(ray);

            var (floor, point, _) = FloorHit(ray);

            Clicks.Enqueue(new WorldClick(SpotHit(ray), floor, point));

            return false;
        }
        catch (Exception ex)
        {
            if (!_hasReportedFailure) _log("reading a click failed, it was passed on to the game (reported once): " + ex);

            _hasReportedFailure = true;

            return true;
        }
    }

    /// <summary>The nearest spot box under the click: one of the game's, or one of the editor's own boxes.</summary>
    internal static string? SpotHit(Ray ray)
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
    /// The nearest floor under the click, the floor it belongs to (0 when the click missed every floor) and how far along
    /// the ray it is.
    /// </summary>
    internal static (int Floor, Vector3 Point, float Distance) FloorHit(Ray ray)
    {
        var hits = Physics.RaycastAll(ray, Reach, GameLayer.GroundBox_HitLayer);
        var best = float.MaxValue;
        var result = (0, Vector3.zero, float.MaxValue);

        foreach (var hit in hits)
        {
            if (hit.distance >= best || hit.collider == null) continue;

            best = hit.distance;
            result = (FloorOf(hit.collider), hit.point, hit.distance);
        }

        return result;
    }

    /// <summary>The floor a ground collider belongs to: by its name, else the floor the Layout screen shows, else 0.</summary>
    internal static int FloorOf(Collider collider)
    {
        var floor = Floors.OfGroundBox(collider.name);

        return floor == 0 && Floors.IsKnown(ViewFloor) ? ViewFloor : floor;
    }

    /// <summary>
    /// How far along the ray the nearest piece of furniture is, or null: anything the game's own clicks hit that its
    /// collider map knows as an agent.
    /// </summary>
    internal static float? FurnitureHit(Ray ray)
    {
        if (!GameSingleton.IsCreated<BattleShowWorld>()) return null;

        var colliders = BaseSingleton<BattleShowWorld>.Instance?.__ColliderMapManager_k__BackingField;

        if (colliders == null) return null;

        var hits = Physics.RaycastAll(ray, Reach, GameLayer.All_HitLayer);
        float? nearest = null;

        foreach (var hit in hits)
        {
            if (hit.collider == null || nearest is { } best && hit.distance >= best) continue;

            if (colliders.GetInstanceId(hit.collider.GetInstanceID()) != 0) nearest = hit.distance;
        }

        return nearest;
    }
}
