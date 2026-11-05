using System;
using System.Collections.Generic;
using FloorPlan.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FloorPlan.Adapters;

/// <summary>
/// How much floor each type's spot box covers around its point, measured once per type from a copy of one of the game's
/// boxes and kept for the session. Shared by the editor's red gaps and free placement, so both agree on a box's size.
/// </summary>
internal sealed class BoxFootprints
{
    private const string BaseState = "State01";

    private readonly Dictionary<int, Footprint?> _measured = new();
    private readonly Action<string> _log;

    public BoxFootprints(Action<string> log) => _log = log;

    /// <summary>Whether that type was measured, whatever came of it.</summary>
    public bool IsMeasured(int type) => _measured.ContainsKey(type);

    /// <summary>
    /// The floor a box of that type covers, measured from a copy of the template standing unturned at the world's origin,
    /// in its base look. Null when the box has nothing to measure, or when it was never measured and no template is given.
    /// </summary>
    public Footprint? Of(int type, Transform? template)
    {
        if (_measured.TryGetValue(type, out var known)) return known;
        if (template == null) return null;

        var footprint = Measure(template);

        _log(footprint is { } f
            ? $"spot box of type {type} covers x {f.MinX:F2} to {f.MaxX:F2}, z {f.MinZ:F2} to {f.MaxZ:F2} from its point"
            : $"spot box of type {type} has nothing to measure; its spots are left out of the red gaps");

        _measured[type] = footprint;

        return footprint;
    }

    /// <summary>The copy sits outside BuildingPos for the moment it exists, so the game never counts it.</summary>
    private static Footprint? Measure(Transform template)
    {
        var copy = Object.Instantiate(template.gameObject);

        try
        {
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.SetActive(true);

            var look = copy.transform.Find(BaseState) ?? copy.transform;

            look.gameObject.SetActive(true);

            Bounds? all = null;

            foreach (var renderer in look.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.SetActive(true);

                var bounds = renderer.bounds;

                if (bounds.size.x <= 0 && bounds.size.z <= 0) continue;

                all = all is { } sum ? Grow(sum, bounds) : bounds;
            }

            return all is { } found ? new Footprint(found.min.x, found.min.z, found.max.x, found.max.z) : null;
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }

    private static Bounds Grow(Bounds sum, Bounds more)
    {
        sum.Encapsulate(more);

        return sum;
    }
}
