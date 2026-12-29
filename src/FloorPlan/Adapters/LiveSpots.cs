using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Puts the layouts into the game. Three things make a spot: its row in the MapSlot table (type, floor, room), its
/// points in the loaded map (where furniture stands and where a character stands to use it), and its marker under
/// BuildingPos (the box the Layout screen shows and clicks). Rows go in for all the homes as soon as the table is
/// there; points and markers only for the home that is loaded. Every apply first puts back what the game had, so a
/// spot taken out of a layout goes back to the game's. Everything fails soft and is reported once.
/// </summary>
internal sealed class LiveSpots
{
    /// <summary>How often the game's table and map are checked for being new.</summary>
    private const float CheckSeconds = 1f;

    /// <summary>How long a search for the spot markers waits before it looks again, doubling up to the last.</summary>
    private const float FirstRootWait = 1f;
    private const float LastRootWait = 30f;

    private readonly IReadOnlyDictionary<string, FloorLayout> _layouts;
    private readonly Func<int> _playerSelectId;
    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();

    /// <summary>Starts the entries in _reported for spots that couldn't be moved. They are logged once per home.</summary>
    private const string NotMoved = "move ";

    // The table: the original type, floor and room of every row the game made, and the rows changed or added.
    private IntPtr _table;
    private int _tableVersion = -1;
    private readonly Dictionary<string, SlotRow> _originalRows = new();
    private readonly Dictionary<string, Config_MapSlot> _rowObjects = new();
    private readonly List<(Config_MapSlot Row, SlotRow Was)> _changedRows = new();
    private readonly List<int> _addedRows = new();

    // The loaded map's points: what each touched name had before (null when it had none).
    private IntPtr _map;
    private readonly Dictionary<string, MapPoints?> _originalPoints = new();

    // The markers of the loaded home.
    private Transform? _root;
    private IntPtr _markersMap;
    private readonly Dictionary<string, Transform> _markers = new();
    private readonly Dictionary<string, Pose> _originalMarkers = new();
    private readonly List<GameObject> _clones = new();
    private readonly LayoutBoxes _boxes = new(new LayoutScreen());
    private float _rootWait = FirstRootWait;
    private float _nextRootSearch;

    private readonly HashSet<string> _touched = new();
    private readonly HashSet<string> _moved = new();
    private float _nextCheck;
    private readonly CheckWindow _window = new();
    private bool _isUsingLayouts = true;

    // While the layouts are off, every spot they name: a save loaded meanwhile still has its furniture where they put it.
    private readonly HashSet<string> _laidOutWhileOff = new();
    private readonly Func<bool> _isSettled;

    public LiveSpots(IReadOnlyDictionary<string, FloorLayout> layouts, Func<int> playerSelectId, Action<string> log)
    {
        _layouts = layouts;
        _playerSelectId = playerSelectId;
        _log = log;
        _isSettled = IsSettled;
    }

    /// <summary>The spot as the game made it, before any layout: null for a spot Floor Plan made or the game does not have.</summary>
    public SlotRow? OriginalRow(string name) => _originalRows.TryGetValue(name, out var row) ? row : null;

    /// <summary>Where the game put the spot's marker in the loaded home, or null when it has none.</summary>
    public Pose? OriginalMarker(string name)
    {
        if (_originalMarkers.TryGetValue(name, out var pose)) return pose;

        return _markers.TryGetValue(name, out var marker) && marker != null ? GameHome.PoseOf(marker) : null;
    }

    /// <summary>Whether a layout changes the spot, or did earlier this game, or Floor Plan made it.</summary>
    public bool IsTouched(string name) => _touched.Contains(name) || LiveRows.IsOurs(name) || _laidOutWhileOff.Contains(name);

    /// <summary>Whether the spot's place differs, or differed earlier this game, from where the game put it.</summary>
    public bool IsMoved(string name) => _moved.Contains(name) || LiveRows.IsOurs(name) || _laidOutWhileOff.Contains(name);

    /// <summary>Whether the loaded home's markers are found and its spots are in place, so its furniture can be checked.</summary>
    public bool IsHomeReady => _map != IntPtr.Zero && !IsRootStale(_map);

