using FloorPlan.Core;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace FloorPlan.Adapters;

/// <summary>
/// The game's pathfinder, asked with the character's filter, on the home's walkable floor or on a copy of it moved by
/// an offset. Points go in and come out in the home's coordinates either way.
/// </summary>
internal sealed class NavPaths : IPathfinder
{
    private const int CornerRoom = 64;

    private readonly Vector3 _offset;
    private readonly NavMeshQueryFilter _filter;
    private readonly NavMeshPath _path = new();
    private readonly Il2CppStructArray<Vector3> _corners = new(CornerRoom);

    public NavPaths(Vector3 offset, NavMeshQueryFilter filter)
    {
        _offset = offset;
        _filter = filter;
    }

    public Point3? Sample(Point3 near, double radius)
    {
        if (!NavMesh.SamplePosition(ToWorld(near), out var hit, (float)radius, _filter)) return null;

        return FromWorld(hit.position);
    }

    public PathEnd? Walk(Point3 from, Point3 to)
    {
        if (!NavMesh.CalculatePath(ToWorld(from), ToWorld(to), _filter, _path)) return null;

        var status = _path.status;

        if (status == NavMeshPathStatus.PathInvalid) return null;

        var count = _path.GetCornersNonAlloc(_corners);

        if (count <= 0) return null;

        // A full buffer may have cut the path short, so read every corner then.
        var end = count < CornerRoom ? _corners[count - 1] : LastCorner();

        return new PathEnd(status == NavMeshPathStatus.PathComplete, FromWorld(end));
    }

    private Vector3 LastCorner()
    {
        var corners = _path.corners;

        return corners[corners.Length - 1];
    }

    private Vector3 ToWorld(Point3 point) => new((float)point.X + _offset.x, (float)point.Y + _offset.y, (float)point.Z + _offset.z);

    private Point3 FromWorld(Vector3 point) => new(point.x - _offset.x, point.y - _offset.y, point.z - _offset.z);
}
