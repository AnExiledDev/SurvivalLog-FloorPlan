using System;
using System.Collections.Generic;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>A spot's row in the game's MapSlot table, as far as Floor Plan reads or writes it.</summary>
public sealed record SlotRow(int Id, string Name, int Type, int Map, int Room);

/// <summary>What the game's spot table needs for the layouts: rows to add for new spots, and rows of its own to change.</summary>
public sealed record RowPlan(IReadOnlyList<SlotRow> Added, IReadOnlyList<SlotRow> Changed);

/// <summary>
/// Turns the layouts of all the homes into rows of the game's MapSlot table. Every home's spots sit in that one
/// table, so the new spots of all layouts are in at once whichever home is loaded. A new spot's row id is fixed by its home and number,
/// so it is the same every game start, well above the game's ids (the highest is 305288).
/// </summary>
public static class LiveRows
{
    public const int FirstId = 9_000_000;

    private const int PerHome = FloorLayout.MaxNumber + 1;

    /// <summary>
    /// The rows for the layouts. A changed spot keeps its type unless it moves between sizes; a changed spot the game
    /// no longer has, a new spot with a name or type Floor Plan did not give it, is left out. So is a changed spot of a
    /// home that may not change the game's rows while <paramref name="loaded"/> is the home in use.
    /// </summary>
    public static RowPlan Plan(IEnumerable<FloorLayout> layouts, Func<string, SlotRow?> original, Home? loaded = null)
    {
        var added = new List<SlotRow>();
        var indexOf = new Dictionary<int, int>();
        var changed = new List<SlotRow>();

        foreach (var layout in layouts)
        {
            foreach (var spot in layout.Spots)
            {
                if (spot.IsNew)
                {
                    if (!SlotTypes.IsEditable(spot.Type) || IdOf(spot.Name) is not { } id) continue;

                    var made = new SlotRow(id, spot.Name, spot.Type, spot.Map, spot.Room);

                    // A spot brought over from another layout is in both, under one id. The loaded home's own copy counts.
                    if (indexOf.TryAdd(id, added.Count)) added.Add(made);
                    else if (layout.Home == loaded) added[indexOf[id]] = made;

                    continue;
                }

                if (!Homes.MayChangeRows(layout.Home, loaded)) continue;
                if (original(spot.Name) is not { } row || !SlotTypes.IsEditable(row.Type)) continue;

                var type = SlotTypes.IsSize(row.Type) && SlotTypes.IsSize(spot.Type) ? spot.Type : row.Type;

                changed.Add(row with { Type = type, Map = spot.Map, Room = spot.Room });
            }
        }

        return new RowPlan(added, changed);
    }

    /// <summary>The row id of a new spot named FloorPlan_(home key)_(number), or null for any other name.</summary>
    public static int? IdOf(Home home, string name)
    {
        var prefix = FloorLayout.NewNamePrefix + home.Key + "_";

        if (!name.StartsWith(prefix, StringComparison.Ordinal)) return null;
        if (!int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)) return null;
        if (number < 1 || number >= PerHome) return null;

        return FirstId + home.RowBlock * PerHome + number;
    }

    /// <summary>The row id of a new spot of any home, or null for any other name.</summary>
    public static int? IdOf(string name)
    {
        foreach (var home in Homes.All)
        {
            if (IdOf(home, name) is { } id) return id;
        }

        return null;
    }

    /// <summary>
    /// The added spots a save's furniture stands on that are in another home's layout and not in the loaded one. Up to
    /// 0.8.5 the layout went by the character, so spots added in a home they moved into are in their own home's layout.
    /// </summary>
    public static List<EditedSpot> Strays(IEnumerable<string?> savedSpots, FloorLayout loaded, IEnumerable<FloorLayout> layouts)
    {
        var strays = new List<EditedSpot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in savedSpots)
        {
            if (name == null || !IsElsewhere(name, loaded) || !seen.Add(name)) continue;

            foreach (var layout in layouts)
            {
                if (layout.Find(name) is not { IsNew: true } spot) continue;

                strays.Add(spot);

                break;
            }
        }

        return strays;
    }

    /// <summary>
    /// Whether a new spot's name is one the loaded home's layout doesn't have: another home's spot, whose row is in the
    /// table but which has no place here. <see cref="Strays"/> brings over the ones a save's furniture stands on.
    /// </summary>
    public static bool IsElsewhere(string name, FloorLayout? loaded) => loaded != null && IsOurs(name) && loaded.Find(name) == null;

    /// <summary>Whether a spot name is one Floor Plan made.</summary>
    public static bool IsOurs(string name) => name.StartsWith(FloorLayout.NewNamePrefix, StringComparison.Ordinal);

    /// <summary>
    /// Package Bank opens spots by this name where a piece of house furniture stood, and adds and removes them itself, so
    /// Floor Plan leaves them alone: it does not list, move or copy them.
    /// </summary>
    public const string PackageBankPrefix = "PackageBank_Fixture_";

    /// <summary>
    /// Whether a spot is one the game made, the kind the editor shows and a layout may change. A one-piece spot
    /// (FloorPlanPiece_) is Floor Plan's too, though its name does not start with FloorPlan_.
    /// </summary>
    public static bool IsGameSpot(string name) =>
        !IsOurs(name)
        && !name.StartsWith(FreeSpotName.Marker, StringComparison.Ordinal)
        && !IsPackageBanks(name);

    /// <summary>Whether Package Bank made the spot.</summary>
    public static bool IsPackageBanks(string name) => name.StartsWith(PackageBankPrefix, StringComparison.Ordinal);
}
