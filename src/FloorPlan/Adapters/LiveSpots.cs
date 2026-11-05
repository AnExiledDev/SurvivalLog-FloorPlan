using System;
using System.Collections.Generic;
using FloorPlan.Core;
using GameCore.HotUpdate;
using UnityEngine;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Puts the layouts into the game. Three things make a spot: its row in the MapSlot table (type, floor, room), its
/// points in the loaded map (where furniture stands and where a character stands to use it), and its marker under
/// BuildingPos (the box the Layout screen shows and clicks). Rows go in for all three homes as soon as the table is
/// there; points and markers only for the home that is loaded. Every apply first puts back what the game had, so a
/// spot taken out of a layout goes back to the game's own. Spots made for furniture placed freely go in the same way,
/// each a copy of one game spot of its type. Everything fails soft and is reported once.
/// </summary>
internal sealed class LiveSpots
{
    /// <summary>How often the game's table and map are checked for being new.</summary>
    private const float CheckSeconds = 1f;

    /// <summary>How long a search for the spot markers waits before it looks again, doubling up to the last.</summary>
    private const float FirstRootWait = 1f;
    private const float LastRootWait = 30f;

    private readonly IReadOnlyDictionary<string, FloorLayout> _layouts;
    private readonly FreeSpots _free;
    private int _freeVersion = -1;
    private readonly Func<int> _playerSelectId;
    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();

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
    private readonly Dictionary<string, Transform> _clonesByName = new();
    private readonly Dictionary<int, FreeTemplate?> _freeTemplates = new();
    private float _rootWait = FirstRootWait;
    private float _nextRootSearch;

    private readonly HashSet<string> _touched = new();
    private readonly HashSet<string> _moved = new();
    private float _nextCheck;

    public LiveSpots(IReadOnlyDictionary<string, FloorLayout> layouts, FreeSpots free, Func<int> playerSelectId, Action<string> log)
    {
        _layouts = layouts;
        _free = free;
        _playerSelectId = playerSelectId;
        _log = log;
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
    public bool IsTouched(string name) => _touched.Contains(name) || LiveRows.IsOurs(name);

    /// <summary>Whether the spot's place differs, or differed earlier this game, from where the game put it.</summary>
    public bool IsMoved(string name) => _moved.Contains(name) || LiveRows.IsOurs(name);

    /// <summary>Whether the loaded home's markers are found and its spots are in place, so its furniture can be checked.</summary>
    public bool IsHomeReady => _map != IntPtr.Zero && _markersMap == _map && _root != null;

    /// <summary>
    /// Where a spot is now in the loaded home: a free spot where it was made, a game spot where its marker is (moved by a
    /// layout or not), a layout's new spot where its copy is; null when the home has no such spot.
    /// </summary>
    public Pose? CurrentPose(string name)
    {
        if (_free.Find(name) is { } entry) return entry.Spot.Pose;

        if (_markers.TryGetValue(name, out var marker) && marker != null) return GameHome.PoseOf(marker);

        return _clonesByName.TryGetValue(name, out var clone) && clone != null ? GameHome.PoseOf(clone) : null;
    }

    /// <summary>Where a character stands to use the furniture on that spot of the loaded map, as the map has it now.</summary>
    public FloorSpot? StandAt(string name)
    {
        var actions = MapOf(GameSingleton.Existing<ConfigManager>())?._BuildingNodeActionPosMap_k__BackingField;

        if (actions == null || !actions.TryGetValue(name, out var stand)) return null;

        return new FloorSpot(stand.x, stand.y, stand.z);
    }

    /// <summary>
    /// Where a character would stand to use a piece of that type on a free spot at that pose: the stand point of the game
    /// spot a free spot of that type copies, carried along to the pose. Null while the home is not ready.
    /// </summary>
    public FloorSpot? StandOf(int type, Pose pose)
    {
        if (FreeTemplateOf(type) is not { } template || template.Points.Action is not { } action) return null;

        var stand = SpotMath.Follow(template.Pose, pose, action);

        return new FloorSpot(stand.X, stand.Y, stand.Z);
    }

    /// <summary>Where the furniture on a free spot of that type at that pose stands: the copied spot's point, carried along.</summary>
    public Pose? SpotPointOf(int type, Pose pose) => FreeTemplateOf(type) is { } template ? SpotMath.Follow(template.Pose, pose, template.Points.Spot) : null;

    /// <summary>Called every frame: applies again when the game made a new table or map, or loaded a home.</summary>
    public void Tick()
    {
        var now = Time.unscaledTime;

        if (now < _nextCheck) return;

        _nextCheck = now + CheckSeconds;

        if (IsTableNew() || IsMapNew() || _free.Version != _freeVersion) Apply();
        else if (_root == null && _map != IntPtr.Zero && now >= _nextRootSearch) ApplyLoadedHomeSafely();
    }

    /// <summary>Called when a game was loaded: look for the markers straight away.</summary>
    public void Loaded()
    {
        _rootWait = FirstRootWait;
        _nextRootSearch = 0;
        _root = null;
        Apply();
    }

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

            _freeVersion = _free.Version;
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

            var plan = LiveRows.Plan(_layouts.Values, OriginalRow);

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
                if (table.ContainsKey(added.Id)) continue;

                table.Add(added.Id, NewRow(added.Id, added.Name, added.Type, added.Map, added.Room));
                _addedRows.Add(added.Id);
                _touched.Add(added.Name);
            }

