using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;
using UnityEngine.AI;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// The floor dump behind Cheat Menu's Dump floor button: a JSON file and a screenshot of each floor of the home, with
/// its spots, doors, placed furniture, walkable floor and the colliders over it, to plan the home's spots from
/// evidence on the box. It runs a few seconds after the button, so the player can close the menu first, and on the
/// main thread from the frame update. The dump takes a second or two; it is a developer's tool, so the hitch is fine.
/// </summary>
internal sealed class FloorDumper
{
    private const float DelaySeconds = 5f;

    /// <summary>The box probed on each square stands this high on the floor, so the floor itself is not in it.</summary>
    private const float BoxBottom = 0.2f;

    private const float BoxTop = 1.8f;

    /// <summary>How far from a square the walkable floor is looked for.</summary>
    private const float WalkReach = 1.5f;

    /// <summary>Half the side of the square kept clear where packages are put down.</summary>
    private const double UnloadHalf = 0.5;

    /// <summary>How many parents up a collider's path is written.</summary>
    private const int PathDepth = 4;

    /// <summary>Every NavMesh area, for when the character's own filter can't be used.</summary>
    private const int AllAreas = -1;

    internal static FloorDumper? Instance;

    private readonly GameHome _game;
    private readonly string _folder;
    private readonly string _version;
    private readonly Action<string> _log;
    private float? _due;

    public FloorDumper(GameHome game, string folder, string version, Action<string> log)
    {
        _game = game;
        _folder = folder;
        _version = version;
        _log = log;
    }

    /// <summary>Starts the countdown to a dump; the answer is shown in Cheat Menu's log.</summary>
    public string Arm()
    {
        _due = Time.unscaledTime + DelaySeconds;

        return $"Dumping the floor in {DelaySeconds:0} seconds: close this menu now. Files go to {_folder}";
    }

    /// <summary>Called every frame.</summary>
    public void Update()
    {
        if (_due is not { } due || Time.unscaledTime < due) return;

        _due = null;

        try
        {
            Dump();
        }
        catch (Exception ex)
        {
            _log("floor dump failed: " + ex);
        }
    }

    private void Dump()
    {
        var clock = Stopwatch.StartNew();

        if (Homes.Find(_game.PlayerSelectId()) is not { } home)
        {
            _log("floor dump: nothing to dump, not in one of the homes");

            return;
        }

        var world = GameSingleton.Existing<BattleLogicWorld>();
        var config = GameSingleton.Existing<ConfigManager>();
        var agents = world?._AgentManager;
        var map = config?._customCache_k__BackingField?._MapConfig_k__BackingField;

        if (world == null || config == null || agents == null || map == null || ReadSpots(config) is not { Count: > 0 } spots)
        {
            _log("floor dump: nothing to dump, the home's spots can't be read");

            return;
        }

        var obstacles = FloorDump.SpotObstacles(spots);

        AddFurniture(world, config, agents, obstacles);
        AddUnloadPoints(map, obstacles);

        var walk = Walk(agents.GetLeadingRole());

        Directory.CreateDirectory(_folder);

        var name = FloorDump.Name(DateTime.Now);
        var colliders = new ColliderTable();
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteNumber("format", 2);
            json.WriteString("mod", _version);
            json.WriteString("time", DateTime.Now.ToString("o"));
            json.WriteString("home", home.Key);
            json.WriteNumber("playerSelectId", home.Id);
            json.WriteNumber("viewFloor", _game.ViewFloor());
            json.WriteBoolean("hasWalk", walk != null);
            json.WriteString("screenshot", name + ".png");

            WriteCamera(json);

            json.WriteStartArray("floors");

            foreach (var area in FloorDump.Areas(spots, FloorDump.Margin))
            {
                json.WriteStartObject();
                FloorDump.WriteFloor(json, area, spots, obstacles);
                WriteCells(json, area, walk, colliders);
                json.WriteEndObject();
            }

            json.WriteEndArray();

            colliders.Write(json);
            json.WriteNumber("ms", clock.ElapsedMilliseconds);
            json.WriteEndObject();
        }

        var path = Path.Combine(_folder, name + ".json");

        File.WriteAllBytes(path, stream.ToArray());
        ScreenCapture.CaptureScreenshot(Path.Combine(_folder, name + ".png"), 1);
        Prune();

