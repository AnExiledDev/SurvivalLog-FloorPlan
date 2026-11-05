using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The floor dump behind Cheat Menu's Dump floor button: a JSON file and a screenshot of everything free placement and
/// the game's physics see on each floor of the home, to line the grid up with the rooms from evidence on the box. It
/// runs a few seconds after the button, so the player can close the menu first, and on the main thread from the
/// frame update. The dump takes a second or two; it is a developer's tool, so the frame hitch is fine.
/// </summary>
internal sealed class FloorDumper
{
    private const float DelaySeconds = 5f;

    /// <summary>Colliders are probed from this far above the floor, and down to this far below it.</summary>
    private const float RayAbove = 2f;

    private const float RayBelow = 2f;

    /// <summary>The box probed on each square stands this high on the floor, so the floor itself is not in it.</summary>
    private const float BoxBottom = 0.2f;

    private const float BoxTop = 1.8f;

    /// <summary>How far from a square the walkable floor is looked for.</summary>
    private const double WalkReach = 1.5;

    /// <summary>How many parents up a collider's path is written.</summary>
    private const int PathDepth = 4;

    internal static FloorDumper? Instance;

    private readonly FreePlacer _placer;
    private readonly GameHome _game;
    private readonly string _folder;
    private readonly string _version;
    private readonly Action<string> _log;
    private float? _due;