            // Every home's free spots: a save of any of them may be loaded next, and its furniture needs its rows by then.
            foreach (var entry in _free.All)
            {
                if (table.ContainsKey(entry.Id)) continue;

                table.Add(entry.Id, NewRow(entry.Id, entry.Name, entry.Spot.Type, entry.Spot.Map, entry.Spot.Room));
                _addedRows.Add(entry.Id);
                _touched.Add(entry.Name);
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

    private static Config_MapSlot NewRow(int id, string name, int type, int map, int room) => new()
    {
        ID = id,
        MapID = map,
        Name = name,
        IsOpen = true,
        DemoTwoIsOpen = true,
        Type = type,
        Room = room,
        IsExtendable = false,
        UnlockTag = "",
        TowerRow = 0,
    };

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

            if (row == null || string.IsNullOrEmpty(name) || LiveRows.IsOurs(name) || _originalRows.ContainsKey(name)) continue;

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
        if (Homes.Find(_playerSelectId()) is not { } home) return;

        if (_layouts.TryGetValue(home.Key, out var layout))
        {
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
        }

        foreach (var entry in _free.All)
        {
            if (entry.Spot.HomeKey != home.Key) continue;

            try
            {
                ApplyFree(map, entry);
            }
            catch (Exception ex)
            {
                ReportOnce("placing a free spot in the home", ex);
            }
        }
    }

    /// <summary>A free spot gets a copy of its type's template marker and the template's points, carried to where it was made.</summary>
    private void ApplyFree(Config_Map map, FreeEntry entry)
    {
        if (FreeTemplateOf(entry.Spot.Type) is not { } template)
        {
            if (_reported.Add("no free template " + entry.Spot.Type)) _log($"no game spot of type {entry.Spot.Type} to copy, so free spots of that type are not placed");

            return;
        }

        var copy = Object.Instantiate(template.Marker.gameObject, _root!);

        copy.name = entry.Name;
        SetPose(copy.transform, entry.Spot.Pose);
        _clones.Add(copy);
        _clonesByName[entry.Name] = copy.transform;
        MovePoints(map, entry.Name, template.Name, template.Pose, entry.Spot.Pose);
    }

    /// <summary>
    /// The game spot every free spot of that type copies in the loaded home, the same one every time: one of exactly that
    /// type with a stand point if there is one, else of that type, else any floor spot with a stand point, else any floor
    /// spot; ties go to the first name. Read as the game made it, whatever a layout did to it.
    /// </summary>
    private FreeTemplate? FreeTemplateOf(int type)
    {
        if (_freeTemplates.TryGetValue(type, out var known)) return known;

        if (_root == null || _markersMap != _map || MapOf(GameSingleton.Existing<ConfigManager>()) is not { } map || map.Pointer != _map) return null;

        FreeTemplate? best = null;
        var bestScore = int.MaxValue;

        foreach (var (name, marker) in _markers)
        {
            if (marker == null || OriginalRow(name) is not { } row || !SlotTypes.StandsOnFloor(row.Type)) continue;
            if (OriginalMarker(name) is not { } pose) continue;
            if ((_originalPoints.TryGetValue(name, out var kept) ? kept : Read(map, name)) is not { } points) continue;

            var score = (row.Type == type ? 0 : 2) + (points.Action == null ? 1 : 0);
            var isBetter = score < bestScore || score == bestScore && best is { } current && string.CompareOrdinal(name, current.Name) < 0;

            if (isBetter) (best, bestScore) = (new FreeTemplate(name, marker, pose, points), score);
        }

        _freeTemplates[type] = best;

        if (best is { } found && _reported.Add("free template " + type + " " + found.Name)) _log($"free spots of type {type} copy the game spot {found.Name}");

        return best;
    }

    private void ApplySpot(Config_Map map, EditedSpot spot)
    {
        if (!SlotTypes.IsEditable(spot.Type)) return;

        if (!spot.IsNew)
        {
            if (OriginalMarker(spot.Name) is not { } from || !_markers.TryGetValue(spot.Name, out var marker) || marker == null) return;
            if (OriginalRow(spot.Name) is not { } row || !SlotTypes.IsEditable(row.Type)) return;
            if (SpotMath.IsSame(from, spot.Pose, 1e-4, 1e-3)) return;

            _moved.Add(spot.Name);
            _originalMarkers.TryAdd(spot.Name, from);
            SetPose(marker, spot.Pose);
            MovePoints(map, spot.Name, spot.Name, from, spot.Pose);

            return;
        }

        if (Template(map, spot) is not { } template) return;

        var copy = Object.Instantiate(template.Marker.gameObject, _root!);

        copy.name = spot.Name;
        SetPose(copy.transform, spot.Pose);
        _clones.Add(copy);
        _clonesByName[spot.Name] = copy.transform;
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
            // A new map is the game's own, untouched.
            _originalPoints.Clear();
            _freeTemplates.Clear();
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
        if (_root != null && _markersMap == map) return true;

        var now = Time.unscaledTime;

        if (now < _nextRootSearch) return false;

        _root = GameHome.SpotRoot();
        _markers.Clear();
        _originalMarkers.Clear();
        _clones.Clear();
        _clonesByName.Clear();
        _freeTemplates.Clear();

        if (_root == null)
        {
            _nextRootSearch = now + _rootWait;
            _rootWait = Math.Min(_rootWait * 2, LastRootWait);

            return false;
        }

        _rootWait = FirstRootWait;
        _markersMap = map;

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

            _markers.TryAdd(name, child);
        }

        _log($"spot markers found: {_markers.Count}");

        return true;
    }

    private void RestoreMarkers()
    {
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
        _clonesByName.Clear();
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

    /// <summary>The game spot free spots of a type copy: its marker, where the marker was, and its points as the game made them.</summary>
    private readonly record struct FreeTemplate(string Name, Transform Marker, Pose Pose, MapPoints Points);
}
