using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Reads the loaded home from the game: whether its Layout screen is up, whose home it is, which floor is in view, and
/// its spots. Each spot is a child of the scene node "BuildingPos", named like its MapSlot row; the node is there,
/// switched off, whenever a home is loaded. Every read fails soft and is reported once.
/// </summary>
internal sealed class GameHome
{
    public const string SpotRootName = "BuildingPos";

    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();
    private BattleLogicWorld? _world;

    public GameHome(Action<string> log)
    {
        _log = log;
    }

    public bool IsInLayout() => World()?._IsPlanMode_k__BackingField == true;

    /// <summary>The floor the Layout screen shows, as the game counts it, or 0 when it cannot be read.</summary>
    public int ViewFloor() => World()?._CurrentViewFloorId_k__BackingField ?? 0;

    /// <summary>The character being played, by PlayerSelect id, or 0 before the game has its configs.</summary>
    public int PlayerSelectId()
    {
        try
        {
            return GameSingleton.IsCreated<ConfigManager>() ? ConfigManager.GetCurrentPlayerSelectId() : 0;
        }
        catch (Exception ex)
        {
            ReportOnce("character check", ex);

            return 0;
        }
    }

    /// <summary>
    /// The home the save is in, or the one it is about to load: the character's PlayerSelect id, or the lighthouse's id.
    /// 0 before the game has a save.
    /// </summary>
    public int HomeId()
    {
        try
        {
            return GameSingleton.IsCreated<GameSaveManager>() ? ChallengeHomeRules.GetCurrentHomeId() : 0;
        }
        catch (Exception ex)
        {
            ReportOnce("home check", ex);

            return 0;
        }
    }

    /// <summary>
    /// The home's spots as the game made them, before any layout, or null when no scene has a BuildingPos node. Spots
    /// Floor Plan made, and the places and sizes it changed, are read back as the game had them.
    /// </summary>
    public List<GameSpot>? ReadSpots(LiveSpots live)
    {
        try
        {
            if (SpotRoot() is not { } root) return null;

            var slots = GameSingleton.Existing<ConfigManager>()?._mapSlotByName;
            var spots = new List<GameSpot>();

            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                var name = child.name;

                if (!LiveRows.IsGameSpot(name) || slots == null || !slots.TryGetValue(name, out var slot) || slot == null) continue;

                var row = live.OriginalRow(name);
                var pose = live.OriginalMarker(name) ?? PoseOf(child);

                spots.Add(row is { } game ? new GameSpot(name, game.Type, game.Map, game.Room, pose) : new GameSpot(name, slot.Type, slot.MapID, slot.Room, pose));
            }

            return spots;
        }
        catch (Exception ex)
        {
            ReportOnce("spot read", ex);

            return null;
        }
    }

    /// <summary>
    /// The holder of the spot boxes in the home on screen. The game keeps the homes it left for later use, so a search over
    /// the scenes can find an old one: the map the game shows is asked first, and searched for only when there is none yet.
    /// </summary>
    public static Transform? SpotRoot() => LayoutScreen.Search()?.MapRootTransform is { } map ? map.Find(SpotRootName) : SearchScenes();

    /// <summary>The object id of the holder in the map on screen, or zero before the game has one or when the map has no spots.</summary>
    public static int SpotRootInUse() => LayoutScreen.Search()?.MapRootTransform is { } map && map.Find(SpotRootName) is { } root ? root.GetInstanceID() : 0;

    /// <summary>
    /// The map root is a scene's root object or sits one level down; BuildingPos is its child. Transform.Find also finds
    /// switched-off children.
    /// </summary>
    private static Transform? SearchScenes()
    {
        for (var s = 0; s < SceneManager.sceneCount; s++)
        {
            var scene = SceneManager.GetSceneAt(s);

            if (!scene.isLoaded) continue;

            foreach (var top in scene.GetRootGameObjects())
            {
                var transform = top.transform;

                if (transform.Find(SpotRootName) is { } direct) return direct;

                for (var c = 0; c < transform.childCount; c++)
                {
                    if (transform.GetChild(c).Find(SpotRootName) is { } nested) return nested;
                }
            }
        }

        return null;
    }

    public static Pose PoseOf(Transform transform)
    {
        var position = transform.position;
        var angles = transform.rotation.eulerAngles;

        return new Pose(position.x, position.y, position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
    }

    /// <summary>The camera's facing on the ground, for nudges; the world's forward when there is no camera.</summary>
    public static (double X, double Z) CameraForward()
    {
        var camera = Camera.main;

        if (camera == null) return (0, 1);

        var forward = camera.transform.forward;

        return (forward.x, forward.z);
    }

    /// <summary>The world, read through its field so the per-frame Layout check allocates nothing.</summary>
    private BattleLogicWorld? World()
    {
        try
        {
            var pointer = GameSingleton.Pointer<BattleLogicWorld>();

            if (pointer == IntPtr.Zero) return _world = null;
            if (_world is not { } world || world.Pointer != pointer) _world = world = BaseSingleton<BattleLogicWorld>.Instance;

            return world;
        }
        catch (Exception ex)
        {
            ReportOnce("Layout check", ex);

            return null;
        }
    }

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
