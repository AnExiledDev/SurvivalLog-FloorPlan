using System;
using System.Collections.Generic;
using System.Linq;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using Pose = FloorPlan.Core.Pose;

namespace FloorPlan.Adapters;

/// <summary>
/// Puts the layouts into the game. Three things make a spot: its row in the MapSlot table (type, floor, room), its
/// points in the loaded map (where furniture stands and where a character stands to use it), and its marker under
/// BuildingPos (the box the Layout screen shows and clicks). Rows go in for all the homes as soon as the table is
/// there; points and markers only for the home that is loaded. A change touches only the spots and rows that changed;
/// a new table, map or home puts back what the game had and applies everything again. One-piece spots are kept apart
/// from the layouts and stay through all of that. Everything fails soft and is reported once.
/// </summary>
internal sealed class LiveSpots
{
    /// <summary>How often the game's table and map are checked for being new.</summary>
    private const float CheckSeconds = 1f;

    /// <summary>How long a search for the spot markers waits before it looks again, doubling up to the last.</summary>
    private const float FirstRootWait = 1f;
    private const float LastRootWait = 30f;

    /// <summary>How far from a stand point to look for ground a character can walk on.</summary>
    private const float StandReach = 0.5f;

    private static readonly RowPlan NoRows = new(Array.Empty<SlotRow>(), Array.Empty<SlotRow>());

    private readonly IReadOnlyDictionary<string, FloorLayout> _layouts;
    private readonly Func<int> _homeId;
    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();

    /// <summary>Starts the entries in _reported for spots that couldn't be moved. They are logged once per home.</summary>
    private const string NotMoved = "move ";

    // The table: the original type, floor and room of every row the game made, and the rows written last time.
    private IntPtr _table;
    private int _tableVersion = -1;
    private readonly Dictionary<string, SlotRow> _originalRows = new();
    private readonly Dictionary<string, Config_MapSlot> _rowObjects = new();
    private RowPlan _written = NoRows;

    // The one-piece spots of every home, with their rows. They stay until taken out or a save brings others.
    private readonly FreeRows _freeRows = new();
    private readonly Dictionary<string, FreeSpot> _freeSpots = new(StringComparer.Ordinal);

    // The loaded map's points: what each touched name had before (null when it had none).
    private IntPtr _map;
    private readonly Dictionary<string, MapPoints?> _originalPoints = new();

    // The spots the save's furniture stands on, until the loaded home's layout has been checked against them.
    private IReadOnlyList<string?> _savedSpots = Array.Empty<string?>();
    private bool _isSaveLoaded;

    // The markers of the loaded home, and the spots placed in it.
    private Transform? _root;
    private IntPtr _markersMap;

    // The home those markers are of. The save can name the next home while the old one is still standing: a new game that
    // moves to the lighthouse does so when the prologue ends.
    private Home? _loadedHome;
    private readonly Dictionary<string, Transform> _markers = new();
    private readonly Dictionary<string, Pose> _originalMarkers = new();
    private readonly Dictionary<string, GameObject> _clones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EditedSpot> _placed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _placedFree = new(StringComparer.Ordinal);
    private readonly HashSet<string> _noStand = new(StringComparer.Ordinal);
    private readonly LayoutScreen _screen = new();
    private readonly LayoutBoxes _boxes;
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

