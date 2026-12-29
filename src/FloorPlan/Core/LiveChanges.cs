using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// What to do to the game's spot table to go from the rows written last time to the ones wanted now: game rows to put
/// back as they were (by name), rows to write over (Type, MapID and Room, by id), our rows to take out, and new rows.
/// </summary>
public sealed record RowDiff(IReadOnlyList<string> Restore, IReadOnlyList<SlotRow> Write, IReadOnlyList<SlotRow> Remove, IReadOnlyList<SlotRow> Add)
{
    public static readonly RowDiff None = new(Array.Empty<string>(), Array.Empty<SlotRow>(), Array.Empty<SlotRow>(), Array.Empty<SlotRow>());

    public bool IsEmpty => Restore.Count == 0 && Write.Count == 0 && Remove.Count == 0 && Add.Count == 0;
}

/// <summary>Which spots of the loaded home to put back as the game had them, and which to place again.</summary>
public sealed record SpotDiff(IReadOnlyList<string> Gone, IReadOnlyList<EditedSpot> Placed)
{
    public bool IsEmpty => Gone.Count == 0 && Placed.Count == 0;
}

/// <summary>
/// Working out only what changed, so a move of one spot touches that spot and its row and nothing else. Everything
/// else in the home and the table stays exactly as it is.
/// </summary>
public static class LiveChanges
{
    /// <summary>The rows to touch to go from the plan written last time to the one wanted now.</summary>
    public static RowDiff Rows(RowPlan written, RowPlan wanted)
    {
        var restore = new List<string>();
        var write = new List<SlotRow>();
        var remove = new List<SlotRow>();
        var add = new List<SlotRow>();
        var wasChanged = ByName(written.Changed);
        var isChanged = ByName(wanted.Changed);
        var wasAdded = ById(written.Added);
        var isAdded = ById(wanted.Added);

        foreach (var row in wanted.Changed)
        {
            if (!wasChanged.TryGetValue(row.Name, out var before) || before != row) write.Add(row);
        }

        foreach (var row in written.Changed)
        {
            if (!isChanged.ContainsKey(row.Name)) restore.Add(row.Name);
        }

        foreach (var row in wanted.Added)
        {
            if (!wasAdded.TryGetValue(row.Id, out var before)) add.Add(row);
            else if (before != row) write.Add(row);
        }

        foreach (var row in written.Added)
        {
            if (!isAdded.ContainsKey(row.Id)) remove.Add(row);
        }

        return new RowDiff(restore, write, remove, add);
    }

    /// <summary>
    /// The spots placed last time against the ones wanted now: a spot no longer wanted goes back to the game's, and a
    /// spot new or changed in any way is placed again. Spots that did not change are left alone.
    /// </summary>
    public static SpotDiff Spots(IReadOnlyDictionary<string, EditedSpot> placed, IEnumerable<EditedSpot> wanted)
    {
        var gone = new List<string>();
        var again = new List<EditedSpot>();
        var wantedNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var spot in wanted)
        {
            wantedNames.Add(spot.Name);

            if (!placed.TryGetValue(spot.Name, out var before) || before != spot) again.Add(spot);
        }

        foreach (var name in placed.Keys)
        {
            if (!wantedNames.Contains(name)) gone.Add(name);
        }

        gone.Sort(StringComparer.Ordinal);

        return new SpotDiff(gone, again);
    }

    private static Dictionary<string, SlotRow> ByName(IReadOnlyList<SlotRow> rows)
    {
        var map = new Dictionary<string, SlotRow>(StringComparer.Ordinal);

        foreach (var row in rows) map[row.Name] = row;

        return map;
    }

    private static Dictionary<int, SlotRow> ById(IReadOnlyList<SlotRow> rows)
    {
        var map = new Dictionary<int, SlotRow>();

        foreach (var row in rows) map[row.Id] = row;

        return map;
    }
}

/// <summary>
/// The rows of the one-piece spots: each spot's name and its row, with a row id of its own that clashes with no game
/// row, no row of a layout and no Package Bank row. The ids only last for the game session, since a save keeps a
/// piece's spot by name.
/// </summary>
public sealed class FreeRows
{
    /// <summary>The first id for a one-piece spot. Layout spots use 9_000_000 and up, Package Bank 9_500_000 and up.</summary>
    public const int FirstId = 9_100_000;

    public const int LastId = 9_499_999;

    private readonly Dictionary<string, SlotRow> _rows = new(StringComparer.Ordinal);
    private readonly HashSet<int> _ids = new();
    private int _nextId = FirstId;

    public int Count => _rows.Count;

    public IEnumerable<SlotRow> Rows => _rows.Values;

    public bool Has(string name) => _rows.ContainsKey(name);

    public SlotRow? Find(string name) => _rows.TryGetValue(name, out var row) ? row : null;

    /// <summary>
    /// The row type for a one-piece spot: anything on a wall or a ceiling is a wall row (type 4), which Floor Plan does
    /// not count as standing on the floor. A piece on the floor keeps its own type.
    /// </summary>
    public static int TypeOf(FreeSpot spot) => spot.Surface != Surface.Floor || spot.Type == 0 ? SlotTypes.Wall : spot.Type;

    /// <summary>
    /// A row for the spot under that name, with the first id that neither the table (isTaken) nor these rows use, or
    /// null when the name is in already or no id is left. Room 0 lets any room's piece in.
    /// </summary>
    public SlotRow? Add(string name, FreeSpot spot, Func<int, bool> isTaken)
    {
        if (_rows.ContainsKey(name) || NewId(isTaken) is not { } id) return null;

        var row = new SlotRow(id, name, TypeOf(spot), spot.Map, 0);

        _rows[name] = row;
        _ids.Add(id);

        return row;
    }

    /// <summary>Takes the spot's row out, and gives it back, or null when it was not in.</summary>
    public SlotRow? Remove(string name)
    {
        if (!_rows.Remove(name, out var row)) return null;

        _ids.Remove(row.Id);

        return row;
    }

    private int? NewId(Func<int, bool> isTaken)
    {
        var count = LastId - FirstId + 1;

        for (var step = 0; step < count; step++)
        {
            var id = FirstId + (_nextId - FirstId + step) % count;

            if (_ids.Contains(id) || isTaken(id)) continue;

            _nextId = id == LastId ? FirstId : id + 1;

            return id;
        }

        return null;
    }
}
