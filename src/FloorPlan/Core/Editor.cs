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

    /// <summary>The next click on a spot lines the selected spot up with it.</summary>
    public sealed record Aligning : ClickMode;
}

/// <summary>Which way Add beside puts the copy: left or right as the camera looks, or in front of the spot.</summary>
public enum BesideSide
{
    Left,
    Right,
    Front,
}

/// <summary>Where a click on the floor would put a spot while placing, and the lines that show what it lined up with.</summary>
public sealed record Placement(int Type, int Map, Pose Pose, IReadOnlyList<GuideLine> Guides);

/// <summary>What an editor action did: whether the layout changed (so it is saved and redrawn) and the line the bar shows.</summary>
public readonly record struct Outcome(bool IsChanged, string Note)
{
    public static Outcome Changed(string note) => new(true, note);

    public static Outcome Unchanged(string note) => new(false, note);
}

/// <summary>
/// The Floor Plan editor for one home: the layout being built, the game's spots it starts from, what is selected,
/// and what a click does. The notes it returns are keys into <see cref="Texts"/>.
/// </summary>
public sealed class Editor
{
    /// <summary>Where a new wall or tabletop spot starts above the floor when the floor has none of its type to copy.</summary>
    private const double WallHeight = 1.2;
    private const double TabletopHeight = 0.8;

    /// <summary>Spots within this much height of each other are on one level for lining up.</summary>
    private const double LevelBand = 0.5;

    /// <summary>Wall spots on one wall can hang this far apart in height and still line up.</summary>
    private const double WallLevelBand = 1.0;

    private readonly Dictionary<string, GameSpot> _gameSpots = new();
    private readonly Func<string, bool> _isLocked;
    private List<Problem> _problems = new();

    /// <param name="isLocked">Whether one of the game's spots is still locked; no spot may be put into a locked one.</param>
    public Editor(FloorLayout layout, IEnumerable<GameSpot> gameSpots, Surroundings? around = null, Func<string, bool>? isLocked = null)
    {
        Layout = layout;
        Around = around ?? Surroundings.Plain;
        _isLocked = isLocked ?? (_ => false);

        foreach (var spot in gameSpots) _gameSpots[spot.Name] = spot;
    }

    public FloorLayout Layout { get; }

    /// <summary>The boxes of each type and the home's walls, for the lining-up tools and Check floor.</summary>
    public Surroundings Around { get; }

    /// <summary>What the last Check floor found, and which of them is shown (-1 before any is).</summary>
    public IReadOnlyList<Problem> Problems => _problems;

    public int ProblemIndex { get; private set; } = -1;

    /// <summary>Whether Check floor has run since the editor opened.</summary>
    public bool HasChecked { get; private set; }

    /// <summary>The problem being shown, if any.</summary>
    public Problem? ShownProblem => ProblemIndex >= 0 && ProblemIndex < _problems.Count ? _problems[ProblemIndex] : null;

    public string? Selected { get; private set; }

    public ClickMode Mode { get; private set; } = new ClickMode.Picking();

    public int Step { get; private set; } = Core.Nudge.DefaultStep;

    public IEnumerable<GameSpot> GameSpots => _gameSpots.Values;

    public bool IsGameSpot(string name) => _gameSpots.ContainsKey(name);

    /// <summary>Whether the spot is one of the game's that is still locked.</summary>
    public bool IsLocked(string name) => _gameSpots.ContainsKey(name) && _isLocked(name);

    /// <summary>Every spot of the home as it is now: the game's, as edited where they were changed, and the new ones.</summary>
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

    /// <summary>Whether the selected spot is one of the game's (a changed one included), not a new one.</summary>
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
        if (Mode is ClickMode.Aligning) return AlignTo(name);
        if (Mode is not ClickMode.Picking) return Outcome.Unchanged(Texts.Keys.ClickTheFloor);
        if (SpotNamed(name) is not { } spot) return Outcome.Unchanged(LiveRows.IsPackageBanks(name) ? Texts.Keys.PackageBankSpot : Texts.Keys.UnknownSpot);
        if (!SlotTypes.IsEditable(spot.Type)) return Outcome.Unchanged(Texts.Keys.CannotEdit);

