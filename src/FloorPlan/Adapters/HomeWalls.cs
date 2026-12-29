using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Show;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The home's walls on each floor, read from its physics while the editor is open: the box colliders around the floor's
/// spots, at about its height. The game's obstacle layers hold the walls on every floor. The painted face of a room wall
/// (a box under Renovation/Wall on the Furniture layer) is read too, and the two are joined in <see cref="WallSet"/>.
/// Furniture placed in the home (under the game's FurnitureRoot) is left out. A read that fails gives no walls, and the
/// first failure is logged.
/// </summary>
/// <remarks>
/// A floor is read once and kept. It is read again after <see cref="Forget"/> (call it when the floor in view changes)
/// and when the game hides or shows the backyard wall, which turns that wall's colliders off and on.
/// </remarks>
internal sealed class HomeWalls
{
    private const string FurnitureRootName = "FurnitureRoot";

    /// <summary>A box on the Furniture layer is a wall only under these two, one inside the other.</summary>
    private const string RenovationName = "Renovation";

    private const string PaintedWallName = "Wall";

    /// <summary>How far up from a collider to look for Renovation/Wall.</summary>
    private const int PathDepth = 4;

    /// <summary>Walls are looked for this far around a floor's spots.</summary>
    private const float Margin = 3.0f;

    private readonly IReadOnlyList<GameSpot> _spots;
    private readonly Action<string> _log;
    private readonly Dictionary<int, Floor> _floors = new();
    private bool? _wasBackyardHidden;
    private bool _hasFailed;

    public HomeWalls(IReadOnlyList<GameSpot> spots, Action<string> log)
    {
        _spots = spots;
        _log = log;
    }

    /// <summary>The floor each wall covers, for lining up pieces on the floor. Only the obstacle layers count here, as before.</summary>
    public IReadOnlyList<FloorRect> WallsOf(int map) => FloorOf(map).Rects;

    /// <summary>The walls of that floor, drawn and raised, with its windows. Equal value for value each time it is asked.</summary>
    public WallSet SetOf(int map) => FloorOf(map).Set;

    /// <summary>Reads every floor again when next asked.</summary>
    public void Forget() => _floors.Clear();

    private Floor FloorOf(int map)
    {
        var isBackyardHidden = IsBackyardHidden();

        if (isBackyardHidden != _wasBackyardHidden)
        {
            _floors.Clear();
            _wasBackyardHidden = isBackyardHidden;
        }

        if (_floors.TryGetValue(map, out var known)) return known;

        var floor = Read(map);

        _floors[map] = floor;

        return floor;
    }

    private Floor Read(int map)
    {
        var floorY = Walls.FloorY(_spots, map);
        var rects = new List<FloorRect>();
        var read = new List<ReadWall>();

        try
        {
            if (floorY is { } y) ReadBoxes(map, y, rects, read);
        }
        catch (Exception ex)
        {
            rects.Clear();
            read.Clear();

            if (!_hasFailed) _log($"reading the home's walls failed, spots line up with spots only (reported once): {ex}");

            _hasFailed = true;
        }

        if (floorY is not { } height) return new Floor(rects, WallSet.Empty(0));

        var set = WallSet.Of(read, height, WallSet.OpeningsOf(_spots, map));

        _log($"floor {map} ({Floors.Label(map)}): {rects.Count} walls read for lining up, {set.Drawn.Count} wall faces for hanging, {set.Openings.Count} windows");

        return new Floor(rects, set);
    }

    private void ReadBoxes(int map, double floorY, List<FloorRect> rects, List<ReadWall> read)
    {
        var obstacles = MaskOf("Obstacles") | MaskOf("ObstaclesFurniture");
        var furniture = MaskOf("Furniture");

        if (obstacles == 0) return;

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

        foreach (var collider in Physics.OverlapBox(center, half, Quaternion.identity, obstacles | furniture, QueryTriggerInteraction.Ignore))
        {
            if (collider == null || collider.TryCast<BoxCollider>() is not { } box) continue;

            var root = collider.transform.root;

            if (root != null && root.name == FurnitureRootName) continue;

            var isPainted = (MaskOf(collider.gameObject.layer) & obstacles) == 0;

            if (isPainted && !IsPaintedWall(collider.transform)) continue;

            var piece = PieceOf(box);

            if (!isPainted && Walls.AsWall(piece, floorY) is { } rect) rects.Add(rect);
            if (Walls.AsBox(piece, floorY) is { } wall) read.Add(new ReadWall(wall, isPainted));
        }
    }

    /// <summary>Whether the collider is the painted face of a room wall: it sits under Renovation/Wall.</summary>
    private static bool IsPaintedWall(Transform? transform)
    {
        for (var depth = 0; transform != null && depth < PathDepth; depth++, transform = transform.parent)
        {
            var parent = transform.parent;

            if (transform.name == PaintedWallName && parent != null && parent.name == RenovationName) return true;
        }

        return false;
    }

    /// <summary>Whether the game hides the backyard wall now. False when it cannot be read.</summary>
    private static bool IsBackyardHidden()
    {
        try
        {
            return GameSingleton.IsCreated<BattleShowWorld>()
                && BaseSingleton<BattleShowWorld>.Instance?.__CameraManager_k__BackingField is { } cameras
                && cameras.backyardWallHidden;
        }
        catch
        {
            return false;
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

        return index < 0 ? 0 : MaskOf(index);
    }

    private static int MaskOf(int layer) => 1 << layer;

    private sealed record Floor(IReadOnlyList<FloorRect> Rects, WallSet Set);
}