    public LiveSpots(IReadOnlyDictionary<string, FloorLayout> layouts, Func<int> homeId, Action<string> log)
    {
        _layouts = layouts;
        _homeId = homeId;
        _log = log;
        _isSettled = IsSettled;
        _boxes = new LayoutBoxes(_screen);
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
    public bool IsTouched(string name) => _touched.Contains(name) || IsMadeHere(name) || _laidOutWhileOff.Contains(name);

    /// <summary>Whether the spot's place differs, or differed earlier this game, from where the game put it.</summary>
    public bool IsMoved(string name) => _moved.Contains(name) || IsMadeHere(name) || _laidOutWhileOff.Contains(name);

    /// <summary>Whether the loaded home's markers are found and its spots are in place, so its furniture can be checked.</summary>
    public bool IsHomeReady => _map != IntPtr.Zero && !IsRootStale(_map);

    /// <summary>The one-piece spots in use, by name.</summary>
    public IReadOnlyDictionary<string, FreeSpot> FreeSpots => _freeSpots;

    /// <summary>The one-piece spots placed in the loaded home. A copy, so spots can be removed while going through it.</summary>
    public IReadOnlyList<string> FreeSpotsHere() => new List<string>(_placedFree);

    /// <summary>
    /// Whether a one-piece spot in the loaded home got a point a character can walk to. Without one the game picks the
    /// nearest walkable point itself, which can be behind the wall. False for a spot not placed in the loaded home.
    /// </summary>
    public bool HasStandPoint(string name) => _placedFree.Contains(name) && !_noStand.Contains(name);

    /// <summary>How far out from a wall a character stands to use a piece hanging on it, in meters.</summary>
    public double StandDistance { get; set; } = StandPoint.FirstOut;

    /// <summary>Called when a home's layout took in spots from another one, so it gets saved.</summary>
    public Action<FloorLayout>? Adopted { get; set; }

    /// <summary>Whether a character could stand at a piece placed there. Only a wall can have nowhere to stand in front of it.</summary>
    public bool HasRoomToStand(FreeSpot spot) => spot.Surface != Surface.Wall || StandFor(spot, null, default) != null;

    /// <summary>Whether this is a spot Floor Plan added in another home. See <see cref="LiveRows.IsElsewhere"/>.</summary>
    public bool IsElsewhere(string name) => LiveRows.IsElsewhere(name, LoadedLayout());

    private static bool IsMadeHere(string name) => LiveRows.IsOurs(name) || name.StartsWith(FreeSpotName.Marker, StringComparison.Ordinal);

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
        _isSaveLoaded = true;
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

    /// <summary>
    /// Puts the layouts in, or with false only the default spots (UninstallPrep). One-piece spots stay either way: a
    /// save still has its pieces on them until they are moved, and RemoveFree takes each one out then.
    /// </summary>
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

    /// <summary>
    /// Makes a spot for one piece: its row, and in the loaded home its map points and marker. Gives the spot's final
    /// name, or null when it can't: while the layouts are off (UninstallPrep), with no table yet, every name or row id
    /// for that place taken, or the row refused.
    /// </summary>
    public string? AddFree(FreeSpot spot)
    {
        try
        {
            if (!_isUsingLayouts) return null;
            if (GameSingleton.Existing<ConfigManager>() is not { } config || config._Config_MapSlot_Dict is not { } table) return null;
            if (FreeSpotName.NewName(spot, _freeSpots.ContainsKey) is not { } name) return null;

            var rounded = FreeSpotName.Read(name) ?? spot;

            _freeSpots[name] = rounded;

            if (!AddFreeRow(config, table, name, rounded))
            {
                _freeSpots.Remove(name);

                return null;
            }

            PlaceFreeNow(config, name, rounded);

            return name;
        }
        catch (Exception ex)
        {
            ReportOnce("making a spot for one piece", ex);

            return null;
        }
    }

    /// <summary>Takes that one-piece spot out again: its row, points and marker. False when there was none by that name.</summary>
    public bool RemoveFree(string name)
    {
        if (!_freeSpots.Remove(name)) return false;

        try
        {
            if (GameSingleton.Existing<ConfigManager>() is { } config)
            {
                if (MapOf(config) is { } map && map.Pointer == _map) Unplace(map, name);

                if (_freeRows.Remove(name) is { } row && config._Config_MapSlot_Dict is { } table && table.Pointer == _table)
                {
                    var isCurrent = table._version == _tableVersion;

                    if (table.TryGetValue(row.Id, out var there) && there?.Name == name) table.Remove(row.Id);

                    config.InitMapSlotNameMap();

                    if (isCurrent) _tableVersion = table._version;
                }
            }
        }
        catch (Exception ex)
        {
            ReportOnce("taking out a spot for one piece", ex);
        }

        _freeRows.Remove(name);
        _placedFree.Remove(name);
        _noStand.Remove(name);

        return true;
    }

    /// <summary>
    /// Called just before a save's furniture is built, with the spot each piece stands on, and with none when a game starts.
    /// The one-piece spots among them become the ones in use, in place of any before.
    /// Their rows are in when it returns; their points and markers go in when the home is loaded.
    /// </summary>
    public void UseSaved(IReadOnlyList<string?> savedSpots)
    {
        _savedSpots = savedSpots;
        _isSaveLoaded = false;

        try
        {
            var spots = SaveSpots.From(savedSpots);
            var wanted = new Dictionary<string, FreeSpot>(StringComparer.Ordinal);

            foreach (var spot in spots)
            {
                var name = FreeSpotName.Write(spot);

                wanted[name] = FreeSpotName.Read(name) ?? spot;
            }

            foreach (var name in new List<string>(_freeSpots.Keys))
            {
                if (!wanted.ContainsKey(name)) RemoveFree(name);
            }

            foreach (var (name, spot) in wanted) _freeSpots.TryAdd(name, spot);

            // The rows go in now, through the same path as every other row, so the furniture built next finds them.
            if (GameSingleton.Existing<ConfigManager>() is { } config) ApplyRows(config);
        }
        catch (Exception ex)
        {
            ReportOnce("reading the one-piece spots of a save", ex);
        }
    }

    /// <summary>
    /// Gives the spot a row id and puts its row in the table. A table that is not the one read last gets the row when
    /// it is read. False when no id is left or the row could not go in.
    /// </summary>
    private bool AddFreeRow(ConfigManager config, Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table, string name, FreeSpot spot)
    {
        if (_freeRows.Add(name, spot, table.ContainsKey) is not { } row)
        {
            if (_reported.Add("free id " + name)) _log($"spot {name} was not made: no row id left for it");

            return false;
        }

        if (table.Pointer != _table) return true;

        var isCurrent = table._version == _tableVersion;

        if (!PutFreeRow(table, row))
        {
            _freeRows.Remove(name);

            return false;
        }

        config.InitMapSlotNameMap();

        if (isCurrent) _tableVersion = table._version;

        return true;
    }

    /// <summary>A one-piece spot's row, made like the game's wall rows. False when its id is someone else's.</summary>
    private bool PutFreeRow(Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table, SlotRow row)
    {
        if (table.TryGetValue(row.Id, out var there) && there != null)
        {
            if (there.Name == row.Name) return true;
            if (_reported.Add("id " + row.Id)) _log($"spot {row.Name} was not added: something else has its id {row.Id} in the game's table");

            return false;
        }

        table[row.Id] = new Config_MapSlot
        {
            ID = row.Id,
            MapID = row.Map,
            Name = row.Name,
            IsOpen = true,
            DemoTwoIsOpen = true,
            Type = row.Type,
            Room = row.Room,
            IsExtendable = false,
            UnlockTag = "",
            TowerRow = 0,
            UnlockTier = 0,
            UnlockCost = 0,
        };
        _touched.Add(row.Name);

        return true;
    }

    /// <summary>
    /// Gives every one-piece spot a row and puts the rows missing from the table in. A spot that gets no row is dropped
    /// and logged. True when a row went in.
    /// </summary>
    private bool PutFreeRows(Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table)
    {
        var isAdded = false;

        foreach (var (name, spot) in new List<KeyValuePair<string, FreeSpot>>(_freeSpots))
        {
            if (_freeRows.Has(name) || _freeRows.Add(name, spot, table.ContainsKey) != null) continue;

            if (_reported.Add("free id " + name)) _log($"spot {name} was not made: no row id left for it");

            _freeSpots.Remove(name);
        }

        foreach (var row in new List<SlotRow>(_freeRows.Rows))
        {
            if (table.ContainsKey(row.Id) && table[row.Id]?.Name == row.Name) continue;

            if (PutFreeRow(table, row)) isAdded = true;
            else
            {
                _freeRows.Remove(row.Name);
                _freeSpots.Remove(row.Name);
            }
        }

        return isAdded;
    }

    /// <summary>Places a new one-piece spot in the loaded home when the home's markers are found.</summary>
    private void PlaceFreeNow(ConfigManager config, string name, FreeSpot spot)
    {
        if (MapOf(config) is not { } map || map.Pointer != _map || IsRootStale(_map)) return;

        var made = new List<string>(1);

        PlaceFree(map, name, spot, made);
        _boxes.JoinAll(made);
    }

    /// <summary>
    /// Brings the game up to date with the layouts and the one-piece spots. Only what changed since the last call is
    /// touched; a new table, map or home gets everything again.
    /// </summary>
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

    /// <summary>
    /// Writes the rows that differ from the ones written last time. A table that is new, or changed by someone else,
    /// first gets every row of the layouts put back and is read again, so the game's rows are known as it made them.
    /// </summary>
    private void ApplyRows(ConfigManager config)
    {
        var table = config._Config_MapSlot_Dict;

        if (table == null) return;

        try
        {
            var isChanged = false;

            if (table.Pointer != _table || table._version != _tableVersion)
            {
                // The same table changed by someone else still has the layouts' rows in it; a new one never had them.
                if (table.Pointer == _table) WriteRows(table, LiveChanges.Rows(_written, NoRows));

                _written = NoRows;
                SnapshotRows(table);
                isChanged = true;
            }

            var wanted = LiveRows.Plan(_isUsingLayouts ? _layouts.Values : Array.Empty<FloorLayout>(), OriginalRow, Homes.Find(_homeId()));
            var diff = LiveChanges.Rows(_written, wanted);
            var skipped = WriteRows(table, diff);

            _written = skipped.Count == 0 ? wanted : Without(wanted, skipped);
            isChanged |= !diff.IsEmpty;
            isChanged |= PutFreeRows(table);

            if (isChanged) config.InitMapSlotNameMap();

            _tableVersion = table._version;

            if (isChanged && _reported.Add("rows " + wanted.Added.Count + "/" + wanted.Changed.Count))
            {
                _log($"spot table: {wanted.Added.Count} new and {wanted.Changed.Count} changed spot(s) across the homes, {_freeRows.Count} one-piece spot(s)");
            }
        }
        catch (Exception ex)
        {
            ReportOnce("writing the spot table", ex);
        }
    }

    /// <summary>
    /// Makes the table's rows match the change. Gives the names of the rows that could not be written: a changed row the
    /// table no longer has, or a new row whose id something else has.
    /// </summary>
    private HashSet<string> WriteRows(Il2CppSystem.Collections.Generic.Dictionary<int, Config_MapSlot> table, RowDiff diff)
    {
        var skipped = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in diff.Restore)
        {
            if (_rowObjects.TryGetValue(name, out var row) && row != null && _originalRows.TryGetValue(name, out var was)) Set(row, was);
        }

        foreach (var removed in diff.Remove)
        {
            if (table.TryGetValue(removed.Id, out var row) && row?.Name == removed.Name) table.Remove(removed.Id);
        }

        foreach (var write in diff.Write)
        {
            var row = _rowObjects.TryGetValue(write.Name, out var game) ? game : table.TryGetValue(write.Id, out var ours) && ours?.Name == write.Name ? ours : null;

            if (row == null)
            {
                skipped.Add(write.Name);

                continue;
            }

            Set(row, write);
            _touched.Add(write.Name);
        }

        foreach (var added in diff.Add)
        {
            if (table.ContainsKey(added.Id))
            {
                if (_reported.Add("id " + added.Id)) _log($"spot {added.Name} was not added: something else has its id {added.Id} in the game's table");

                skipped.Add(added.Name);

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
            _touched.Add(added.Name);
        }

        return skipped;
    }

    private static void Set(Config_MapSlot row, SlotRow to)
    {
        row.Type = to.Type;
        row.MapID = to.Map;
        row.Room = to.Room;
    }

    private static RowPlan Without(RowPlan plan, HashSet<string> names) =>
        new(plan.Added.Where(row => !names.Contains(row.Name)).ToList(), plan.Changed.Where(row => !names.Contains(row.Name)).ToList());

    /// <summary>Reads the table as the game made it. Only ever called with every row of the layouts put back.</summary>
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

    /// <summary>
    /// With the same map and markers as last time, only the spots that changed are put back and placed again. Anything
    /// else (a new map, a new home, a marker that came late) puts back everything and places it all again.
    /// </summary>
    private void ApplyLoadedHome(ConfigManager config)
    {
        var map = MapOf(config);

        if (map != null && map.Pointer == _map && !IsRootStale(_map) && !IsMissingMarker())
        {
            ApplyChanges(map);

            return;
        }

        RestorePoints(map);
        RestoreMarkers();
        _placed.Clear();
        _placedFree.Clear();
        _noStand.Clear();

        // The markers are read even without a layout: the editor reads the game's spots through them.
        if (map == null || !FindMarkers(map.Pointer)) return;

        var layout = LoadedLayout();

        if (layout != null) AdoptStrays(layout);
        if (layout != null && IsMissingMarker()) ReadMarkers();

        var made = new List<string>();

        if (layout != null)
        {
            foreach (var spot in layout.Spots) Place(map, spot, made);
        }

        PlaceFreeOfHome(map, made);
        _boxes.JoinAll(made);
    }

    /// <summary>
    /// Brings the spots the save's furniture stands on into this home's layout when they are in another one, so the
    /// furniture stays. Once per load, and only after it, when the markers are surely the loaded home's.
    /// </summary>
    private void AdoptStrays(FloorLayout layout)
    {
        if (!_isSaveLoaded) return;

        var strays = LiveRows.Strays(_savedSpots, layout, _layouts.Values);

        _isSaveLoaded = false;
        _savedSpots = Array.Empty<string?>();

        if (strays.Count == 0) return;

        layout.Adopt(strays);
        _log($"{strays.Count} spot(s) with furniture on them were in another home's layout and are now in the one for {layout.Home.English} too");
        Adopted?.Invoke(layout);
    }

    /// <summary>Puts back the spots no longer in the layout, and places again the ones that changed. The rest stay as they are.</summary>
    private void ApplyChanges(Config_Map map)
    {
        var wanted = LoadedLayout()?.Spots ?? (IReadOnlyList<EditedSpot>)Array.Empty<EditedSpot>();
        var diff = LiveChanges.Spots(_placed, wanted);
        var made = new List<string>();

        foreach (var name in diff.Gone)
        {
            Unplace(map, name);
            _placed.Remove(name);
        }

        foreach (var spot in diff.Placed)
        {
            Unplace(map, spot.Name);
            Place(map, spot, made);
        }

        PlaceFreeOfHome(map, made);

        // Joining also runs the screen's filters, which a spot moved to another floor needs even with no new box.
        if (!diff.IsEmpty || made.Count > 0) _boxes.JoinAll(made);
    }

    private void Place(Config_Map map, EditedSpot spot, List<string> made)
    {
        _placed[spot.Name] = spot;

        try
        {
            ApplySpot(map, spot, made);
        }
        catch (Exception ex)
        {
            ReportOnce("placing a spot in the home", ex);
        }
    }

    /// <summary>
    /// Places the one-piece spots that are not in the home yet. They all come from the loaded save, so the home in a
    /// spot's name isn't checked: up to 0.8.5 it was the character's own home, wherever they lived.
    /// </summary>
    private void PlaceFreeOfHome(Config_Map map, List<string> made)
    {
        if (_freeSpots.Count == 0) return;

        foreach (var (name, spot) in _freeSpots)
        {
            if (_placedFree.Contains(name)) continue;

            PlaceFree(map, name, spot, made);
        }
    }

    /// <summary>
    /// Puts one spot back as the game had it: its marker where it was, a copy Floor Plan made destroyed, and its points
    /// back or gone. A spot that was never placed is left alone.
    /// </summary>
    private void Unplace(Config_Map map, string name)
    {
        if (_clones.Remove(name, out var clone))
        {
            _screen.Leave(name);

            if (clone != null)
            {
                // Out of BuildingPos at once: Destroy only takes it away at the end of the frame.
                clone.transform.SetParent(null);
                Object.Destroy(clone);
            }
        }

        if (_originalMarkers.Remove(name, out var pose) && _markers.TryGetValue(name, out var marker) && marker != null) SetPose(marker, pose);
        if (_originalPoints.Remove(name, out var was)) RestorePoint(map, name, was);

        _placedFree.Remove(name);
        _noStand.Remove(name);
    }

    /// <summary>The layout of the home that is loaded, or null when it has none or the layouts are off.</summary>
    private FloorLayout? LoadedLayout() =>
        _isUsingLayouts && _loadedHome is { } home && _layouts.TryGetValue(home.Key, out var layout) ? layout : null;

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

    private void ApplySpot(Config_Map map, EditedSpot spot, List<string> made)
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

        Copy(template.Marker, spot.Name, spot.Pose, made);
        MovePoints(map, spot.Name, template.Name, template.Pose, spot.Pose);
    }

