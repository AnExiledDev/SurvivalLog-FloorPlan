using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>The Layout screen's list of the boxes it shows, and the filters that go over every box in it.</summary>
public interface IShownBoxes
{
    /// <summary>Takes a box off the list. Does nothing for a name that isn't on it.</summary>
    void Leave(string name);

    /// <summary>Puts a box on the list. Does nothing while the screen is closed.</summary>
    void Join(string name);

    /// <summary>Shows and hides the boxes on the list by the floor in view and the package being placed. Does nothing while the screen is closed.</summary>
    void Filter();
}

/// <summary>
/// Keeps the Layout screen's list right while the boxes of new spots are made and destroyed. The game calls into every
/// box on the list when the player changes floor or places a package. A destroyed box still on it stops the game partway,
/// and every box after that one stays as it was.
/// </summary>
public sealed class LayoutBoxes
{
    private readonly IShownBoxes _shown;
    private readonly HashSet<string> _made = new();

    public LayoutBoxes(IShownBoxes shown)
    {
        _shown = shown;
    }

    /// <summary>Call before the boxes made so far are destroyed.</summary>
    public void LeaveAll()
    {
        foreach (var name in _made) _shown.Leave(name);

        _made.Clear();
    }

    /// <summary>
    /// Call once the boxes are made and every spot is in place, also when no box was made: a spot the player moved to
    /// another floor has to show there. The filters run after the last box, so they see them all.
    /// </summary>
    public void JoinAll(IReadOnlyCollection<string> names)
    {
        // All of them first: if joining fails partway, the rest still have to leave the list before they are destroyed.
        _made.UnionWith(names);

        foreach (var name in names) _shown.Join(name);

        _shown.Filter();
    }
}