    /// <summary>
    /// Called every frame: after start-up and each start of play, applies again when the game made a new table or map,
    /// and looks for the markers of a home until they are found.
    /// </summary>
    public void Tick()
    {
        var now = Time.unscaledTime;

        if (StartHook.TryTake()) _window.Open(now);

        if (now < _nextCheck) return;

        _nextCheck = now + CheckSeconds;

        if (!_window.IsOpen(now, StartHook.IsWatching, _isSettled)) return;

        if (IsTableNew() || IsMapNew()) Apply();
        else if (_map != IntPtr.Zero && now >= _nextRootSearch && IsRootStale(_map)) ApplyLoadedHomeSafely();
    }

    /// <summary>Called when a game was loaded: look for the markers straight away.</summary>
    public void Loaded()
    {
        _rootWait = FirstRootWait;
        _nextRootSearch = 0;
        _root = null;
        _window.Open(Time.unscaledTime);
        Apply();
    }

    /// <summary>
    /// Called when the Layout screen opens. The checks after a load are over by then, so a home or a part of it that came
    /// later gets its spots here. True when the spots were put in again, so the furniture on them needs a look too.
    /// </summary>
    public bool LayoutShown()
    {
        if (_map == IntPtr.Zero || !IsRootStale(_map) && !IsMissingMarker()) return false;

        Apply();

        return IsHomeReady;
    }

    /// <summary>Puts the layouts in, or with false only the default spots (UninstallPrep).</summary>
    public void UseLayouts(bool isUsing)
    {
        _isUsingLayouts = isUsing;
        _laidOutWhileOff.Clear();

        if (!isUsing)
        {
            foreach (var layout in _layouts.Values)
            {
                foreach (var spot in layout.Spots) _laidOutWhileOff.Add(spot.Name);
            }
        }

        Apply();
    }

    private bool IsSettled() => _table != IntPtr.Zero && !IsTableNew() && !IsMapNew() && (_map == IntPtr.Zero || !IsRootStale(_map));

    private void ApplyLoadedHomeSafely()
    {
        try
        {
            if (GameSingleton.Existing<ConfigManager>() is { } config) ApplyLoadedHome(config);
        }
        catch (Exception ex)
        {
            ReportOnce("putting the spots into the home", ex);
        }
    }

    /// <summary>Puts back what the game had, then applies every layout again.</summary>
    public void Apply()
    {
        try
        {
            if (GameSingleton.Existing<ConfigManager>() is not { } config) return;

            ApplyRows(config);
            ApplyLoadedHome(config);
        }
        catch (Exception ex)
        {
            ReportOnce("putting the spots into the game", ex);
        }
    }

    private bool IsTableNew()
    {
        if (GameSingleton.Existing<ConfigManager>()?._Config_MapSlot_Dict is not { } table) return _table != IntPtr.Zero;

        return table.Pointer != _table || table._version != _tableVersion;
    }

    private bool IsMapNew() => (MapOf(GameSingleton.Existing<ConfigManager>())?.Pointer ?? IntPtr.Zero) != _map;

    private static Config_Map? MapOf(ConfigManager? config) => config?._customCache_k__BackingField?._MapConfig_k__BackingField;

    // ---- rows ----

    private void ApplyRows(ConfigManager config)
    {
        var table = config._Config_MapSlot_Dict;

        if (table == null) return;

        try
        {
            // Read before the restore: taking Floor Plan's rows out changes the table's version too.
            var isNew = table.Pointer != _table || table._version != _tableVersion;

            RestoreRows(table);

            if (isNew) SnapshotRows(table);

            var plan = LiveRows.Plan(_isUsingLayouts ? _layouts.Values : Array.Empty<FloorLayout>(), OriginalRow);

            foreach (var changed in plan.Changed)
            {
                if (!_rowObjects.TryGetValue(changed.Name, out var row) || row == null) continue;

                _changedRows.Add((row, new SlotRow(row.ID, changed.Name, row.Type, row.MapID, row.Room)));
                row.Type = changed.Type;
                row.MapID = changed.Map;
                row.Room = changed.Room;
                _touched.Add(changed.Name);
            }

            foreach (var added in plan.Added)
            {
                if (table.ContainsKey(added.Id))
                {
                    if (_reported.Add("id " + added.Id)) _log($"spot {added.Name} was not added: something else has its id {added.Id} in the game's table");

                    continue;
                }

                table.Add(added.Id, new Config_MapSlot
                {
                    ID = added.Id,
                    MapID = added.Map,
                    Name = added.Name,
                    IsOpen = true,
                    DemoTwoIsOpen = true,
                    Type = added.Type,
                    Room = added.Room,
                    IsExtendable = false,
                    UnlockTag = "",
                    TowerRow = 0,
                });
                _addedRows.Add(added.Id);
                _touched.Add(added.Name);
            }

            config.InitMapSlotNameMap();
            _tableVersion = table._version;

            if (_reported.Add("rows " + plan.Added.Count + "/" + plan.Changed.Count)) _log($"spot table: {plan.Added.Count} new and {plan.Changed.Count} changed spot(s) across the homes");
        }
        catch (Exception ex)
        {
            ReportOnce("writing the spot table", ex);
        }
    }