    /// <summary>
    /// Places a one-piece spot: a marker copied from the nearest game spot of its row's type, the piece's point exactly
    /// at the spot, tilt and all, and a point to stand on. On the floor the stand point follows the copied spot's; on a
    /// wall or a ceiling it is worked out from the spot.
    /// </summary>
    private void PlaceFree(Config_Map map, string name, FreeSpot spot, List<string> made)
    {
        try
        {
            if (_root == null) return;

            var type = FreeRows.TypeOf(spot);

            if (Template(map, new EditedSpot(name, true, type, spot.Map, 0, spot.Pose)) is not { } template)
            {
                if (_reported.Add("template " + name)) _log($"spot {name} was not placed: no spot in this home to copy its marker from");

                return;
            }

            if (!WriteFreePoints(map, name, spot, template.Name, template.Pose)) return;

            Copy(template.Marker, name, spot.Pose, made);
            _placedFree.Add(name);
            _moved.Add(name);
        }
        catch (Exception ex)
        {
            ReportOnce("placing a spot for one piece", ex);
        }
    }

    private void Copy(Transform template, string name, Pose pose, List<string> made)
    {
        var copy = Object.Instantiate(template.gameObject, _root!);

        copy.name = name;
        SetPose(copy.transform, pose);
        _clones[name] = copy;
        made.Add(name);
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

    /// <summary>
    /// Writes a one-piece spot's points. Without a stand point a character could walk round to the far side of a wall
    /// to use the piece, so one that finds none is logged once and kept in HasStandPoint, and the game picks one itself.
    /// </summary>
    private bool WriteFreePoints(Config_Map map, string name, FreeSpot spot, string source, Pose sourceMarker)
    {
        var positions = map._BuildingNodeMap_k__BackingField;
        var rotations = map._BuildingNodeRotationMap_k__BackingField;
        var actions = map._BuildingNodeActionPosMap_k__BackingField;
        var actionTurns = map._BuildingNodeActionRotationMap_k__BackingField;

        if (positions == null || rotations == null || actions == null || actionTurns == null) return false;

        var sourcePoints = _originalPoints.TryGetValue(source, out var kept) ? kept : Read(map, source);

        if (!_originalPoints.ContainsKey(name)) _originalPoints[name] = Read(map, name);

        positions[name] = ToVector(spot.Pose);
        rotations[name] = ToRotation(spot.Pose);
        _touched.Add(name);

        if (StandFor(spot, sourcePoints, sourceMarker) is { } stand)
        {
            actions[name] = ToVector(stand);
            actionTurns[name] = ToRotation(stand);

            return true;
        }

        actions.Remove(name);
        actionTurns.Remove(name);
        _noStand.Add(name);

        if (_reported.Add("stand " + name)) _log($"spot {name} has no point to stand on in front of it within reach");

        return true;
    }

    /// <summary>
    /// Where a character stands to use a one-piece spot. On the floor, the copied spot's stand point carried along, kept at floor height for a piece on a table. On a
    /// wall, the first point out from the wall that has walkable ground within 0.5 m on the open side. Under a ceiling,
    /// the walkable ground below it. The floor's height is the copied spot's stand point, else the lowest floor spot.
    /// </summary>
    private Pose? StandFor(FreeSpot spot, MapPoints? source, Pose sourceMarker)
    {
        if (spot.Surface == Surface.Floor)
        {
            if (source is not { Action: { } action }) return null;

            var carried = SpotMath.Follow(sourceMarker, spot.Pose, action);

            if (!FurnitureTops.IsRaised(carried.Y, action.Y)) return carried;

            // The piece is up on a table, but the character still stands on the floor.
            carried = carried with { Y = action.Y };

            return Walkable(carried) ?? carried;
        }

        if ((source?.Action?.Y ?? FloorYOf(spot.Map)) is not { } floorY) return null;

        if (spot.Surface == Surface.Ceiling)
        {
            var below = StandPoint.Below(spot.Pose, floorY);

            return Walkable(below) ?? below;
        }

        foreach (var point in StandPoint.InFront(spot.Pose, floorY, StandDistance))
        {
            if (Walkable(point) is { } found && StandPoint.IsInFront(spot.Pose, found.X, found.Z)) return found;
        }

        return null;
    }

    /// <summary>The walkable ground nearest the point within reach, keeping the point's turn, or null when there is none.</summary>
    private static Pose? Walkable(Pose point)
    {
        if (!NavMesh.SamplePosition(ToVector(point), out var hit, StandReach, NavMesh.AllAreas)) return null;

        var at = hit.position;

        return point with { X = at.x, Y = at.y, Z = at.z };
    }

    /// <summary>The height of a floor of the loaded home: its lowest spot that stands on the floor, or null with none.</summary>
    private double? FloorYOf(int map)
    {
        double? lowest = null;

        foreach (var (name, marker) in _markers)
        {
            if (marker == null || OriginalRow(name) is not { } row || row.Map != map || !SlotTypes.StandsOnFloor(row.Type)) continue;
            if (OriginalMarker(name) is not { } pose) continue;

            lowest = lowest is { } low ? Math.Min(low, pose.Y) : pose.Y;
        }

        return lowest;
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
            foreach (var (name, was) in _originalPoints) RestorePoint(map, name, was);
        }
        catch (Exception ex)
        {
            ReportOnce("putting the map's spot points back", ex);
        }

        _originalPoints.Clear();
    }

    /// <summary>Puts one name's points back as they were, or takes them out when it had none.</summary>
    private static void RestorePoint(Config_Map map, string name, MapPoints? was)
    {
        var positions = map._BuildingNodeMap_k__BackingField;
        var rotations = map._BuildingNodeRotationMap_k__BackingField;
        var actions = map._BuildingNodeActionPosMap_k__BackingField;
        var actionTurns = map._BuildingNodeActionRotationMap_k__BackingField;

        if (was is not { } points)
        {
            positions?.Remove(name);
            rotations?.Remove(name);
            actions?.Remove(name);
            actionTurns?.Remove(name);

            return;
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
        _loadedHome = Homes.Find(_homeId());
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

            // Copies a former game left behind would be found again by name; they are not the game's. Our own copies stay.
            if (IsMadeHere(name) && !(_clones.TryGetValue(name, out var mine) && mine == child.gameObject))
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
            foreach (var clone in _clones.Values)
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
