using System;
using System.Collections.Generic;
using System.Diagnostics;
using FloorPlan.Core;
using GameCore.HotUpdate.Battle.Logic;
using Il2CppInterop.Runtime;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Two private copies of the home's walkable floor, far below and away from the world. It loads the home's Humanoid
/// floor data twice more at offsets, and copies every obstacle that cuts the home's floor into both, so the game's
/// pathfinder can be asked about the draft without touching the home. In the draft's copy the pieces stand where the
/// draft has them, and only the copies the draft changes are moved. The other copy keeps the home as it was when it
/// was opened: Floor Plan moves furniture with its spots while the editor is open, so the home itself soon looks like
/// the draft and can't tell what the draft cut off. Characters never go near either.
/// </summary>
/// <remarks>
/// Every copy sits under one holder; <see cref="Close"/> removes the floor data and the holder, and a failed open
/// cleans up before it throws. The copies cut the floor at once when moved (no wait for them to stand still), and
/// <see cref="Settle"/> samples the floor where they moved to tell when the cuts are done.
/// </remarks>
internal sealed class NavCopy : IPathCopy
{
    /// <summary>Where the draft's copy goes, from the home. Far enough that no query near the home finds it.</summary>
    public static readonly Vector3 Offset = new(3000f, -300f, 3000f);

    /// <summary>Where the copy of the home as it was opened goes, as far from the home and from the draft's copy.</summary>
    public static readonly Vector3 BaseOffset = new(-3000f, -300f, 3000f);

    private const string HolderName = "FloorPlan_pathCopy";
    private const string FurnitureRootName = "FurnitureRoot";

    /// <summary>Obstacles this far outside the floor's area can't change a path on it, so they are not copied.</summary>
    private const double AreaMargin = 5.0;

    private const double FrameBudgetSeconds = 0.002;
    private const float MoveThreshold = 0.01f;

    /// <summary>The most places sampled each frame to tell when the cuts are done.</summary>
    private const int MostProbes = 16;

    /// <summary>With nothing to sample, the copy is taken as ready after this many frames.</summary>
    private const int PlainFrames = 3;

    /// <summary>How far down the floor is looked for under an obstacle, and how close a cut leaves no floor.</summary>
    private const float FloorSearch = 0.5f;
    private const float CutReach = 0.1f;

    /// <summary>An obstacle cuts the floor when it reaches this close to it, and this far above it.</summary>
    private const double CutsBelow = 0.1;
    private const double CutsAbove = 0.3;

    /// <summary>The floor this close to a copy stays cut by it.</summary>
    private const double CoverMargin = 0.3;

    private readonly List<NavMeshSurface> _surfaces = new();
    private readonly List<NavMeshDataInstance> _instances = new();
    private readonly List<Source> _sources = new();
    private readonly List<StandIn> _standIns = new();
    private readonly List<PathBlocker> _blockers = new();
    private readonly List<Probe> _probes = new();
    private readonly Stopwatch _clock = new();
    private GameObject? _holder;
    private PathFloor? _floor;
    private Phase _phase = Phase.Ready;
    private int _cursor;
    private int _plainFrames;

    private enum Phase
    {
        Copying,
        Placing,
        Cutting,
        Ready,
    }

    private NavCopy(NavMeshQueryFilter filter)
    {
        Game = new NavPaths(BaseOffset, filter);
        Draft = new NavPaths(Offset, filter);
    }

    public IPathfinder Game { get; }

    public IPathfinder Draft { get; }

    public IReadOnlyList<PathBlocker> Blockers => _blockers;

    public bool IsAlive
    {
        get
        {
            if (!IsLive(_holder)) return false;

            foreach (var surface in _surfaces)
            {
                if (!IsLive(surface)) return false;
            }

            foreach (var instance in _instances)
            {
                if (!instance.valid) return false;
            }

            return true;
        }
    }

    /// <summary>Makes the copy of the loaded home. Throws, with nothing left behind, when it can't.</summary>
    public static NavCopy Open()
    {
        TransformComponent.EnsureAgentTypeIds();

        var humanoid = TransformComponent.HumanoidTypeId;

        if (humanoid < 0) throw new InvalidOperationException("the game has no Humanoid walking settings");

        var copy = new NavCopy(TransformComponent.GetHumanoidWalkableFilter());

        try
        {
            copy.CopyFloor(humanoid);
            copy.FindSources();
            copy._holder = new GameObject(HolderName);
        }
        catch
        {
            copy.Close();

            throw;
        }

        return copy;
    }

    public void Apply(PathFloor floor)
    {
        _floor = floor;
        _phase = Phase.Copying;
        _cursor = 0;
        _plainFrames = 0;
        _probes.RemoveAll(probe => !probe.IsBase);
        _blockers.Clear();
    }