    private void RestoreRows(Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table)
    {
        foreach (var (row, was) in _changedRows)
        {
            if (row == null) continue;

            row.Type = was.Type;
            row.MapID = was.Map;
            row.Room = was.Room;
        }

        _changedRows.Clear();

        if (table.Pointer == _table)
        {
            foreach (var id in _addedRows) table.Remove(id);
        }

        _addedRows.Clear();
    }

    /// <summary>Reads the table as the game made it. Only ever called with every change of Floor Plan's taken out.</summary>
    private void SnapshotRows(Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table)
    {
        _originalRows.Clear();
        _rowObjects.Clear();

        foreach (var pair in table)
        {
            var row = pair.Value;
            var name = row?.Name;

            if (row == null || string.IsNullOrEmpty(name) || !LiveRows.IsGameSpot(name) || _originalRows.ContainsKey(name)) continue;

            _originalRows[name] = new SlotRow(row.ID, name, row.Type, row.MapID, row.Room);
            _rowObjects[name] = row;
        }

        _table = table.Pointer;
        _log($"spot table read: {_originalRows.Count} spots");
    }

    // ---- the loaded home: map points and markers ----

    private void ApplyLoadedHome(ConfigManager config)
    {
        var map = MapOf(config);

        RestorePoints(map);
        RestoreMarkers();

        // The markers are read even without a layout: the editor reads the game's spots through them.
        if (map == null || !FindMarkers(map.Pointer)) return;
        if (LoadedLayout() is not { } layout)
        {
            _boxes.JoinAll(Array.Empty<string>());

            return;
        }

        if (IsMissingMarker()) ReadMarkers();

        foreach (var spot in layout.Spots)
        {
            try
            {
                ApplySpot(map, spot);
            }
            catch (Exception ex)
            {
                ReportOnce("placing a spot in the home", ex);
            }
        }

        _boxes.JoinAll(_clones.ConvertAll(clone => clone.name));
    }

    /// <summary>The layout of the home that is loaded, or null when it has none or the layouts are off.</summary>
    private FloorLayout? LoadedLayout() =>
        _isUsingLayouts && Homes.Find(_playerSelectId()) is { } home && _layouts.TryGetValue(home.Key, out var layout) ? layout : null;

    /// <summary>Asked every frame while a home loads, so the game's holder is only looked up when there is one to compare it with.</summary>
    private bool IsRootStale(IntPtr map) => _root == null || HomeMarkers.IsStale(_root.GetInstanceID(), GameHome.SpotRootInUse(), _markersMap == map);

    /// <summary>Whether the home has a box, not read yet, for a spot the layout changes. It can come later than the rest of the home.</summary>
    private bool IsMissingMarker()
    {
        if (_root == null || LoadedLayout() is not { } layout) return false;

        foreach (var spot in layout.Spots)
        {
            if (HomeMarkers.IsUnread(spot, HasMarker, name => _root.Find(name) != null)) return true;
        }

        return false;
    }

    private bool HasMarker(string name) => _markers.TryGetValue(name, out var marker) && marker != null;

