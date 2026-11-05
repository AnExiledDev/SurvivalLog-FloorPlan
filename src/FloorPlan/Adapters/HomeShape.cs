using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The home's own walls, railings, props and floor as its physics has them, for free placement. Furniture placed in the
/// home (under the game's FurnitureRoot) is no wall, and is marked as placed where it is in the way: free placement
/// checks what stands on a spot against the spots, and the rest by its colliders. The piece being moved is left out
/// (its collider map id is the agent id the game moves). The home's floor is
/// the big slab of ground under the game's own floor spots. The scene does not change while a piece waits, so what is
/// read is kept until the next piece. Every read fails soft: a read that throws counts as nothing there, and the first
/// failure is logged.
/// </summary>
internal sealed class HomeShape : IHomeShape
{
    /// <summary>The root of the furniture placed in the home.</summary>
    private const string FurnitureRootName = "FurnitureRoot";

    /// <summary>The floor is looked for from this far above it, down to as far below.</summary>
    private const float RayAbove = 0.5f;

    private const float RayLength = 1.0f;

    /// <summary>A slab is a floor when its top is this close to a floor spot's height...</summary>
    private const float SlabReach = 0.15f;

    /// <summary>...and it is at least this wide both ways.</summary>
    private const float MinSlab = 2.0f;

    /// <summary>Walls are looked for this far around a floor's spots.</summary>
    private const float WallMargin = 3.0f;

    /// <summary>What is in the way is looked for from this high over the floor to this high: above the floor, below what hangs on a wall.</summary>
    private const float BlockLow = 0.08f;

    private const float BlockHigh = 1.0f;

    /// <summary>A box looked in is at least this thick each way, so a thin square still finds what stands in it.</summary>
    private const float MinHalf = 0.01f;

    /// <summary>Kept answers are dropped past this many, so a long wait does not grow without end.</summary>
    private const int MaxKept = 20000;

    /// <summary>Collider names too plain to say what they are; the name of what they belong to is shown with them.</summary>
    private static readonly HashSet<string> PlainNames = new(StringComparer.OrdinalIgnoreCase) { "Cube", "Collider", "Box", "Click", "Col", "Mesh" };

    private readonly IReadOnlyList<GameSpot> _spots;
    private readonly Action<string> _log;
    private readonly int _wallMask;
    private readonly int _blockMask;
    private readonly int _floorMask;
    private readonly Dictionary<int, HashSet<int>> _slabs = new();
    private readonly Dictionary<(int, long), IReadOnlyList<SceneBox>> _boxes = new();
    private readonly Dictionary<int, bool> _isPlaced = new();
    private readonly Dictionary<(int, long, long, long), bool> _floor = new();
    private readonly Dictionary<(long, long, long, long, long, long, long, long, long), IReadOnlyList<SceneBox>> _blockers = new();
    private readonly Dictionary<int, bool> _isSelf = new();
    private readonly long _selfAgent;
    private readonly HashSet<int> _allSlabs = new();
    private bool _hasFailed;

    public HomeShape(IReadOnlyList<GameSpot> spots, long selfAgent, Action<string> log)
    {
        _spots = spots;
        _selfAgent = selfAgent;
        _log = log;

        var obstacles = MaskOf("Obstacles");
        var obstaclesFurniture = MaskOf("ObstaclesFurniture");

        _floorMask = obstacles;
        _wallMask = obstacles | obstaclesFurniture;
        _blockMask = _wallMask | MaskOf("Furniture");
    }

    /// <summary>The agent id of the piece being moved, or 0 for a package.</summary>
    public long SelfAgent => _selfAgent;

    /// <summary>How many floor slabs the floor of that map has, for the log and the floor dump.</summary>
    public int SlabCount(int map) => SlabsOf(map).Count;

