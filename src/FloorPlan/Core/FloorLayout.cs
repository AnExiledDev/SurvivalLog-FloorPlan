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

    private readonly List<List<EditedSpot>> _undo = new();
    private List<EditedSpot> _spots;

    public FloorLayout(Home home, IEnumerable<EditedSpot>? spots = null)
    {
        Home = home;
        _spots = new List<EditedSpot>(spots ?? Array.Empty<EditedSpot>());
    }

    public Home Home { get; }

    public IReadOnlyList<EditedSpot> Spots => _spots;

    public bool CanUndo => _undo.Count > 0;

    public int NewCount => _spots.FindAll(spot => spot.IsNew).Count;

    public int ChangedCount => _spots.Count - NewCount;

    public EditedSpot? Find(string name) => _spots.Find(spot => spot.Name == name);

    /// <summary>Adds a new spot under the next free name, which it returns.</summary>
    public string Add(int type, int map, int room, Pose pose)
    {
        var name = NextName();

        Remember();
        _spots.Add(new EditedSpot(name, true, type, map, room, pose));

        return name;
    }

    /// <summary>Puts a spot in the layout, in place of the one of that name if there is one. One undo step.</summary>
    public void Put(EditedSpot spot)
    {
        var index = _spots.FindIndex(existing => existing.Name == spot.Name);

        Remember();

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
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;

        _spots = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);

        return true;
    }

    /// <summary>
    /// FloorPlan_ then the home's key and a two-digit number, the lowest one free. Every home's spots sit in one table
    /// in the game, so the home's key keeps the three homes' new spots apart.
    /// </summary>
    public string NextName()
    {
        for (var number = 1; ; number++)
        {
            var name = NewNamePrefix + Home.Key + "_" + number.ToString("00", CultureInfo.InvariantCulture);

            if (Find(name) == null) return name;
        }
    }

    private void Remember()
    {
        _undo.Add(new List<EditedSpot>(_spots));

        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
    }
}