        Selected = name;

        return Outcome.Unchanged(Texts.Keys.Selected);
    }

    /// <summary>
    /// A click on the floor of a floor (map). In placing mode it puts the spot there, snapped when asked (see
    /// <see cref="Preview"/>), and goes back to picking.
    /// </summary>
    public Outcome ClickFloor(double x, double y, double z, int map, bool snap = false)
    {
        if (Mode is ClickMode.Aligning) return Outcome.Unchanged(Texts.Keys.AlignClickSpot);
        if (Mode is not ClickMode.Placing placing) return Outcome.Unchanged(Texts.Keys.ClickToSelect);
        if (!Floors.IsKnown(map)) return Outcome.Unchanged(Texts.Keys.NotAFloor);

        if (Preview(x, y, z, map, snap) is not { } place)
        {
            Mode = new ClickMode.Picking();

            return Outcome.Unchanged(Texts.Keys.SelectFirst);
        }

        Mode = new ClickMode.Picking();

        var room = NearestRoom(place.Pose, map);

        if (placing.NewType is { } type)
        {
            if (IsIntoLocked(null, new EditedSpot("", true, type, map, room, place.Pose))) return Outcome.Unchanged(Texts.Keys.OnLocked);

            if (Layout.Add(type, map, room, place.Pose) is not { } added) return Outcome.Unchanged(Texts.Keys.HomeFull);

            Selected = added;

            return Outcome.Changed(Texts.Keys.Added);
        }

        var spot = Current!;
        var moved = spot with { Map = map, Room = room, Pose = place.Pose };

        if (IsIntoLocked(spot, moved)) return Outcome.Unchanged(Texts.Keys.OnLocked);

        Layout.Put(moved);

        return Outcome.Changed(Texts.Keys.Moved);
    }

    /// <summary>
    /// Where a click on the floor at that point would put the spot being placed, or null when nothing is being placed.
    /// Snapped, a spot near a wall turns its back to it and goes flush (a tabletop spot never does), and lines up with
    /// the edges of the spots and walls near it.
    /// </summary>
    public Placement? Preview(double x, double y, double z, int map, bool snap)
    {
        if (Mode is not ClickMode.Placing placing || !Floors.IsKnown(map)) return null;

        int type;
        Pose pose;
        string? moving = null;

        if (placing.NewType is { } newType)
        {
            type = newType;
            pose = NewPose(newType, x, y, z, map);
        }
        else if (Current is { } spot)
        {
            var height = SlotTypes.StandsOnFloor(spot.Type) ? y : spot.Map == map ? spot.Pose.Y : StartHeight(spot.Type, x, y, z, map);

            type = spot.Type;
            pose = spot.Pose.At(x, height, z);
            moving = spot.Name;
        }
        else
        {
            return null;
        }

        if (!snap) return new Placement(type, map, pose, Array.Empty<GuideLine>());

        var snapped = Align.Snap(pose, Around.FootprintOf(type), type != SlotTypes.Tabletop, BlocksFor(moving, type, map, pose.Y));

        return new Placement(type, map, snapped.Pose, snapped.Guides);
    }

    /// <summary>
    /// Slides the selected spot that way (as the camera looks) until it touches what is ahead: flush with a wall, a tiny
    /// gap short of another spot.
    /// </summary>
    public Outcome Slide(NudgeDirection direction, double cameraForwardX, double cameraForwardZ)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);
        if (Align.Way(direction, cameraForwardX, cameraForwardZ) is not { } way) return Outcome.Unchanged(Texts.Keys.Selected);

        var box = Around.FootprintOf(spot.Type).Around(spot.Pose);
        var distance = Align.Slide(box, way, BlocksFor(spot.Name, spot.Type, spot.Map, spot.Pose.Y));

        if (distance is not { } d) return Outcome.Unchanged(Texts.Keys.NothingAhead);
        if (d <= Align.Tolerance) return Outcome.Unchanged(Texts.Keys.AlreadyTouching);

        return Put(spot, spot with { Pose = Align.Moved(spot.Pose, way, d) }, Texts.Keys.Slid);
    }

    /// <summary>Puts the changed spot into the layout, unless that pushes it into a locked spot it was clear of.</summary>
    private Outcome Put(EditedSpot before, EditedSpot after, string note)
    {
        if (IsIntoLocked(before, after)) return Outcome.Unchanged(Texts.Keys.OnLocked);

        Layout.Put(after);

        return Outcome.Changed(note);
    }

    /// <summary>
    /// Whether the spot as it would be reaches into a locked spot that it did not reach into before (none for a new
    /// spot), so a spot already in one can still be moved out of it.
    /// </summary>
    public bool IsIntoLocked(EditedSpot? before, EditedSpot after)
    {
        foreach (var name in _gameSpots.Keys)
        {
            if (name == after.Name || !_isLocked(name) || SpotNamed(name) is not { } locked) continue;
            if (!IsInto(after, locked)) continue;
            if (before == null || !IsInto(before, locked)) return true;
        }

        return false;
    }

    /// <summary>Whether two spots' boxes reach into each other on one level of one floor.</summary>
    private bool IsInto(EditedSpot spot, EditedSpot other) =>
        spot.Map == other.Map
        && IsLevel(spot.Type, spot.Pose.Y, other)
        && FloorCheck.IsInto(Around.FootprintOf(spot.Type).Around(spot.Pose), Around.FootprintOf(other.Type).Around(other.Pose));

    /// <summary>
    /// Whether another spot is on the level a spot of that type at that height lines up against: floor spots (and doors)
    /// near its height for a floor spot, walls and windows for a wall spot, its own type otherwise.
    /// </summary>
    private static bool IsLevel(int type, double y, EditedSpot other) =>
        SlotTypes.StandsOnFloor(type)
            ? (SlotTypes.StandsOnFloor(other.Type) || other.Type == SlotTypes.Door) && Math.Abs(other.Pose.Y - y) < LevelBand
            : type == SlotTypes.Wall
                ? other.Type is SlotTypes.Wall or SlotTypes.Window && Math.Abs(other.Pose.Y - y) < WallLevelBand
                : other.Type == type && Math.Abs(other.Pose.Y - y) < LevelBand;

    /// <summary>
    /// Adds a spot of the selected one's type and turn beside it: left or right as the camera looks, a tiny gap away,
    /// or in front of it with the walk gap between. The new spot is selected, so pressing again adds the next one.
    /// </summary>
    public Outcome AddBeside(BesideSide side, double cameraForwardX, double cameraForwardZ, double walkGap)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        var footprint = Around.FootprintOf(spot.Type);
        var pose = side == BesideSide.Front
            ? Align.InFront(spot.Pose, footprint, walkGap)
            : Align.Beside(spot.Pose, footprint, Align.Way(side == BesideSide.Left ? NudgeDirection.Left : NudgeDirection.Right, cameraForwardX, cameraForwardZ)!.Value);

        var room = NearestRoom(pose, spot.Map);

        if (IsIntoLocked(null, new EditedSpot("", true, spot.Type, spot.Map, room, pose))) return Outcome.Unchanged(Texts.Keys.OnLocked);

        if (Layout.Add(spot.Type, spot.Map, room, pose) is not { } added) return Outcome.Unchanged(Texts.Keys.HomeFull);

        Mode = new ClickMode.Picking();
        Selected = added;

        return Outcome.Changed(Texts.Keys.AddedBeside);
    }

    /// <summary>The next click on a spot lines the selected spot up with it.</summary>
    public Outcome StartAlign()
    {
        if (Current == null) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        Mode = new ClickMode.Aligning();

        return Outcome.Unchanged(Texts.Keys.AlignClickSpot);
    }

    /// <summary>
    /// The selected spot takes the turn of the spot clicked and lines up with it: backs on one line when side by side,
    /// left or right sides when one is in front of the other.
    /// </summary>
    private Outcome AlignTo(string name)
    {
        if (Current is not { } spot)
        {
            Mode = new ClickMode.Picking();

            return Outcome.Unchanged(Texts.Keys.SelectFirst);
        }

        if (name == spot.Name || SpotNamed(name) is not { } reference) return Outcome.Unchanged(Texts.Keys.AlignClickOther);

        Mode = new ClickMode.Picking();

        var pose = Align.AlignTo(spot.Pose, Around.FootprintOf(spot.Type), reference.Pose, Around.FootprintOf(reference.Type));

        return Put(spot, spot with { Pose = pose }, Texts.Keys.Aligned);
    }

    /// <summary>Looks over one floor (map) for problems and selects the spot of the first one.</summary>
    public Outcome Check(int map, double minGap)
    {
        if (!Floors.IsKnown(map)) return Outcome.Unchanged(Texts.Keys.NotAFloor);

        _problems = FloorCheck.Find(this, map, minGap);
        HasChecked = true;
        ProblemIndex = -1;
        Mode = new ClickMode.Picking();

        return _problems.Count == 0 ? Outcome.Unchanged(Texts.Keys.NoProblems) : NextProblem();
    }

    /// <summary>Selects the spot of the next problem the last check found, going round to the first after the last.</summary>
    public Outcome NextProblem()
    {
        if (_problems.Count == 0) return Outcome.Unchanged(HasChecked ? Texts.Keys.NoProblems : Texts.Keys.CheckFirst);

        ProblemIndex = (ProblemIndex + 1) % _problems.Count;
        Mode = new ClickMode.Picking();

        if (SpotNamed(_problems[ProblemIndex].Spot) != null) Selected = _problems[ProblemIndex].Spot;

        return Outcome.Unchanged(Texts.Keys.ProblemShown);
    }

    /// <summary>
    /// What a spot of that type lines up against on that floor at about that height, the spot being moved left out: the
    /// boxes of the spots on its level (doors too, for a spot on the floor), and the walls unless it sits on a table.
    /// </summary>
    public List<Block> BlocksFor(string? moving, int type, int map, double y)
    {
        var blocks = new List<Block>();

        foreach (var other in AllSpots)
        {
            if (other.Name == moving || other.Map != map) continue;

            if (IsLevel(type, y, other)) blocks.Add(new Block(Around.FootprintOf(other.Type).Around(other.Pose), false));
        }

        if (type != SlotTypes.Tabletop)
        {
            foreach (var wall in Around.WallsOf(map)) blocks.Add(new Block(wall, true));
        }

        return blocks;
    }

    public Outcome Nudge(NudgeDirection direction, double cameraForwardX, double cameraForwardZ)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        var (dx, dy, dz) = Core.Nudge.Delta(direction, Step, cameraForwardX, cameraForwardZ);

        return Put(spot, spot with { Pose = spot.Pose.Moved(dx, dy, dz) }, Texts.Keys.Moved);
    }

    /// <summary>Turns the selected spot by the step's angle: clockwise seen from above for a positive direction.</summary>
    public Outcome Turn(int direction)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);

        return Put(spot, spot with { Pose = spot.Pose.Turned(Math.Sign(direction) * Core.Nudge.Turns[Step]) }, Texts.Keys.Turned);
    }

    public Outcome Resize(int type)
    {
        if (Current is not { } spot) return Outcome.Unchanged(Texts.Keys.SelectFirst);
        if (!SlotTypes.IsSize(spot.Type) || !SlotTypes.IsSize(type)) return Outcome.Unchanged(Texts.Keys.OnlySizes);
        if (spot.Type == type) return Outcome.Unchanged(Texts.Keys.Selected);

        return Put(spot, spot with { Type = type }, Texts.Keys.Resized);
    }

    /// <summary>Deletes a new spot, or puts a changed game spot back as the game has it.</summary>
    public Outcome Delete()
    {
        if (Selected is not { } name) return Outcome.Unchanged(Texts.Keys.SelectFirst);
        if (!Layout.Remove(name)) return Outcome.Unchanged(Texts.Keys.NothingToReset);

        if (IsGameSpot(name)) return Outcome.Changed(Texts.Keys.Reset);

        DropSelection();
        DropGoneProblems();

        return Outcome.Changed(Texts.Keys.Deleted);
    }

    public Outcome Undo()
    {
        if (!Layout.Undo()) return Outcome.Unchanged(Texts.Keys.NothingToUndo);

        // An undone add leaves its spot selected by a name that is gone.
        if (Selected != null && SpotNamed(Selected) == null) DropSelection();

        DropGoneProblems();

        return Outcome.Changed(Texts.Keys.Undone);
    }

    /// <summary>Takes the problems of spots that are gone off the list. Next problem goes on from where it was.</summary>
    private void DropGoneProblems()
    {
        for (var i = _problems.Count - 1; i >= 0; i--)
        {
            if (SpotNamed(_problems[i].Spot) != null) continue;

            _problems.RemoveAt(i);

            if (i <= ProblemIndex) ProblemIndex--;
        }
    }

    /// <summary>
    /// Nothing is selected any more, so a move or a line up of that spot ends too. Placing a new spot goes on: it needs
    /// no selected spot.
    /// </summary>
    private void DropSelection()
    {
        Selected = null;

        if (Mode is ClickMode.Aligning or ClickMode.Placing { NewType: null }) Mode = new ClickMode.Picking();
    }

    /// <summary>
    /// Makes the layout a preset's spots, as one undo step. A spot that would sit on a spot that is locked now (the
    /// preset may come from a game where it was open) is left out, as is a changed game spot this home doesn't have.
    /// </summary>
    public Outcome LoadPreset(IReadOnlyList<EditedSpot> spots)
    {
        var known = new Dictionary<string, EditedSpot>();

        foreach (var spot in spots)
        {
            if (spot.IsNew || IsGameSpot(spot.Name)) known[spot.Name] = spot;
        }

        EditedSpot At(string name) => known.TryGetValue(name, out var spot) ? spot : EditedSpot.From(_gameSpots[name]);

        var kept = new List<EditedSpot>();

        foreach (var spot in known.Values)
        {
            if (IsLocked(spot.Name) || !ReachesLocked(spot, At)) kept.Add(spot);
        }

        ReplaceLayout(kept);

        return Outcome.Changed(kept.Count == spots.Count ? Texts.Keys.PresetLoaded : Texts.Keys.PresetLoadedSome);
    }

    /// <summary>Puts every spot of the home back to default and removes the added ones, on every floor. One undo step.</summary>
    public Outcome ResetAll()
    {
        if (Layout.Spots.Count == 0) return Outcome.Unchanged(Texts.Keys.NothingToResetAll);

        ReplaceLayout(Array.Empty<EditedSpot>());

        return Outcome.Changed(Texts.Keys.ResetEverything);
    }

    private void ReplaceLayout(IReadOnlyList<EditedSpot> spots)
    {
        Layout.ReplaceAll(spots);
        Mode = new ClickMode.Picking();
        _problems = new List<Problem>();
        ProblemIndex = -1;
        HasChecked = false;

        if (Selected != null && SpotNamed(Selected) == null) Selected = null;
    }

    /// <summary>Whether the spot reaches into a locked game spot, with every spot where <paramref name="at"/> puts it.</summary>
    private bool ReachesLocked(EditedSpot spot, Func<string, EditedSpot> at)
    {
        foreach (var name in _gameSpots.Keys)
        {
            if (name != spot.Name && _isLocked(name) && IsInto(spot, at(name))) return true;
        }

        return false;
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
    /// A new spot copies the turn of the nearest spot of its type on that floor, so it faces the way its neighbors do; a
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