    public IReadOnlyList<SceneBox> Boxes(int map, double floorY)
    {
        var key = (map, (long)Math.Round(floorY * 100));

        if (_boxes.TryGetValue(key, out var known)) return known;

        var boxes = new List<SceneBox>();

        _boxes[key] = boxes;

        if (_wallMask == 0) return boxes;

        try
        {
            var minX = double.MaxValue;
            var minZ = double.MaxValue;
            var maxX = double.MinValue;
            var maxZ = double.MinValue;

            foreach (var spot in _spots)
            {
                if (spot.Map != map || Math.Abs(spot.Pose.Y - floorY) > FreeGrid.FloorReach) continue;

                minX = Math.Min(minX, spot.Pose.X);
                minZ = Math.Min(minZ, spot.Pose.Z);
                maxX = Math.Max(maxX, spot.Pose.X);
                maxZ = Math.Max(maxZ, spot.Pose.Z);
            }

            if (minX > maxX) return boxes;

            var low = (float)floorY + (float)FreeWalls.BandLow;
            var high = (float)floorY + (float)FreeWalls.BandHigh;
            var center = new Vector3((float)(minX + maxX) / 2, (low + high) / 2, (float)(minZ + maxZ) / 2);
            var half = new Vector3((float)(maxX - minX) / 2 + WallMargin, (high - low) / 2, (float)(maxZ - minZ) / 2 + WallMargin);

            foreach (var collider in Physics.OverlapBox(center, half, Quaternion.identity, _wallMask, QueryTriggerInteraction.Ignore))
            {
                if (collider == null || IsPlaced(collider) || collider.TryCast<BoxCollider>() is not { } box) continue;

                boxes.Add(BoxOf(box));
            }
        }
        catch (Exception ex)
        {
            Fail("reading the home's walls", ex);
        }

        return boxes;
    }

    public IReadOnlyList<SceneBox> BlockersAt(FloorQuad area, double floorY)
    {
        var key = (Cm(area.A.X), Cm(area.A.Z), Cm(area.B.X), Cm(area.B.Z), Cm(area.C.X), Cm(area.C.Z), Cm(area.D.X), Cm(area.D.Z), Cm(floorY));

        if (_blockers.TryGetValue(key, out var known)) return known;
        if (_blockers.Count > MaxKept) _blockers.Clear();

        IReadOnlyList<SceneBox> found = Array.Empty<SceneBox>();

        try
        {
            found = FindBlockers(area, floorY);
        }
        catch (Exception ex)
        {
            Fail("looking for what of the home is in the way", ex);
        }

        return _blockers[key] = found;
    }

    public bool? IsHomeFloor(int map, double x, double z, double floorY)
    {
        var slabs = SlabsOf(map);

        if (slabs.Count == 0) return null;

        var key = (map, Cm(x), Cm(z), Cm(floorY));

        if (_floor.TryGetValue(key, out var known)) return known;
        if (_floor.Count > MaxKept) _floor.Clear();

        var isOn = false;

        try
        {
            var from = new Vector3((float)x, (float)floorY + RayAbove, (float)z);

            foreach (var hit in Physics.RaycastAll(new Ray(from, Vector3.down), RayLength, _floorMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider != null && slabs.Contains(hit.collider.GetInstanceID()) && Math.Abs(hit.point.y - floorY) <= SlabReach)
                {
                    isOn = true;

                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Fail("looking for the home's floor", ex);

            return null;
        }

        return _floor[key] = isOn;
    }

    /// <summary>The slabs under the game's own floor spots on that floor: the home's floor.</summary>
    private HashSet<int> SlabsOf(int map)
    {
        if (_slabs.TryGetValue(map, out var known)) return known;

        var slabs = new HashSet<int>();

        _slabs[map] = slabs;

        if (_floorMask == 0) return slabs;

        try
        {
            foreach (var spot in _spots)
            {
                if (spot.Map != map || !SlotTypes.StandsOnFloor(spot.Type)) continue;

                var from = new Vector3((float)spot.Pose.X, (float)spot.Pose.Y + RayAbove, (float)spot.Pose.Z);

                foreach (var hit in Physics.RaycastAll(new Ray(from, Vector3.down), RayLength, _floorMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider is not { } collider || collider == null || Math.Abs(hit.point.y - spot.Pose.Y) > SlabReach) continue;

                    var size = collider.bounds.size;

                    if (size.x < MinSlab || size.z < MinSlab) continue;

                    slabs.Add(collider.GetInstanceID());
                    _allSlabs.Add(collider.GetInstanceID());
                }
            }
        }
        catch (Exception ex)
        {
            Fail("finding the home's floor", ex);
        }

        return slabs;
    }

    /// <summary>
    /// Everything over the area, by name, from just above the floor to about table height: looked for in a box turned
    /// with the area, so a piece turned on the grid is checked on its own floor.
    /// </summary>
    private IReadOnlyList<SceneBox> FindBlockers(FloorQuad area, double floorY)
    {
        var found = new List<SceneBox>();

        if (_blockMask == 0) return found;

        var dx = area.B.X - area.A.X;
        var dz = area.B.Z - area.A.Z;
        var across = Math.Sqrt((area.C.X - area.B.X) * (area.C.X - area.B.X) + (area.C.Z - area.B.Z) * (area.C.Z - area.B.Z));
        var along = Math.Sqrt(dx * dx + dz * dz);
        var low = (float)floorY + BlockLow;
        var high = (float)floorY + BlockHigh;
        var center = new Vector3((float)(area.A.X + area.C.X) / 2, (low + high) / 2, (float)(area.A.Z + area.C.Z) / 2);
        var half = new Vector3(Math.Max(MinHalf, (float)along / 2), (high - low) / 2, Math.Max(MinHalf, (float)across / 2));

        // Turning by ry takes the box's own x axis to (cos ry, -sin ry) on the floor: along A to B.
        var ry = along < 1e-9 ? 0f : (float)(Math.Atan2(-dz, dx) * 180.0 / Math.PI);

        foreach (var collider in Physics.OverlapBox(center, half, Quaternion.Euler(0, ry, 0), _blockMask, QueryTriggerInteraction.Ignore))
        {
            if (collider == null || _allSlabs.Contains(collider.GetInstanceID())) continue;

            var isPlaced = IsPlaced(collider);

            if (isPlaced && IsSelf(collider)) continue;

            var box = collider.TryCast<BoxCollider>() is { } boxCollider ? BoxOf(boxCollider) : BoundsOf(collider);

            found.Add(isPlaced ? box with { IsPlaced = true } : box);
        }

        found.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));

        return found;
    }

