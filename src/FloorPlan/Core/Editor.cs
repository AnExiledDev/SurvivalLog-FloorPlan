using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// What the next click on the world does. Picking selects the spot clicked; placing puts a spot where the floor was
/// clicked: a new one of <see cref="Placing.NewType"/>, or the selected one when that is null.
/// </summary>
public abstract record ClickMode
{
    private ClickMode()
    {
    }

    public sealed record Picking : ClickMode;

    public sealed record Placing(int? NewType) : ClickMode;
}

/// <summary>What an editor action did: whether the layout changed (so it is saved and redrawn) and the line the bar shows.</summary>
public readonly record struct Outcome(bool IsChanged, string Note)
{
    public static Outcome Changed(string note) => new(true, note);

    public static Outcome Unchanged(string note) => new(false, note);
}

/// <summary>
/// The Floor Plan editor for one home: the layout being built, the game's own spots it starts from, what is selected,
/// and what a click does. The notes it returns are keys into <see cref="Texts"/>.
/// </summary>
public sealed class Editor
{
    /// <summary>Where a new wall or tabletop spot starts above the floor when the floor has none of its type to copy.</summary>
    private const double WallHeight = 1.2;
    private const double TabletopHeight = 0.8;

    private readonly Dictionary<string, GameSpot> _gameSpots = new();

    public Editor(FloorLayout layout, IEnumerable<GameSpot> gameSpots)
    {
        Layout = layout;

        foreach (var spot in gameSpots) _gameSpots[spot.Name] = spot;
    }

    public FloorLayout Layout { get; }

    public string? Selected { get; private set; }

    public ClickMode Mode { get; private set; } = new ClickMode.Picking();

    public int Step { get; private set; } = Core.Nudge.DefaultStep;

    public IEnumerable<GameSpot> GameSpots => _gameSpots.Values;

    public bool IsGameSpot(string name) => _gameSpots.ContainsKey(name);

    /// <summary>Every spot of the home as it is now: the game's own, as edited where they were changed, and the new ones.</summary>
    public IEnumerable<EditedSpot> AllSpots
    {
        get
        {
            foreach (var spot in _gameSpots.Values) yield return Layout.Find(spot.Name) ?? EditedSpot.From(spot);

            foreach (var spot in Layout.Spots)
            {
                if (!_gameSpots.ContainsKey(spot.Name)) yield return spot;
            }
        }
    }

    /// <summary>The selected spot as it is now: as edited, or as the game has it while it is unchanged.</summary>
    public EditedSpot? Current => Selected == null ? null : SpotNamed(Selected);

    /// <summary>Whether the selected spot is one of the game's own (a changed one included), not a new one.</summary>
    public bool IsSelectedChanged => Selected != null && Layout.Find(Selected) is { IsNew: false };

    public Outcome Add(int type)
    {
        if (!SlotTypes.IsEditable(type)) return Outcome.Unchanged(Texts.Keys.CannotEdit);

        Mode = new ClickMode.Placing(type);

        return Outcome.Unchanged(Texts.Keys.ClickToPlace);
    }

    public Outcome Move()
    {
        if (Current == null) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        Mode = new ClickMode.Placing(null);

        return Outcome.Unchanged(Texts.Keys.ClickToMove);
    }

    public Outcome Cancel()
    {
        Mode = new ClickMode.Picking();

        return Outcome.Unchanged(Texts.Keys.ClickToSelect);
    }

    public void ChangeStep(int step) => Step = Core.Nudge.ClampStep(step);

    /// <summary>A click on a spot's box: in picking mode it selects that spot, if the editor may touch it.</summary>
    public Outcome ClickSpot(string name)
    {
        if (Mode is not ClickMode.Picking) return Outcome.Unchanged(Texts.Keys.ClickTheFloor);
        if (SpotNamed(name) is not { } spot) return Outcome.Unchanged(Texts.Keys.ClickToSelect);
        if (!SlotTypes.IsEditable(spot.Type)) return Outcome.Unchanged(Texts.Keys.CannotEdit);

        Selected = name;

        return Outcome.Unchanged(Texts.Keys.Selected);
    }

