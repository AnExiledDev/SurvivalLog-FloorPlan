using ExiledToolkit.Kit;

namespace FloorPlan.Core;

/// <summary>
/// Each character who lives in a house has their own home scene, and so their own spots and their own Floor Plan
/// layout. The lighthouse is a home of its own, whoever lives there. The game names the home by an id
/// (ChallengeHomeRules.GetCurrentHomeId): the character's PlayerSelect id, or 101 for the lighthouse. The cat (id 5) has
/// no furniture spots, so it has no home here.
/// </summary>
public sealed record Home(int Id, string Key, Phrase Label)
{
    /// <summary>Which thousand of row ids the home's new spots use (see <see cref="LiveRows"/>).</summary>
    public int RowBlock { get; init; } = Id;

    public string Name(bool isChinese) => Label.Pick(isChinese);

    /// <summary>The English name, for the log.</summary>
    public string English => Label.En;

    /// <summary>The layout file's name in the mod's config folder.</summary>
    public string FileName => Key + ".json";
}

public static class Homes
{
    public static readonly Home WageSlave = new(1, "wage-slave", HomeTexts.WageSlave);
    public static readonly Home Student = new(2, "student", HomeTexts.Student);
    public static readonly Home WarehouseManager = new(3, "warehouse-manager", HomeTexts.WarehouseManager);
    public static readonly Home Veteran = new(4, "veteran", HomeTexts.Veteran);

    /// <summary>
    /// Its id as a block would land among the one-piece spots' ids (<see cref="FreeRows.FirstId"/>), so it has block 10.
    /// </summary>
    public static readonly Home Lighthouse = new(101, "lighthouse", HomeTexts.Lighthouse) { RowBlock = 10 };

    public static readonly Home[] All = { WageSlave, Student, WarehouseManager, Veteran, Lighthouse };

    /// <summary>
    /// Whether a layout's changes to the game's spots belong in the spot table while the given home is loaded: only that
    /// home's own. Up to 0.8.5 the layout went by the character, so a layout can hold changes to another home's spots, and
    /// the lighthouse has spots with the same names as spots in the Wage Slave's home. Each name has one row. With no home
    /// known yet, every layout but the lighthouse's goes in.
    /// </summary>
    public static bool MayChangeRows(Home layoutHome, Home? loaded) => loaded == null ? layoutHome != Lighthouse : layoutHome == loaded;

    /// <summary>The home of that id, or null for one with no home here (the cat, or a character added later).</summary>
    public static Home? Find(int homeId)
    {
        foreach (var home in All)
        {
            if (home.Id == homeId) return home;
        }

        return null;
    }
}
