using System;
using System.Collections.Generic;
using FloorPlan.Core;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The home's walls on each floor, read from its physics once per floor while the editor is open: the box colliders on
/// the game's obstacle layers around the floor's spots, at about its height, that <see cref="Walls.AsWall"/> calls a
/// wall. Furniture placed in the home (under the game's FurnitureRoot) is left out. A read that fails gives no walls,
/// and the first failure is logged.
/// </summary>
internal sealed class HomeWalls
{
    private const string FurnitureRootName = "FurnitureRoot";

    /// <summary>Walls are looked for this far around a floor's spots.</summary>
    private const float Margin = 3.0f;

    private readonly IReadOnlyList<GameSpot> _spots;
    private readonly Action<string> _log;
    private readonly Dictionary<int, IReadOnlyList<FloorRect>> _walls = new();
    private bool _hasFailed;

    public HomeWalls(IReadOnlyList<GameSpot> spots, Action<string> log)
    {
        _spots = spots;
        _log = log;
    }

    public IReadOnlyList<FloorRect> WallsOf(int map)
    {
        if (_walls.TryGetValue(map, out var known)) return known;

        var walls = new List<FloorRect>();

        _walls[map] = walls;

        try
        {
            Read(map, walls);
            _log($"floor {map} ({Floors.Label(map)}): {walls.Count} walls read for lining up");
        }
        catch (Exception ex)
        {
            walls.Clear();

            if (!_hasFailed) _log($"reading the home's walls failed, spots line up with spots only (reported once): {ex}");

            _hasFailed = true;
        }

        return walls;
    }

    private void Read(int map, List<FloorRect> walls)
    {
        var mask = MaskOf("Obstacles") | MaskOf("ObstaclesFurniture");

        if (mask == 0 || Walls.FloorY(_spots, map) is not { } floorY) return;

        var minX = double.MaxValue;
        var minZ = double.MaxValue;
        var maxX = double.MinValue;
        var maxZ = double.MinValue;

        foreach (var spot in _spots)
        {
            if (spot.Map != map) continue;

            minX = Math.Min(minX, spot.Pose.X);
            minZ = Math.Min(minZ, spot.Pose.Z);
            maxX = Math.Max(maxX, spot.Pose.X);
            maxZ = Math.Max(maxZ, spot.Pose.Z);
        }

        var low = (float)(floorY + Walls.BandLow);
        var high = (float)(floorY + Walls.BandHigh);
        var center = new Vector3((float)(minX + maxX) / 2, (low + high) / 2, (float)(minZ + maxZ) / 2);
        var half = new Vector3((float)(maxX - minX) / 2 + Margin, (high - low) / 2, (float)(maxZ - minZ) / 2 + Margin);

        foreach (var collider in Physics.OverlapBox(center, half, Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
        {
            if (collider == null || collider.TryCast<BoxCollider>() is not { } box) continue;

            var root = collider.transform.root;

            if (root != null && root.name == FurnitureRootName) continue;
            if (Walls.AsWall(PieceOf(box), floorY) is { } wall) walls.Add(wall);
        }
    }

    private static WallPiece PieceOf(BoxCollider box)
    {
        var transform = box.transform;
        var c = box.center;
        var s = box.size / 2;
        var a = transform.TransformPoint(new Vector3(c.x - s.x, c.y - s.y, c.z - s.z));
        var b = transform.TransformPoint(new Vector3(c.x + s.x, c.y - s.y, c.z - s.z));
        var cc = transform.TransformPoint(new Vector3(c.x + s.x, c.y - s.y, c.z + s.z));
        var bounds = box.bounds;

        return new WallPiece((a.x, a.z), (b.x, b.z), (cc.x, cc.z), bounds.min.y, bounds.max.y);
    }

    private static int MaskOf(string layer)
    {
        var index = LayerMask.NameToLayer(layer);

        return index < 0 ? 0 : 1 << index;
    }
}
