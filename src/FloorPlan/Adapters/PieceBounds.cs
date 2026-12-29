using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.HotUpdate.Battle;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The real size of each furniture piece, in its own axes from its point: the meshes it draws, read once per furniture
/// id from a model of it standing in the home and kept for the session. Until one has been measured, a piece takes the
/// size of its spot's type.
/// </summary>
internal sealed class PieceBounds
{
    /// <summary>A model smaller than this on every side drew nothing worth measuring, so the type's size is kept.</summary>
    private const float Smallest = 0.01f;

    private const string PrefabFolder = "Assets/RuntimeAssets/Prefabs/Furniture/";

    private readonly Action<string> _log;
    private readonly Dictionary<int, PieceSize> _sizes = new();
    private bool _hasFailed;

    public PieceBounds(Action<string> log) => _log = log;

    /// <summary>The kept size of that furniture id, false when it has not been measured.</summary>
    public bool TryGet(int furnitureId, out PieceSize size) => _sizes.TryGetValue(furnitureId, out size);

    /// <summary>The kept size of that furniture id, or the size of a spot of that type when it has not been measured.</summary>
    public PieceSize SizeOf(int furnitureId, int slotType) => TryGet(furnitureId, out var size) ? size : PieceSize.OfType(slotType);

    /// <summary>
    /// The size of that furniture id, measured from the model when it is the first one seen. A model that is gone or draws
    /// nothing leaves the id unmeasured, and the type's size is given.
    /// </summary>
    public PieceSize Measure(int furnitureId, int slotType, GameObject? model)
    {
        if (TryGet(furnitureId, out var known)) return known;
        if (model == null) return PieceSize.OfType(slotType);

        try
        {
            if (Read(model) is not { } size) return PieceSize.OfType(slotType);

            _sizes[furnitureId] = size;

            return size;
        }
        catch (Exception ex)
        {
            if (!_hasFailed) _log($"measuring furniture {furnitureId} failed, pieces use their spot's size (reported once): {ex}");

            _hasFailed = true;

            return PieceSize.OfType(slotType);
        }
    }

    /// <summary>The size of a piece that stands nowhere yet, measured from the game's prefab for it.</summary>
    public PieceSize MeasurePrefab(int furnitureId, int slotType, string? resName)
    {
        if (TryGet(furnitureId, out var known)) return known;
        if (string.IsNullOrEmpty(resName)) return PieceSize.OfType(slotType);

        try
        {
            return Measure(furnitureId, slotType, BattleResource.LoadPrefabWithFallback(PrefabFolder + resName));
        }
        catch (Exception ex)
        {
            if (!_hasFailed) _log($"loading the model of furniture {furnitureId} to measure it failed, pieces use their spot's size (reported once): {ex}");

            _hasFailed = true;

            return PieceSize.OfType(slotType);
        }
    }

    /// <summary>The box around every mesh the model draws, in the model's own axes from its point, in meters.</summary>
    private static PieceSize? Read(GameObject model)
    {
        var root = model.transform;
        var unturn = Quaternion.Inverse(root.rotation);
        var origin = root.position;
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        var isAny = false;

        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled || !IsMesh(renderer) || !IsShown(renderer.transform, root)) continue;

            var bounds = renderer.localBounds;
            var (c, e) = (bounds.center, bounds.extents);
            var transform = renderer.transform;

            for (var corner = 0; corner < 8; corner++)
            {
                var local = new Vector3(
                    c.x + ((corner & 1) == 0 ? -e.x : e.x),
                    c.y + ((corner & 2) == 0 ? -e.y : e.y),
                    c.z + ((corner & 4) == 0 ? -e.z : e.z));
                var own = unturn * (transform.TransformPoint(local) - origin);

                min = Vector3.Min(min, own);
                max = Vector3.Max(max, own);
            }

            isAny = true;
        }

        if (!isAny) return null;

        var span = max - min;

        if (span.x < Smallest && span.y < Smallest && span.z < Smallest) return null;

        return new PieceSize(Round(min.x), Round(min.y), Round(min.z), Round(max.x), Round(max.y), Round(max.z));
    }

    /// <summary>
    /// Whether nothing between the mesh and the model's root is switched off. Asked this way and not with Unity's own
    /// active check, because a prefab that stands nowhere counts as switched off there.
    /// </summary>
    private static bool IsShown(Transform? transform, Transform root)
    {
        for (; transform != null && transform != root; transform = transform.parent)
        {
            if (!transform.gameObject.activeSelf) return false;
        }

        return true;
    }

    /// <summary>Meshes only: a particle or line effect has no size a player would line up with.</summary>
    private static bool IsMesh(Renderer renderer) =>
        renderer.TryCast<MeshRenderer>() != null || renderer.TryCast<SkinnedMeshRenderer>() != null;

    /// <summary>To the millimeter, so the same model always gives the same size, value for value.</summary>
    private static double Round(float value) => Math.Round(value, 3);
}
