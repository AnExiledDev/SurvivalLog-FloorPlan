using System;
using System.Collections.Generic;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>
/// One home's layout: the spots added and the game spots changed, each at most once, with the edits that led there kept
/// for undo. Every edit is one undo step.
/// </summary>
public sealed class FloorLayout
{
    public const int MaxUndo = 200;
    public const string NewNamePrefix = "FloorPlan_";

    /// <summary>The highest number a new spot's name can have: the game's table has room for 999 new spots per home.</summary>
    public const int MaxNumber = 999;

    /// <summary>The spot the last undo step moved, while a held key may still add to that step.</summary>
    private string? _run;

    private readonly List<List<EditedSpot>> _undo = new();
    private readonly List<List<EditedSpot>> _redo = new();
    private List<EditedSpot> _spots;

    public FloorLayout(Home home, IEnumerable<EditedSpot>? spots = null, int highestNumber = 0)
    {
        Home = home;
        _spots = new List<EditedSpot>(spots ?? Array.Empty<EditedSpot>());
        HighestNumber = HighestIn(_spots, highestNumber);
    }

    public Home Home { get; }

    /// <summary>
    /// The highest number a new spot here has ever had. Kept in the file, so a deleted spot's name is not given to a
    /// new spot: another save of the character may still have furniture on the old one.
    /// </summary>
    public int HighestNumber { get; private set; }

    public IReadOnlyList<EditedSpot> Spots => _spots;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public int NewCount => _spots.FindAll(spot => spot.IsNew).Count;

    public int ChangedCount => _spots.Count - NewCount;

    public EditedSpot? Find(string name) => _spots.Find(spot => spot.Name == name);

    /// <summary>Adds a new spot under the next name, which it returns, or null when the home has no name left.</summary>
    public string? Add(int type, int map, int room, Pose pose)
    {
        if (NextNumber() is not { } number) return null;

        var name = NameOf(number);

        Remember();
        _spots.Add(new EditedSpot(name, true, type, map, room, pose));
        HighestNumber = Math.Max(HighestNumber, number);

        return name;
    }

    /// <summary>
    /// Puts a spot in the layout, in place of the one of that name if there is one. One undo step, or part of the last
    /// step when <paramref name="isRepeat"/> and that step moved the same spot: a key held down is one step.
    /// </summary>
    public void Put(EditedSpot spot, bool isRepeat = false)
    {
        var index = _spots.FindIndex(existing => existing.Name == spot.Name);

        if (isRepeat && _run == spot.Name) _spots = new List<EditedSpot>(_spots);
        else Remember();

        _run = spot.Name;

        if (index < 0) _spots.Add(spot);
        else _spots[index] = spot;
    }

    /// <summary>A new spot is deleted; a changed game spot goes back to how the game has it.</summary>
    public bool Remove(string name)
    {
        var index = _spots.FindIndex(spot => spot.Name == name);

        if (index < 0) return false;

        Remember();
        _spots.RemoveAt(index);

        return true;
    }

    /// <summary>Swaps every spot for these, as loading a preset does. One undo step.</summary>
    public void ReplaceAll(IEnumerable<EditedSpot> spots)
    {
        Remember();
        _spots = new List<EditedSpot>(spots);
        HighestNumber = HighestIn(_spots, HighestNumber);
    }

    /// <summary>
    /// Takes in spots from another home's layout under the names they have. Not an edit: what came before can't be
    /// undone any more, since that would take them out again.
    /// </summary>
    public void Adopt(IEnumerable<EditedSpot> spots)
    {
        EndRun();
        _undo.Clear();
        _redo.Clear();
        _spots = new List<EditedSpot>(_spots);
        _spots.AddRange(spots);
    }

    /// <summary>The next edit starts a new undo step, whatever it is.</summary>
    public void EndRun() => _run = null;

    public bool Undo()
    {
        EndRun();

        if (_undo.Count == 0) return false;

        _redo.Add(_spots);
        _spots = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);

        return true;
    }

    /// <summary>Puts back the last edit undone. Any new edit after an undo clears what can be put back.</summary>
    public bool Redo()
    {
        EndRun();

        if (_redo.Count == 0) return false;

        _undo.Add(_spots);
        _spots = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);

        return true;
    }

    /// <summary>
    /// FloorPlan_ then the home's key and a number of at least two digits. Every home's spots sit in one table in the
    /// game, so the home's key keeps each home's new spots apart.
    /// </summary>
    public string NameOf(int number) => NewNamePrefix + Home.Key + "_" + number.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>
    /// The number after the highest one ever used here. Only once the numbers run out is a free lower one used again,
    /// and when all of them are taken there is none.
    /// </summary>
    public int? NextNumber()
    {
        var highest = HighestIn(_spots, HighestNumber);

        if (highest < MaxNumber) return highest + 1;

        for (var number = 1; number <= MaxNumber; number++)
        {
            if (Find(NameOf(number)) == null) return number;
        }

        return null;
    }

    /// <summary>The highest number a new spot in the list has, or the given one when that is higher.</summary>
    private int HighestIn(List<EditedSpot> spots, int highest)
    {
        foreach (var spot in spots)
        {
            if (NumberOf(spot.Name) is { } number) highest = Math.Max(highest, number);
        }

        return highest;
    }

    private int? NumberOf(string name)
    {
        var prefix = NewNamePrefix + Home.Key + "_";

        if (!name.StartsWith(prefix, StringComparison.Ordinal)) return null;

        return int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private void Remember()
    {
        EndRun();
        _redo.Clear();
        _undo.Add(new List<EditedSpot>(_spots));

        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
    }
}