    private void ApplySpot(Config_Map map, EditedSpot spot)
    {
        if (!SlotTypes.IsEditable(spot.Type)) return;

        if (!spot.IsNew)
        {
            if (HomeMarkers.WhyNotMoved(HasMarker(spot.Name), OriginalRow(spot.Name)) is { } reason)
            {
                if (_reported.Add(NotMoved + spot.Name)) _log($"spot {spot.Name} stays where the game put it: {reason}");

                return;
            }

            if (OriginalMarker(spot.Name) is not { } from) return;

            var marker = _markers[spot.Name];

            if (SpotMath.IsSame(from, spot.Pose, 1e-4, 1e-3)) return;

            _moved.Add(spot.Name);
            _originalMarkers.TryAdd(spot.Name, from);
            SetPose(marker, spot.Pose);
            MovePoints(map, spot.Name, spot.Name, from, spot.Pose);

            return;
        }

        if (Template(map, spot) is not { } template)
        {
            if (_reported.Add("template " + spot.Name)) _log($"spot {spot.Name} was not added: no spot in this home to copy its marker from");

            return;
        }

        var copy = Object.Instantiate(template.Marker.gameObject, _root!);

        copy.name = spot.Name;
        SetPose(copy.transform, spot.Pose);
        _clones.Add(copy);
        MovePoints(map, spot.Name, template.Name, template.Pose, spot.Pose);
    }

    /// <summary>
    /// The game spot a new spot copies its marker and its stand point from: the nearest one of its type on its floor,
    /// else of its type, else any, that has both a marker and points.
    /// </summary>
    private (string Name, Transform Marker, Pose Pose)? Template(Config_Map map, EditedSpot spot)
    {
        (string, Transform, Pose)? best = null;
        var bestScore = double.MaxValue;
        var nodes = map._BuildingNodeMap_k__BackingField;

        foreach (var (name, marker) in _markers)
        {
            if (marker == null || OriginalRow(name) is not { } row || !SlotTypes.IsEditable(row.Type)) continue;
            if (nodes == null || !nodes.ContainsKey(name) && !_originalPoints.ContainsKey(name)) continue;
            if (OriginalMarker(name) is not { } pose) continue;

            var score = pose.FlatDistanceTo(spot.Pose) + (row.Type == spot.Type ? 0 : 10_000) + (row.Map == spot.Map ? 0 : 1_000);

            if (score < bestScore) (best, bestScore) = ((name, marker, pose), score);
        }

        return best;
    }

    /// <summary>
    /// Writes the spot's points: the source spot's original points, carried from where its marker was to where the spot
    /// now is. For a moved spot the source is itself; for a new one, its template.
    /// </summary>
    private void MovePoints(Config_Map map, string name, string source, Pose from, Pose to)
    {
        var positions = map._BuildingNodeMap_k__BackingField;
        var rotations = map._BuildingNodeRotationMap_k__BackingField;
        var actions = map._BuildingNodeActionPosMap_k__BackingField;
        var actionTurns = map._BuildingNodeActionRotationMap_k__BackingField;

        if (positions == null || rotations == null || actions == null || actionTurns == null) return;

        var sourcePoints = _originalPoints.TryGetValue(source, out var kept) ? kept : Read(map, source);

        if (!_originalPoints.ContainsKey(name)) _originalPoints[name] = Read(map, name);

        var spot = sourcePoints is { } points ? SpotMath.Follow(from, to, points.Spot) : to;

        positions[name] = ToVector(spot);
        rotations[name] = ToRotation(spot);

        if (sourcePoints is { Action: { } action })
        {
            var stand = SpotMath.Follow(from, to, action);

            actions[name] = ToVector(stand);
            actionTurns[name] = ToRotation(stand);
        }

        _touched.Add(name);
    }

    private static MapPoints? Read(Config_Map map, string name)
    {
        var positions = map._BuildingNodeMap_k__BackingField;
        var rotations = map._BuildingNodeRotationMap_k__BackingField;

        if (positions == null || rotations == null || !positions.TryGetValue(name, out var position)) return null;

        if (!rotations.TryGetValue(name, out var rotation)) rotation = Quaternion.identity;

        Pose? action = null;
        var actions = map._BuildingNodeActionPosMap_k__BackingField;
        var actionTurns = map._BuildingNodeActionRotationMap_k__BackingField;

        if (actions != null && actions.TryGetValue(name, out var stand))
        {
            var turn = Quaternion.identity;

            if (actionTurns == null || !actionTurns.TryGetValue(name, out turn)) turn = Quaternion.identity;

            action = ToPose(stand, turn);
        }

        return new MapPoints(ToPose(position, rotation), action);
    }