    public FloorDumper(FreePlacer placer, GameHome game, string folder, string version, Action<string> log)
    {
        _placer = placer;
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

        if (_placer.DumpContext(out var reason) is not { } context)
        {
            _log("floor dump: nothing to dump, " + reason);

            return;
        }

        Directory.CreateDirectory(_folder);

        var name = FloorDump.Name(DateTime.Now);
        var colliders = new ColliderTable();
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteNumber("format", 1);
            json.WriteString("mod", _version);
            json.WriteString("time", DateTime.Now.ToString("o"));
            json.WriteString("home", context.HomeKey);
            json.WriteNumber("viewFloor", _game.ViewFloor());
            json.WriteBoolean("pieceWaiting", _placer.IsActive);
            FloorDump.Number(json, "gridStep", context.Step);
            FloorDump.Number(json, "agentRadius", context.AgentRadius);
            FloorDump.Number(json, "minGap", context.MinGap);
            json.WriteBoolean("hasWalk", context.Walk != null);
            json.WriteString("screenshot", name + ".png");

            json.WriteStartArray("layers");

            for (var i = 0; i < 32; i++) json.WriteStringValue(LayerMask.LayerToName(i) ?? "");

            json.WriteEndArray();

            WriteCamera(json);

            json.WriteStartArray("floors");

            foreach (var area in FloorDump.Areas(context.Spots, FloorDump.Margin))
            {
                json.WriteStartObject();
                FloorDump.WriteFloor(json, context, area, FloorDump.Aims(context, area));
                WriteCells(json, area, context.Walk, colliders);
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

        _log($"floor dump written to {path} ({stream.Length / 1024} KB, {colliders.Count} colliders, {clock.ElapsedMilliseconds} ms)");
    }

    /// <summary>
    /// Each square of the area, row by row: how far the walkable floor is (-1 for none in reach) and its height, what a
    /// ray straight down hits (collider and height, nearest first), and what stands in the box over the floor.
    /// </summary>
    private static void WriteCells(Utf8JsonWriter json, DumpArea area, IWalkMesh? walk, ColliderTable colliders)
    {
        var step = FloorDump.CellStep;
        var floorY = (float)area.FloorY;
        var half = new Vector3((float)step * 0.4f, (BoxTop - BoxBottom) / 2, (float)step * 0.4f);
        var cells = area.Cells(step).ToList();

        json.WriteStartObject("cells");
        FloorDump.Number(json, "step", step);
        json.WriteNumber("columns", area.Columns(step));
        json.WriteNumber("rows", area.Rows(step));

        json.WriteStartArray("walk");

        foreach (var (x, z) in cells)
        {
            if (walk?.Nearest(x, area.FloorY, z, WalkReach) is { } point)
            {
                json.WriteNumberValue(FloorDump.Round(Math.Sqrt((point.X - x) * (point.X - x) + (point.Z - z) * (point.Z - z))));
                json.WriteNumberValue(FloorDump.Round(point.Y));
            }
            else
            {
                json.WriteNumberValue(-1);
                json.WriteNumberValue(0);
            }
        }

        json.WriteEndArray();

        json.WriteStartArray("down");

        foreach (var (x, z) in cells)
        {
            json.WriteStartArray();

            var hits = Physics.RaycastAll(new Ray(new Vector3((float)x, floorY + RayAbove, (float)z), Vector3.down), RayAbove + RayBelow, -1, QueryTriggerInteraction.Collide);
            var sorted = new List<(float Distance, int Id, float Y)>();

            foreach (var hit in hits)
            {
                if (hit.collider != null) sorted.Add((hit.distance, colliders.Of(hit.collider), hit.point.y));
            }

            foreach (var (_, id, y) in sorted.OrderBy(h => h.Distance))
            {
                json.WriteNumberValue(id);
                json.WriteNumberValue(FloorDump.Round(y));
            }

            json.WriteEndArray();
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

    /// <summary>The camera the screenshot is taken through, with its matrices, so world points can be drawn on it.</summary>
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
        json.WriteNumber("width", camera.pixelWidth);
        json.WriteNumber("height", camera.pixelHeight);
        Matrix(json, "worldToCamera", camera.worldToCameraMatrix);
        Matrix(json, "projection", camera.projectionMatrix);
        json.WriteEndObject();
    }

    /// <summary>A matrix row by row.</summary>
    private static void Matrix(Utf8JsonWriter json, string name, Matrix4x4 m)
    {
        json.WriteStartArray(name);

        foreach (var value in new[] { m.m00, m.m01, m.m02, m.m03, m.m10, m.m11, m.m12, m.m13, m.m20, m.m21, m.m22, m.m23, m.m30, m.m31, m.m32, m.m33 })
        {
            json.WriteNumberValue(double.IsFinite(value) ? Math.Round(value, 6) : 0);
        }

        json.WriteEndArray();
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
                    var transform = collider.transform;
                    var bounds = collider.bounds;

                    json.WriteString("n", collider.name);
                    json.WriteString("path", PathOf(transform));
                    json.WriteNumber("layer", collider.gameObject.layer);
                    json.WriteString("kind", collider.GetIl2CppType().Name);

                    if (collider.isTrigger) json.WriteBoolean("trigger", true);
                    if (!collider.enabled || !collider.gameObject.activeInHierarchy) json.WriteBoolean("off", true);

                    if (agents != null && agents.GetInstanceId(collider.GetInstanceID()) is var agent and not 0) json.WriteNumber("agent", agent);

                    FloorDump.Numbers(json, "min", bounds.min.x, bounds.min.y, bounds.min.z);
                    FloorDump.Numbers(json, "max", bounds.max.x, bounds.max.y, bounds.max.z);

                    // A box turned with its object: its eight corners, so the floor it covers can be drawn as it stands.
                    if (collider.TryCast<BoxCollider>() is { } box)
                    {
                        var c = box.center;
                        var s = box.size / 2;
                        var corners = new List<double>();

                        foreach (var dx in new[] { -1, 1 })
                        {
                            foreach (var dy in new[] { -1, 1 })
                            {
                                foreach (var dz in new[] { -1, 1 })
                                {
                                    var p = transform.TransformPoint(new Vector3(c.x + dx * s.x, c.y + dy * s.y, c.z + dz * s.z));

                                    corners.Add(p.x);
                                    corners.Add(p.y);
                                    corners.Add(p.z);
                                }
                            }
                        }

                        FloorDump.Numbers(json, "corners", corners.ToArray());
                    }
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