    /// <summary>A click on the floor of a floor (map). In placing mode it puts the spot there and goes back to picking.</summary>
    public Outcome ClickFloor(double x, double y, double z, int map)
    {
        if (Mode is not ClickMode.Placing placing) return Outcome.Unchanged(Texts.Keys.ClickToSelect);
        if (!Floors.IsKnown(map)) return Outcome.Unchanged(Texts.Keys.NotAFloor);

        Mode = new ClickMode.Picking();

        if (placing.NewType is { } type)
        {
            var pose = NewPose(type, x, y, z, map);

            Selected = Layout.Add(type, map, NearestRoom(pose, map), pose);

            return Outcome.Changed(Texts.Keys.Added);
        }

        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        var height = SlotTypes.StandsOnFloor(spot.Type) ? y : spot.Map == map ? spot.Pose.Y : StartHeight(spot.Type, x, y, z, map);
        var moved = spot.Pose.At(x, height, z);

        Layout.Put(spot with { Map = map, Room = NearestRoom(moved, map), Pose = moved });

        return Outcome.Changed(Texts.Keys.Moved);
    }

    public Outcome Nudge(NudgeDirection direction, double cameraForwardX, double cameraForwardZ)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        var (dx, dy, dz) = Core.Nudge.Delta(direction, Step, cameraForwardX, cameraForwardZ);

        Layout.Put(spot with { Pose = spot.Pose.Moved(dx, dy, dz) });

        return Outcome.Changed(Texts.Keys.Moved);
    }

    /// <summary>Turns the selected spot by the step's angle: clockwise seen from above for a positive direction.</summary>
    public Outcome Turn(int direction)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        Layout.Put(spot with { Pose = spot.Pose.Turned(Math.Sign(direction) * Core.Nudge.Turns[Step]) });

        return Outcome.Changed(Texts.Keys.Turned);
    }

    public Outcome Resize(int type)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);
        if (!SlotTypes.IsSize(spot.Type) || !SlotTypes.IsSize(type)) return Outcome.Unchanged(Texts.Keys.OnlySizes);
        if (spot.Type == type) return Outcome.Unchanged(Texts.Keys.Selected);

        Layout.Put(spot with { Type = type });

        return Outcome.Changed(Texts.Keys.Resized);
    }

    /// <summary>Deletes a new spot, or puts a changed game spot back as the game has it.</summary>
    public Outcome Delete()
    {
        if (Selected is not { } name) return Outcome.Unchanged(Texts.Keys.SelectFirst);
        if (!Layout.Remove(name)) return Outcome.Unchanged(Texts.Keys.NothingToReset);

        if (!IsGameSpot(name))
        {
            Selected = null;

            return Outcome.Changed(Texts.Keys.Deleted);
        }

        return Outcome.Changed(Texts.Keys.Reset);
    }

    public Outcome Undo()
    {
        if (!Layout.Undo()) return Outcome.Unchanged(Texts.Keys.NothingToUndo);

        // An undone add leaves its spot selected by a name that is gone.
        if (Selected != null && SpotNamed(Selected) == null) Selected = null;

        return Outcome.Changed(Texts.Keys.Undone);
    }

    public Outcome Deselect()
    {
        Selected = null;
        Mode = new ClickMode.Picking();

        return Outcome.Unchanged(Texts.Keys.ClickToSelect);
    }

    private EditedSpot? SpotNamed(string name)
    {
        if (Layout.Find(name) is { } edited) return edited;

        return _gameSpots.TryGetValue(name, out var spot) ? EditedSpot.From(spot) : null;
    }

    /// <summary>
    /// A new spot copies the turn of the nearest spot of its type on that floor, so it faces the way its neighbours do; a
    /// spot that does not stand on the floor also takes that spot's height.
    /// </summary>
    private Pose NewPose(int type, double x, double y, double z, int map)
    {
        var at = new Pose(x, y, z, 0, 0, 0);
        var model = Nearest(at, map, spot => spot.Type == type);
        var height = SlotTypes.StandsOnFloor(type) ? y : StartHeight(type, x, y, z, map);

        return model == null ? at.At(x, height, z) : model.Pose.At(x, height, z);
    }

    private double StartHeight(int type, double x, double y, double z, int map)
    {
        var model = Nearest(new Pose(x, y, z, 0, 0, 0), map, spot => spot.Type == type);

        if (model != null) return model.Pose.Y;

        return y + (type == SlotTypes.Wall ? WallHeight : TabletopHeight);
    }

    /// <summary>The room of the nearest game spot on that floor, or 0 when the floor has none.</summary>
    private int NearestRoom(Pose at, int map) => Nearest(at, map, spot => spot.Room > 0)?.Room ?? 0;

    private GameSpot? Nearest(Pose at, int map, Func<GameSpot, bool> isWanted)
    {
        GameSpot? nearest = null;
        var best = double.MaxValue;

        foreach (var spot in _gameSpots.Values)
        {
            if (spot.Map != map || !isWanted(spot)) continue;

            var distance = spot.Pose.FlatDistanceTo(at);

            if (distance < best) (nearest, best) = (spot, distance);
        }

        return nearest;
    }
}
