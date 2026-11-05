using System;
using FloorPlan.Core;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;
using UnityEngine.AI;

namespace FloorPlan.Adapters;

/// <summary>
/// The home's walkable floor as the game's characters walk it: the NavMesh, read with the player character's own query
/// filter (its agent type and the areas it may walk), so a wall here is a wall to them. Every call fails soft: a read
/// that throws counts as no walkable floor there, and the first failure is logged.
/// </summary>
internal sealed class NavWalkMesh : IWalkMesh
{
    /// <summary>Every NavMesh area, for when the character's own filter can't be used.</summary>
    private const int AllAreas = -1;

    private readonly NavMeshQueryFilter? _filter;
    private readonly Action<string> _log;
    private bool _hasFailed;
    private bool _isFilterUsable = true;

    private NavWalkMesh(NavMeshQueryFilter? filter, double agentRadius, Action<string> log)
    {
        _filter = filter;
        AgentRadius = agentRadius;
        _log = log;
    }

    /// <summary>How far the walkable floor stops short of a wall: the radius of the character's agent type.</summary>
    public double AgentRadius { get; }

    /// <summary>
    /// The walkable floor around the player character, or null when there is none to read (no NavMesh under the
    /// character, or the reads fail), in which case the nearest spot decides which room a click is in. Reason says why for the log.
    /// </summary>
    public static NavWalkMesh? Around(LeadingRole role, Action<string> log, out string reason)
    {
        reason = "";

        TransformComponent? transform;

        try
        {
            transform = AgentTools.GetAgentComponent<TransformComponent>(role);
        }
        catch (Exception ex)
        {
            reason = "the character's position can't be read: " + ex.Message;

            return null;
        }

        if (transform == null)
        {
            reason = "the character has no position";

            return null;
        }

        NavMeshQueryFilter? filter = null;
        var radius = FreeCheck.DefaultAgentRadius;

        try
        {
            filter = transform.GetNavQueryFilter();

            if (filter != null) radius = FreeCheck.ClampAgentRadius(NavMesh.GetSettingsByID(filter.agentTypeID).agentRadius);
        }
        catch (Exception ex)
        {
            filter = null;
            log("the character's NavMesh filter can't be read, every walkable area is used instead: " + ex.Message);
        }

        var walk = new NavWalkMesh(filter, radius, log);
        var at = transform.Position;

        if (walk.Nearest(at.x, at.y, at.z, 2.0) is not { } here)
        {
            reason = walk._hasFailed ? "the NavMesh can't be read" : $"no walkable floor near the character at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00})";

            return null;
        }

        // A walk from a point to itself is clear; one that is not, or that throws, means walks can't be read.
        if (!walk.IsClear(here, here) || walk._hasFailed)
        {
            reason = "a walk on the NavMesh can't be read";

            return null;
        }

        return walk;
    }

    public FloorSpot? Nearest(double x, double y, double z, double reach)
    {
        try
        {
            var at = new Vector3((float)x, (float)y, (float)z);

            if (!Sample(at, (float)reach, out var hit)) return null;

            var point = hit.position;

            return new FloorSpot(point.x, point.y, point.z);
        }
        catch (Exception ex)
        {
            Fail("finding the walkable floor", ex);

            return null;
        }
    }

    /// <summary>NavMesh.Raycast answers true when something stops the walk, so a clear walk is a false answer.</summary>
    public bool IsClear(FloorSpot from, FloorSpot to)
    {
        try
        {
            var start = new Vector3((float)from.X, (float)from.Y, (float)from.Z);
            var end = new Vector3((float)to.X, (float)to.Y, (float)to.Z);

            return !IsBlocked(start, end);
        }
        catch (Exception ex)
        {
            Fail("walking the floor", ex);

            return false;
        }
    }

    /// <summary>With the character's filter while it works; once it throws, with every area for the rest of the session.</summary>
    private bool Sample(Vector3 at, float reach, out NavMeshHit hit)
    {
        if (_filter is { } filter && _isFilterUsable)
        {
            try
            {
                return NavMesh.SamplePosition(at, out hit, reach, filter);
            }
            catch (Exception ex)
            {
                DropFilter(ex);
            }
        }

        return NavMesh.SamplePosition(at, out hit, reach, AllAreas);
    }

    private bool IsBlocked(Vector3 start, Vector3 end)
    {
        if (_filter is { } filter && _isFilterUsable)
        {
            try
            {
                return NavMesh.Raycast(start, end, out _, filter);
            }
            catch (Exception ex)
            {
                DropFilter(ex);
            }
        }

        return NavMesh.Raycast(start, end, out _, AllAreas);
    }

    private void DropFilter(Exception ex)
    {
        _isFilterUsable = false;
        _log("the NavMesh can't be read with the character's filter, every walkable area is used instead: " + ex.Message);
    }

    private void Fail(string what, Exception ex)
    {
        if (_hasFailed) return;

        _hasFailed = true;
        _log($"{what} on the NavMesh failed, that floor counts as not walkable (reported once): {ex.Message}");
    }
}