        _log($"floor dump of {home.Key} written to {path} ({stream.Length / 1024} KB, {colliders.Count} colliders, {clock.ElapsedMilliseconds} ms)");
    }

    /// <summary>Every spot as it stands now, Floor Plan's own and its moves and sizes included.</summary>
    private static List<GameSpot>? ReadSpots(ConfigManager config)
    {
        if (GameHome.SpotRoot() is not { } root || config._mapSlotByName is not { } rows) return null;

        var spots = new List<GameSpot>();

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);

            if (child.name.StartsWith(LiveRows.PackageBankPrefix, StringComparison.Ordinal) || !rows.TryGetValue(child.name, out var row) || row == null) continue;

            spots.Add(new GameSpot(child.name, row.Type, row.MapID, row.Room, GameHome.PoseOf(child)));
        }

        return spots;
    }

    /// <summary>The spots furniture stands on or is on its way to, each with the floor its piece covers.</summary>
    private void AddFurniture(BattleLogicWorld world, ConfigManager config, AgentManager agents, List<DumpObstacle> obstacles)
    {
        var poses = new Dictionary<string, Pose?>();

        try
        {
            if (agents.GetAllFurnitures() is { } all)
            {
                foreach (var furniture in all)
                {
                    if (furniture == null || !furniture._IsShow_k__BackingField) continue;

                    var slot = AgentTools.GetAgentComponent<SlotComponent>(furniture);

                    if (slot == null || slot._SlotType_k__BackingField != PosType.Building || slot._SlotName_k__BackingField is not { Length: > 0 } name || !IsWhole(name)) continue;

                    var transform = AgentTools.GetAgentComponent<TransformComponent>(furniture);

                    poses[name] = transform == null ? null : ToPose(transform.Position, transform.Rotation);
                }
            }

            if (world._InstallPlanManager is { } plans)
            {
                AddTargets(plans.PendingInstallTargets, poses);
                AddTargets(plans.PendingMoveTargets, poses);
            }
        }
        catch (Exception ex)
        {
            _log("floor dump: placed furniture can't be read, the dump has none: " + ex.Message);
        }

        foreach (var (name, pose) in poses)
        {
            var type = config.GetMapSlotTypeByName(name);

            if (!SlotTypes.StandsOnFloor(type)) continue;

            var at = pose ?? SpotPose(name);

            if (at is { } p) obstacles.Add(new DumpObstacle(name, FloorDump.Furniture, p.Y, FloorDump.Quad(FloorDump.FootprintOf(type), p)));
        }
    }

    private static void AddTargets(Il2CppSystem.Collections.Generic.Dictionary<long, string>? targets, Dictionary<string, Pose?> poses)
    {
        if (targets == null) return;

        foreach (var pair in targets)
        {
            if (pair.Value is { Length: > 0 } name && IsWhole(name) && !poses.ContainsKey(name)) poses[name] = null;
        }
    }

    /// <summary>A spot name of the home's own spots, not one on a piece of furniture.</summary>
    private static bool IsWhole(string name) => name.IndexOf('/') < 0 && name.IndexOf(':') < 0;

    private static Pose? SpotPose(string name) => GameHome.SpotRoot()?.Find(name) is { } spot ? GameHome.PoseOf(spot) : null;

    private static Pose ToPose(Vector3 position, Quaternion rotation)
    {
        var angles = rotation.eulerAngles;

        return new Pose(position.x, position.y, position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
    }

    /// <summary>Where packages are put down when they arrive by the door.</summary>
    private void AddUnloadPoints(Config_Map map, List<DumpObstacle> obstacles)
    {
        try
        {
            if (map._PackageNodeMap_k__BackingField is not { } points) return;

            foreach (var point in points)
            {
                if (point.Key == null || !VehicleConfig.IsDoorBoxUnloadPoint(point.Key)) continue;

                var at = point.Value;

                obstacles.Add(new DumpObstacle(point.Key, FloorDump.Unload, at.y, FloorDump.Square(at.x, at.z, UnloadHalf)));
            }
        }
        catch (Exception ex)
        {
            _log("floor dump: where packages are put down can't be read: " + ex.Message);
        }
    }

    /// <summary>The player character's NavMesh filter, so the walkable floor is the floor they walk; null reads every area.</summary>
    private NavMeshQueryFilter? Walk(LeadingRole? role)
    {
        if (role == null) return null;

        try
        {
            return AgentTools.GetAgentComponent<TransformComponent>(role)?.GetNavQueryFilter();
        }
        catch (Exception ex)
        {
            _log("floor dump: the character's NavMesh filter can't be read, every walkable area is used: " + ex.Message);

            return null;
        }
    }

    /// <summary>
    /// Each square of the area, row by row: how far the walkable floor is (-1 for none in reach) and its height, and
    /// what stands in the box over the floor.
    /// </summary>
    private void WriteCells(Utf8JsonWriter json, DumpArea area, NavMeshQueryFilter? filter, ColliderTable colliders)
    {
        var step = FloorDump.CellStep;
        var floorY = (float)area.FloorY;
        var half = new Vector3((float)step * 0.4f, (BoxTop - BoxBottom) / 2, (float)step * 0.4f);
        var cells = area.Cells(step).ToList();
        var useFilter = filter != null;

        json.WriteStartObject("cells");
        FloorDump.Number(json, "step", step);
        json.WriteNumber("columns", area.Columns(step));
        json.WriteNumber("rows", area.Rows(step));

        json.WriteStartArray("walk");

        foreach (var (x, z) in cells)
        {
            var at = new Vector3((float)x, floorY, (float)z);
            bool found;
            NavMeshHit hit;

            if (useFilter && filter is { } own)
            {
                try
                {
                    found = NavMesh.SamplePosition(at, out hit, WalkReach, own);
                }
                catch (Exception ex)
                {
                    useFilter = false;
                    _log("floor dump: the NavMesh can't be read with the character's filter, every walkable area is used: " + ex.Message);
                    found = NavMesh.SamplePosition(at, out hit, WalkReach, AllAreas);
                }
            }
            else
            {
                found = NavMesh.SamplePosition(at, out hit, WalkReach, AllAreas);
            }

            if (found)
            {
                var p = hit.position;

                json.WriteNumberValue(FloorDump.Round(Math.Sqrt((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z))));
                json.WriteNumberValue(FloorDump.Round(p.y));
            }
            else
            {
                json.WriteNumberValue(-1);
                json.WriteNumberValue(0);
            }
        }

        json.WriteEndArray();

        json.WriteStartArray("over");

        foreach (var (x, z) in cells)
        {
            json.WriteStartArray();

            var center = new Vector3((float)x, floorY + (BoxBottom + BoxTop) / 2, (float)z);

            foreach (var collider in Physics.OverlapBox(center, half, Quaternion.identity, -1, QueryTriggerInteraction.Collide))
            {
                if (collider != null) json.WriteNumberValue(colliders.Of(collider));
            }

            json.WriteEndArray();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    /// <summary>The camera the screenshot is taken through, so world points can be matched to it.</summary>
    private static void WriteCamera(Utf8JsonWriter json)
    {
        Camera? camera = null;

        if (GameSingleton.IsCreated<BattleShowWorld>() && BaseSingleton<BattleShowWorld>.Instance?.__CameraManager_k__BackingField?.main is { } game && game != null) camera = game;
        if (camera == null) camera = Camera.main;
        if (camera == null) return;

        var at = camera.transform.position;
        var turn = camera.transform.eulerAngles;

        json.WriteStartObject("camera");
        FloorDump.Numbers(json, "position", at.x, at.y, at.z);
        FloorDump.Numbers(json, "euler", turn.x, turn.y, turn.z);
        FloorDump.Number(json, "fov", camera.fieldOfView);
        json.WriteBoolean("orthographic", camera.orthographic);
        FloorDump.Number(json, "orthographicSize", camera.orthographicSize);
        json.WriteEndObject();
    }

    private void Prune()
    {
        var names = Directory.GetFiles(_folder, "*.json").Select(Path.GetFileNameWithoutExtension).OfType<string>();

        foreach (var old in FloorDump.ToDelete(names, FloorDump.Keep))
        {
            foreach (var extension in new[] { ".json", ".png" })
            {
                var file = Path.Combine(_folder, old + extension);

                if (File.Exists(file)) File.Delete(file);
            }
        }
    }

    /// <summary>Every collider the probes met, once each, by a number the cells use.</summary>
    private sealed class ColliderTable
    {
        private readonly Dictionary<int, int> _index = new();
        private readonly List<Collider> _colliders = new();

        public int Count => _colliders.Count;

        public int Of(Collider collider)
        {
            var key = collider.GetInstanceID();

            if (_index.TryGetValue(key, out var known)) return known;

            _index[key] = _colliders.Count;
            _colliders.Add(collider);

            return _colliders.Count - 1;
        }

        /// <summary>Name, path, layer, kind, whether it is a trigger or switched off, the game agent it belongs to, and its box.</summary>
        public void Write(Utf8JsonWriter json)
        {
            ColliderMapManager? agents = null;

            try
            {
                if (GameSingleton.IsCreated<BattleShowWorld>()) agents = BaseSingleton<BattleShowWorld>.Instance?.__ColliderMapManager_k__BackingField;
            }
            catch (Exception)
            {
                agents = null;
            }

            json.WriteStartArray("colliders");

            foreach (var collider in _colliders)
            {
                json.WriteStartObject();

                try
                {
                    var bounds = collider.bounds;

                    json.WriteString("n", collider.name);
                    json.WriteString("path", PathOf(collider.transform));
                    json.WriteNumber("layer", collider.gameObject.layer);
                    json.WriteString("kind", collider.GetIl2CppType().Name);

                    if (collider.isTrigger) json.WriteBoolean("trigger", true);
                    if (!collider.enabled || !collider.gameObject.activeInHierarchy) json.WriteBoolean("off", true);

                    if (agents != null && agents.GetInstanceId(collider.GetInstanceID()) is var agent and not 0) json.WriteNumber("agent", agent);

                    FloorDump.Numbers(json, "min", bounds.min.x, bounds.min.y, bounds.min.z);
                    FloorDump.Numbers(json, "max", bounds.max.x, bounds.max.y, bounds.max.z);
                }
                catch (Exception ex)
                {
                    json.WriteString("error", ex.Message);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        private static string PathOf(Transform transform)
        {
            var names = new List<string>();
            var at = transform;

            for (var i = 0; i <= PathDepth && at != null; i++)
            {
                names.Add(at.name);
                at = at.parent;
            }

            names.Reverse();

            return string.Join("/", names);
        }
    }
}
