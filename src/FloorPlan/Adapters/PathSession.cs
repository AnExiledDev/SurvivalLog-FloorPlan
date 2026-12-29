using System;
using System.Collections.Generic;
using System.Diagnostics;
using ExiledToolkit;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Runs the path check for the editor: which spots a character could no longer get to if the player kept the draft.
/// The editor opens it, tells it each time the draft changes, ticks it every frame and closes it. The check itself
/// runs in <see cref="PathRunner"/>, on a copy of the home's walkable floor (<see cref="NavCopy"/>).
/// </summary>
/// <remarks>
/// Floor Plan moves furniture with its spot while the editor is open, so the furniture and the copy of the home are
/// both read when it opens, before anything moves, and the check compares the draft with the home as it was then.
/// Once the home changes under the copy, the check stops until the editor opens again.
/// </remarks>
internal sealed class PathSession
{
    private readonly LiveSpots _live;
    private readonly PieceBounds? _bounds;
    private readonly Action<string> _log;
    private readonly PathRunner _runner;
    private readonly Dictionary<string, HomePiece> _standing = new();
    private readonly Dictionary<int, List<PathAnchor>> _anchors = new();
    private readonly HashSet<string> _reported = new();
    private HomeWalls? _walls;
    private string? _homeKey;
    private NavCopy? _opened;
    private PathFloor? _floor;

    public PathSession(LiveSpots live, PieceBounds? bounds, Action<string> log)
    {
        _live = live;
        _bounds = bounds;
        _log = log;
        _runner = new PathRunner(TakeOpened, Now, log, Reported);
    }

    /// <summary>Called with each new report, on the frame it is made.</summary>
    public event Action<PathReport>? ReportChanged;

    /// <summary>The report on the last draft, or null while that draft is being checked or none was given.</summary>
    public PathReport? Latest { get; private set; }

    /// <summary>The floor the latest report is about.</summary>
    public PathFloor? LatestFloor { get; private set; }

    /// <summary>
    /// Whether a floor is being checked that the latest report is not about, so there is nothing to show for it yet.
    /// </summary>
    public bool IsFirstLook => _runner.IsBusy && LatestFloor?.Map != _floor?.Map;

    /// <summary>
    /// Opens the check for the editor, before the draft moves anything: reads where the furniture stands and makes the
    /// copy of the home's walkable floor. When the copy can't be made, the check reports it is not available.
    /// </summary>
    public void Open(HomeWalls walls, string homeKey)
    {
        Close();

        _walls = walls;
        _homeKey = homeKey;

        try
        {
            ReadStanding();
            _opened = NavCopy.Open();
        }
        catch (Exception ex)
        {
            ReportOnce("opening the path check", ex);
        }

        _runner.Open();
        _log($"path check opened: {_standing.Count} pieces of furniture standing");
    }

    /// <summary>
    /// The draft changed, or the floor in view did. Floors the editor doesn't know are skipped. A draft the check has
    /// seen already is skipped by the runner.
    /// </summary>
    public void DraftChanged(IEnumerable<EditedSpot> spots, int map)
    {
        if (!_runner.IsOpen || !Floors.IsKnown(map) || _walls == null) return;

        try
        {
            var floor = Build(spots, map);

            if (floor == null) return;
            if (_floor != null && floor.SameAs(_floor)) return;

            _floor = floor;
            Latest = null;
            _runner.DraftChanged(floor);
        }
        catch (Exception ex)
        {
            ReportOnce("reading the draft for the path check", ex);
        }
    }

    /// <summary>Runs the check a little further. Does nothing unless a draft is waiting.</summary>
    public void Tick()
    {
        if (!_runner.IsBusy) return;

        try
        {
            _runner.Tick();
        }
        catch (Exception ex)
        {
            ReportOnce("running the path check", ex);
            Close();
        }
    }

    /// <summary>
    /// Takes the copy away and forgets the home. Safe to call any time, more than once, and after the home is gone:
    /// on Done, on leaving the home and on loading a save.
    /// </summary>
    public void Close()
    {
        _runner.Close();
        CloseOpened();
        _standing.Clear();
        _anchors.Clear();
        _walls = null;
        _homeKey = null;
        _floor = null;
        Latest = null;
        LatestFloor = null;
    }

    /// <summary>The Check button's list from the latest report, or null to use the plain floor check.</summary>
    public List<Problem>? Problems() => LatestFloor == null ? null : PathDraft.Problems(Latest, LatestFloor);

    private void Reported(PathReport report)
    {
        Latest = report;
        LatestFloor = _floor;

        if (!report.Available) _log("path check not available: " + report.Reason);

        ReportChanged?.Invoke(report);
    }