    private void RestorePoints(Config_Map? map)
    {
        var pointer = map?.Pointer ?? IntPtr.Zero;

        if (pointer != _map)
        {
            // A new map is the game's, untouched.
            _originalPoints.Clear();
            _map = pointer;

            return;
        }

        if (map == null) return;

        try
        {
            var positions = map._BuildingNodeMap_k__BackingField;
            var rotations = map._BuildingNodeRotationMap_k__BackingField;
            var actions = map._BuildingNodeActionPosMap_k__BackingField;
            var actionTurns = map._BuildingNodeActionRotationMap_k__BackingField;

            foreach (var (name, was) in _originalPoints)
            {
                if (was is not { } points)
                {
                    positions?.Remove(name);
                    rotations?.Remove(name);
                    actions?.Remove(name);
                    actionTurns?.Remove(name);

                    continue;
                }

                if (positions != null) positions[name] = ToVector(points.Spot);
                if (rotations != null) rotations[name] = ToRotation(points.Spot);

                if (points.Action is { } action)
                {
                    if (actions != null) actions[name] = ToVector(action);
                    if (actionTurns != null) actionTurns[name] = ToRotation(action);
                }
                else
                {
                    actions?.Remove(name);
                    actionTurns?.Remove(name);
                }
            }
        }
        catch (Exception ex)
        {
            ReportOnce("putting the map's spot points back", ex);
        }

        _originalPoints.Clear();
    }

    /// <summary>
    /// Finds BuildingPos for the loaded map. A search over the scenes allocates, so a failed one waits longer each time
    /// (1 s up to 30 s) until a home loads.
    /// </summary>
    private bool FindMarkers(IntPtr map)
    {
        if (!IsRootStale(map)) return true;

        var now = Time.unscaledTime;

        if (now < _nextRootSearch) return false;

        _root = GameHome.SpotRoot();
        _markers.Clear();
        _originalMarkers.Clear();
        _clones.Clear();

        if (_root == null)
        {
            _nextRootSearch = now + _rootWait;
            _rootWait = Math.Min(_rootWait * 2, LastRootWait);

            return false;
        }

        _rootWait = FirstRootWait;
        _markersMap = map;
        _reported.RemoveWhere(what => what.StartsWith(NotMoved, StringComparison.Ordinal));

        ReadMarkers();
        _log($"spot markers found: {_markers.Count}");

        return true;
    }

    /// <summary>Reads the home's markers, and keeps the ones already known. Only ever called with every marker put back.</summary>
    private void ReadMarkers()
    {
        if (_root == null) return;

        for (var i = 0; i < _root.childCount; i++)
        {
            var child = _root.GetChild(i);
            var name = child.name;

            // Copies a former game left behind would be found again by name; they are not the game's.
            if (LiveRows.IsOurs(name))
            {
                child.SetParent(null);
                Object.Destroy(child.gameObject);
                i--;

                continue;
            }

            if (LiveRows.IsGameSpot(name) && !HasMarker(name)) _markers[name] = child;
        }
    }

    private void RestoreMarkers()
    {
        // On its own, so the boxes still go back to where they were when the Layout screen's list can't be changed.
        try
        {
            _boxes.LeaveAll();
        }
        catch (Exception ex)
        {
            ReportOnce("taking spots off the Layout screen", ex);
        }

        try
        {
            foreach (var clone in _clones)
            {
                if (clone == null) continue;

                // Out of BuildingPos at once: Destroy only takes it away at the end of the frame.
                clone.transform.SetParent(null);
                Object.Destroy(clone);
            }

            foreach (var (name, pose) in _originalMarkers)
            {
                if (_markers.TryGetValue(name, out var marker) && marker != null) SetPose(marker, pose);
            }
        }
        catch (Exception ex)
        {
            ReportOnce("putting the spot markers back", ex);
        }

        _clones.Clear();
        _originalMarkers.Clear();
    }

    private static void SetPose(Transform transform, Pose pose) => transform.SetPositionAndRotation(ToVector(pose), ToRotation(pose));

    private static Vector3 ToVector(Pose pose) => new((float)pose.X, (float)pose.Y, (float)pose.Z);

    private static Quaternion ToRotation(Pose pose) => Quaternion.Euler((float)pose.Rx, (float)pose.Ry, (float)pose.Rz);

    private static Pose ToPose(Vector3 position, Quaternion rotation)
    {
        var angles = rotation.eulerAngles;

        return new Pose(position.x, position.y, position.z, Pose.Angle(angles.x), Pose.Angle(angles.y), Pose.Angle(angles.z));
    }

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }

    /// <summary>A spot's points in the map: where its furniture stands, and where a character stands to use it.</summary>
    private readonly record struct MapPoints(Pose Spot, Pose? Action);
}