    public PathSettle Settle()
    {
        if (_floor is not { } floor || _holder == null) return PathSettle.Failed;

        _clock.Restart();

        switch (_phase)
        {
            case Phase.Copying:
                if (CopyObstacles(floor)) StartPlacing(floor);

                return PathSettle.Waiting;
            case Phase.Placing:
                if (PlaceObstacles(floor)) _phase = Phase.Cutting;

                return PathSettle.Waiting;
            case Phase.Cutting:
                if (!AreCutsDone()) return PathSettle.Waiting;

                _phase = Phase.Ready;

                return PathSettle.Ready;
            default:
                return PathSettle.Ready;
        }
    }

    public void Close()
    {
        foreach (var instance in _instances)
        {
            try
            {
                if (instance.valid) instance.Remove();
            }
            catch
            {
                // The floor data went with the home's scene.
            }
        }

        _instances.Clear();

        try
        {
            if (IsLive(_holder)) Object.Destroy(_holder);
        }
        catch
        {
            // The holder went with the scene.
        }

        _holder = null;
        _surfaces.Clear();
        _sources.Clear();
        _standIns.Clear();
        _blockers.Clear();
        _probes.Clear();
        _floor = null;
    }

    /// <summary>Loads each loaded Humanoid floor of the home twice more, at the two offsets. The zombies' floor is left out.</summary>
    private void CopyFloor(int humanoid)
    {
        var surfaces = NavMeshSurface.activeSurfaces;

        for (var i = 0; surfaces != null && i < surfaces.Count; i++)
        {
            var surface = surfaces[i];

            if (surface == null || !surface.isActiveAndEnabled || surface.m_AgentTypeID != humanoid) continue;
            if (surface.m_NavMeshData is not { } data || !surface.m_NavMeshDataInstance.valid) continue;

            var transform = surface.transform;

            foreach (var offset in new[] { Offset, BaseOffset })
            {
                var instance = NavMesh.AddNavMeshData(data, transform.position + offset, transform.rotation);

                if (!instance.valid) throw new InvalidOperationException("the home's walkable floor could not be loaded again");

                _instances.Add(instance);
            }

            _surfaces.Add(surface);
        }

        if (_instances.Count == 0) throw new InvalidOperationException("the home has no walkable floor for people");
    }

    /// <summary>Every obstacle that cuts the home's floor now, and the furniture it belongs to, if any.</summary>
    private void FindSources()
    {
        foreach (var found in Object.FindObjectsOfType(Il2CppType.Of<NavMeshObstacle>(), false))
        {
            if (found?.TryCast<NavMeshObstacle>() is not { } obstacle || !obstacle.carving || !obstacle.isActiveAndEnabled) continue;

            var transform = obstacle.transform;
            var owner = OwnerOf(transform);

            _sources.Add(new Source(obstacle, GameHome.PoseOf(transform), owner == null ? null : GameHome.PoseOf(owner)));
        }
    }

    /// <summary>The piece of furniture an obstacle belongs to, or null for a map object.</summary>
    private static Transform? OwnerOf(Transform transform)
    {
        for (var at = transform; at != null; at = at.parent)
        {
            var parent = at.parent;

            if (parent != null && parent.parent == null && parent.name == FurnitureRootName) return at;
        }

        return null;
    }

    /// <summary>
    /// Makes the copies of the obstacles near the floor that have none yet, one for each copy of the floor. The one in
    /// the home as it was opened goes where the obstacle stood then, and never moves. True once all are made.
    /// </summary>
    private bool CopyObstacles(PathFloor floor)
    {
        var holder = _holder!.transform;

        for (; _cursor < _sources.Count; _cursor++)
        {
            if (IsOverBudget()) return false;

            var source = _sources[_cursor];

            if (source.Copy != null || !IsNear(source.Pose, floor.Area)) continue;
            if (!IsLive(source.Obstacle)) continue;

            source.Copy = CopyOf(source.Obstacle, holder);
            PlaceBase(CopyOf(source.Obstacle, holder), source.Pose);
        }

        return true;
    }

    private void PlaceBase(NavMeshObstacle copy, Pose pose)
    {
        copy.transform.SetPositionAndRotation(ToWorld(pose) + BaseOffset, Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz));

        if (FloorUnder(BoxOf(copy, BaseOffset), Game) is { } floor) AddProbe(floor, true, true);