    /// <summary>
    /// Hands the copy made at open to the runner, once. A copy made later would see the furniture where the draft has
    /// already moved it, so after the first the check is not available.
    /// </summary>
    private IPathCopy? TakeOpened()
    {
        var copy = _opened;

        _opened = null;

        return copy;
    }

    private void CloseOpened()
    {
        if (_opened == null) return;

        try
        {
            _opened.Close();
        }
        catch (Exception ex)
        {
            ReportOnce("closing the path check's copy of the floor", ex);
        }

        _opened = null;
    }

    /// <summary>The runner measures its frame budget with this, so it has to move during a frame.</summary>
    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private PathFloor? Build(IEnumerable<EditedSpot> edited, int map)
    {
        var set = _walls!.SetOf(map);
        var spots = new List<DraftSpot>();

        foreach (var spot in edited) spots.Add(DraftSpot.From(spot));

        foreach (var (name, free) in _live.FreeSpots)
        {
            if (free.HomeKey == _homeKey) spots.Add(DraftSpot.From(name, free));
        }

        return PathDraft.Build(map, set.FloorY, spots, _standing, StandPoints(spots), set.Drawn, AnchorsOf(map));
    }

    /// <summary>Where a character stands to use each spot, as the game has it now. A free piece that found none has none.</summary>
    private Dictionary<string, Point3> StandPoints(List<DraftSpot> spots)
    {
        var points = new Dictionary<string, Point3>();

        if (MapConfig()?._BuildingNodeActionPosMap_k__BackingField is not { } actions) return points;

        foreach (var spot in spots)
        {
            if (spot.Surface != null && !_live.HasStandPoint(spot.Name)) continue;
            if (actions.TryGetValue(spot.Name, out var at)) points[spot.Name] = new Point3(at.x, at.y, at.z);
        }

        return points;
    }

    /// <summary>
    /// The ways onto a floor besides its door spots: where the game puts the survivor on the floor, and both ends of
    /// every stairs of this survivor. The ends on other floors are left out by height.
    /// </summary>
    private List<PathAnchor> AnchorsOf(int map)
    {
        if (_anchors.TryGetValue(map, out var found)) return found;

        var anchors = new List<PathAnchor>();
        var names = new HashSet<string>();

        if (GameSingleton.Existing<ConfigManager>() is { } config)
        {
            void Add(string? node)
            {
                if (string.IsNullOrEmpty(node) || !names.Add(node)) return;
                if (config.TryGetMapNodePose(node, out var position, out _)) anchors.Add(new PathAnchor(node, new Point3(position.x, position.y, position.z)));
            }

            if (config._Config_MapPoint_Dict is { } points && points.TryGetValue(map, out var point) && point != null)
            {
                Add(point._PositionName_k__BackingField);
                Add(point._ExitPos_k__BackingField);
                Add(point._EntryNodeName_k__BackingField);
            }

            var survivor = ConfigManager.GetCurrentPlayerSelectId();

            if (config._Config_FloorStair_Dict is { } stairs)
            {
                foreach (var entry in stairs)
                {
                    if (entry.Value is not { } row) continue;
                    if (row._PlayerSelectId_k__BackingField != 0 && row._PlayerSelectId_k__BackingField != survivor) continue;

                    Add(row._HubNode_k__BackingField);
                    Add(row._ArriveNode_k__BackingField);
                    Add(row._LeaveNode_k__BackingField);
                }
            }
        }

        _anchors[map] = anchors;

        return anchors;
    }

    /// <summary>
    /// The furniture standing in the home, by its spot. Read once at open, so it is the home before the draft moved
    /// anything.
    /// </summary>
    private void ReadStanding()
    {
        if (!HomeCheck.IsHome() || GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAllFurnitures() is not { } all) return;

        foreach (var furniture in all)
        {
            if (furniture == null || !furniture._IsShow_k__BackingField) continue;
            if (AgentTools.GetAgentComponent<SlotComponent>(furniture) is not { _SlotType_k__BackingField: PosType.Building } slot) continue;
            if (slot._SlotName_k__BackingField is not { Length: > 0 } name) continue;
            if (AgentTools.GetAgentComponent<TransformComponent>(furniture) is not { } transform) continue;

            var angles = transform.Rotation.eulerAngles;
            var pose = new Pose(transform.Position.x, transform.Position.y, transform.Position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
            PieceSize? size = _bounds != null && _bounds.TryGet(furniture.AgentConfigId, out var known) ? known : null;

            _standing[name] = new HomePiece(name, pose, size);
        }
    }

    private static Config_Map? MapConfig() => GameSingleton.Existing<ConfigManager>()?._customCache_k__BackingField?._MapConfig_k__BackingField;

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