    /// <summary>Whether the collider is the piece being moved, as the game's collider map knows it.</summary>
    private bool IsSelf(Collider collider)
    {
        if (_selfAgent == 0) return false;

        var id = collider.GetInstanceID();

        if (_isSelf.TryGetValue(id, out var known)) return known;

        var isSelf = false;

        if (GameSingleton.IsCreated<BattleShowWorld>() && BaseSingleton<BattleShowWorld>.Instance?.__ColliderMapManager_k__BackingField is { } colliders)
        {
            isSelf = colliders.GetInstanceId(id) == _selfAgent;
        }

        return _isSelf[id] = isSelf;
    }

    /// <summary>Whether the collider belongs to furniture placed in the home.</summary>
    private bool IsPlaced(Collider collider)
    {
        var id = collider.GetInstanceID();

        if (_isPlaced.TryGetValue(id, out var known)) return known;

        var root = collider.transform.root;

        return _isPlaced[id] = root != null && root.name == FurnitureRootName;
    }

    /// <summary>A box collider as it stands: the floor its bottom covers, turned with its object, and how high it reaches.</summary>
    private static SceneBox BoxOf(BoxCollider box)
    {
        var transform = box.transform;
        var c = box.center;
        var s = box.size / 2;
        var a = transform.TransformPoint(new Vector3(c.x - s.x, c.y - s.y, c.z - s.z));
        var b = transform.TransformPoint(new Vector3(c.x + s.x, c.y - s.y, c.z - s.z));
        var cc = transform.TransformPoint(new Vector3(c.x + s.x, c.y - s.y, c.z + s.z));
        var d = transform.TransformPoint(new Vector3(c.x - s.x, c.y - s.y, c.z + s.z));
        var bounds = box.bounds;

        return new SceneBox(NameOf(box), new FloorQuad((a.x, a.z), (b.x, b.z), (cc.x, cc.z), (d.x, d.z)), bounds.min.y, bounds.max.y);
    }

    private static SceneBox BoundsOf(Collider collider)
    {
        var bounds = collider.bounds;
        var min = bounds.min;
        var max = bounds.max;

        return new SceneBox(NameOf(collider), new FloorQuad((min.x, min.z), (max.x, min.z), (max.x, max.z), (min.x, max.z)), min.y, max.y);
    }

    /// <summary>The collider's name, with what it belongs to in front when its own name says nothing.</summary>
    private static string NameOf(Collider collider)
    {
        var name = collider.name;
        var parent = collider.transform.parent;

        return parent != null && (PlainNames.Contains(name) || name.StartsWith("Cube", StringComparison.OrdinalIgnoreCase)) ? $"{parent.name}/{name}" : name;
    }

    private static int MaskOf(string layer)
    {
        var index = LayerMask.NameToLayer(layer);

        return index < 0 ? 0 : 1 << index;
    }

    private static long Cm(double meters) => (long)Math.Round(meters * 100);

    private void Fail(string what, Exception ex)
    {
        if (_hasFailed) return;

        _hasFailed = true;
        _log($"{what} failed (reported once): {ex}");
    }
}