        copy.gameObject.SetActive(true);
    }

    private void StartPlacing(PathFloor floor)
    {
        var standIns = PathCheck.StandIns(floor);
        var holder = _holder!.transform;

        while (_standIns.Count < standIns.Count) _standIns.Add(new StandIn(BoxObstacle(holder)));

        for (var i = 0; i < _standIns.Count; i++) _standIns[i].Wanted = i < standIns.Count ? standIns[i] : null;

        _cursor = 0;
        _phase = Phase.Placing;
    }

    /// <summary>Puts each copy where the draft has it, moving only those that changed. True once all are placed.</summary>
    private bool PlaceObstacles(PathFloor floor)
    {
        var total = _sources.Count + _standIns.Count;

        for (; _cursor < total; _cursor++)
        {
            if (IsOverBudget()) return false;

            if (_cursor < _sources.Count) PlaceSource(_sources[_cursor], floor);
            else PlaceStandIn(_standIns[_cursor - _sources.Count]);
        }

        return true;
    }

    private void PlaceSource(Source source, PathFloor floor)
    {
        if (source.Copy is not { } copy) return;

        var place = source.Owner is { } owner ? PathCheck.Place(owner, source.Pose, floor) : new PathPlace(null, source.Pose, false);

        if (source.Placed != place)
        {
            var left = source.CutFloor;

            if (place.IsGone)
            {
                Hide(copy, source);
            }
            else
            {
                copy.transform.SetPositionAndRotation(ToWorld(place.At) + Offset, Quaternion.Euler((float)place.At.Rx, (float)place.At.Ry, (float)place.At.Rz));
                Show(copy, source);
            }

            if (left is { } floorLeft) AddProbe(floorLeft, false);

            source.Placed = place;
        }

        if (source.Box is { } box) _blockers.Add(new PathBlocker(place.Spot, box));
    }

    private void PlaceStandIn(StandIn standIn)
    {
        var copy = standIn.Obstacle;

        if (standIn.Placed != standIn.Wanted)
        {
            var left = standIn.CutFloor;

            if (standIn.Wanted is { } wanted)
            {
                var box = wanted.Box;

                copy.size = new Vector3((float)(box.HalfX * 2), (float)(box.HalfY * 2), (float)(box.HalfZ * 2));
                copy.transform.SetPositionAndRotation(new Vector3((float)box.X, (float)box.Y, (float)box.Z) + Offset, Quaternion.Euler(0, (float)box.Ry, 0));
                Show(copy, standIn);
            }
            else
            {
                Hide(copy, standIn);
            }

            if (left is { } floorLeft) AddProbe(floorLeft, false);

            standIn.Placed = standIn.Wanted;
        }

        if (standIn.Placed is { } placed && standIn.Box is { } placedBox) _blockers.Add(placed with { Box = placedBox });
    }

    /// <summary>
    /// Shows a copy at its new place. The floor right under it is sampled first, before it cuts it, so the check can
    /// wait until that floor is gone.
    /// </summary>
    private void Show(NavMeshObstacle copy, Shown placed)
    {
        var box = BoxOf(copy, Offset);

        placed.Box = box;
        placed.CutFloor = FloorUnder(box, Draft);
        copy.gameObject.SetActive(true);

        if (placed.CutFloor is { } floor) AddProbe(floor, true);
    }

    private static void Hide(NavMeshObstacle copy, Shown placed)
    {
        copy.gameObject.SetActive(false);
        placed.Box = null;
        placed.CutFloor = null;
    }

    /// <summary>The floor right under the middle of a box that stands on it, or null when it has none or doesn't reach it.</summary>
    private static Point3? FloorUnder(TurnedBox box, IPathfinder finder)
    {
        if (finder.Sample(new Point3(box.X, box.Bottom, box.Z), FloorSearch) is not { } floor) return null;
        if (floor.FlatDistanceTo(new Point3(box.X, floor.Y, box.Z)) > CutReach) return null;
        if (box.Bottom > floor.Y + CutsBelow || box.Top < floor.Y + CutsAbove) return null;

        return floor;
    }

    private void AddProbe(Point3 at, bool isCut, bool isBase = false)
    {
        // Each copy of the floor has its own share, so the cuts made at open don't crowd out the draft's.
        if (_probes.FindAll(probe => probe.IsBase == isBase).Count < MostProbes) _probes.Add(new Probe(at, isCut, isBase));
    }

    /// <summary>
    /// Whether the floor shows every change asked about: no floor right under a copy that moved there, and floor again
    /// where one left, unless another copy still stands close to it. A cut in the copy of the home as it was opened is
    /// asked about only until it shows, since nothing there moves again.
    /// </summary>
    private bool AreCutsDone()
    {
        _probes.RemoveAll(probe => probe.IsBase && Game.Sample(probe.At, CutReach) == null);

        if (_probes.Count == 0) return ++_plainFrames >= PlainFrames;

        foreach (var probe in _probes)
        {
            if (probe.IsBase) return false;

            var hasFloor = Draft.Sample(probe.At, CutReach) != null;

            if (probe.IsCut && hasFloor) return false;
            if (!probe.IsCut && !hasFloor && !IsCovered(probe.At)) return false;
        }

        return true;
    }

    private bool IsCovered(Point3 point)
    {
        foreach (var blocker in _blockers)
        {
            var box = blocker.Box;

            if (point.Y >= box.Bottom - CutsBelow && point.Y <= box.Top && box.FlatDistance(point.X, point.Z) <= CoverMargin) return true;
        }

        return false;
    }

    private bool IsOverBudget() => _clock.Elapsed.TotalSeconds >= FrameBudgetSeconds;

    private static bool IsNear(Pose pose, FloorRect area) =>
        pose.X >= area.MinX - AreaMargin && pose.X <= area.MaxX + AreaMargin && pose.Z >= area.MinZ - AreaMargin && pose.Z <= area.MaxZ + AreaMargin;

    /// <summary>A copy of an obstacle with the same shape, size and turn, made hidden; placing it shows it.</summary>
    private static NavMeshObstacle CopyOf(NavMeshObstacle obstacle, Transform holder)
    {
        var copy = NewObstacle(holder);
        var transform = obstacle.transform;

        copy.transform.localScale = transform.lossyScale;
        copy.shape = obstacle.shape;
        copy.center = obstacle.center;

        // The obstacle keeps one size for both shapes: a capsule's radius is half its width and its height is the
        // size's height. The height getter is not in the game, so the size is read instead.
        if (obstacle.shape == NavMeshObstacleShape.Capsule)
        {
            copy.radius = obstacle.radius;
            copy.height = obstacle.size.y;
        }
        else
        {
            copy.size = obstacle.size;
        }

        return copy;
    }

    private static NavMeshObstacle BoxObstacle(Transform holder)
    {
        var copy = NewObstacle(holder);

        copy.shape = NavMeshObstacleShape.Box;
        copy.center = Vector3.zero;

        return copy;
    }

    private static NavMeshObstacle NewObstacle(Transform holder)
    {
        var go = new GameObject(HolderName + ":obstacle");

        go.SetActive(false);
        go.transform.SetParent(holder, false);

        var copy = go.AddComponent<NavMeshObstacle>();

        copy.carveOnlyStationary = false;
        copy.carvingTimeToStationary = 0;
        copy.carvingMoveThreshold = MoveThreshold;
        copy.carving = true;

        return copy;
    }

    /// <summary>A copy's box in the home's coordinates, turned only about the vertical axis.</summary>
    private static TurnedBox BoxOf(NavMeshObstacle copy, Vector3 offset)
    {
        var transform = copy.transform;
        var middle = transform.TransformPoint(copy.center) - offset;
        var scale = transform.lossyScale;
        var size = copy.size;
        var half = new Vector3(Math.Abs(size.x * scale.x) / 2, Math.Abs(size.y * scale.y) / 2, Math.Abs(size.z * scale.z) / 2);

        return new TurnedBox(middle.x, middle.y, middle.z, half.x, half.y, half.z, transform.rotation.eulerAngles.y);
    }

    private static Vector3 ToWorld(Pose pose) => new((float)pose.X, (float)pose.Y, (float)pose.Z);

    private static bool IsLive(Object? thing) => thing != null && thing.m_CachedPtr != IntPtr.Zero;

    /// <summary>A copy that is shown on the floor, and what it covers there.</summary>
    private abstract class Shown
    {
        public TurnedBox? Box { get; set; }

        /// <summary>The floor under the copy before it cut it, or null when it stands on none.</summary>
        public Point3? CutFloor { get; set; }
    }

    /// <summary>An obstacle of the home and its copy.</summary>
    private sealed class Source : Shown
    {
        public Source(NavMeshObstacle obstacle, Pose pose, Pose? owner)
        {
            Obstacle = obstacle;
            Pose = pose;
            Owner = owner;
        }

        public NavMeshObstacle Obstacle { get; }

        /// <summary>Where the obstacle is in the home.</summary>
        public Pose Pose { get; }

        /// <summary>Where the furniture it belongs to stands in the home, or null for a map object.</summary>
        public Pose? Owner { get; }

        public NavMeshObstacle? Copy { get; set; }

        public PathPlace? Placed { get; set; }
    }

    /// <summary>A box standing in for a piece on an empty spot.</summary>
    private sealed class StandIn : Shown
    {
        public StandIn(NavMeshObstacle obstacle) => Obstacle = obstacle;

        public NavMeshObstacle Obstacle { get; }

        public PathBlocker? Wanted { get; set; }

        public PathBlocker? Placed { get; set; }
    }

    private readonly record struct Probe(Point3 At, bool IsCut, bool IsBase);
}
