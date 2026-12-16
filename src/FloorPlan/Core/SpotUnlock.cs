using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>A talent level as the game's Config_Talent table has it. An empty PlayerSelectIds means every character.</summary>
public sealed record TalentRow(int TalentId, int Level, int BuffId, int Cost, int ConditionSetId, string NameKey, IReadOnlyCollection<int> PlayerSelectIds);

/// <summary>A buff as the game's Config_Buff table has it: the tags it gives while it lasts.</summary>
public sealed record BuffRow(int Id, IReadOnlyCollection<string> EventTags);

/// <summary>
/// Many of a home's extra furniture spots are opened by talents ("Expansion: 2F Medium Spot"): the talent's buff gives the
/// tag the spot's MapSlot row names as its UnlockTag. Since game version 1.2 the talent screen hides these talents
/// (Config_Talent Available 0), but learning one still gives its tag, and the game also sells spots for Survival Points.
/// </summary>
public static class SpotTalents
{
    /// <summary>The talent level whose buff gives that tag, for the character being played, or null when none does.</summary>
    public static TalentRow? For(string? tag, IEnumerable<BuffRow> buffs, IEnumerable<TalentRow> talents, int playerSelectId)
    {
        if (string.IsNullOrEmpty(tag)) return null;

        var givers = new HashSet<int>(buffs.Where(buff => buff.EventTags.Contains(tag)).Select(buff => buff.Id));

        return talents
            .Where(talent => givers.Contains(talent.BuffId))
            .Where(talent => talent.PlayerSelectIds.Count == 0 || talent.PlayerSelectIds.Contains(playerSelectId))
            .OrderBy(talent => talent.Level)
            .FirstOrDefault();
    }
}

/// <summary>What the game says about a locked spot's talent: its name, price, whether it is owned and can be learned now.</summary>
public sealed record LockFacts(string TalentName, int Cost, bool IsOwned, bool ArePrerequisitesMet, int Points)
{
    /// <summary>
    /// The facts from the player's level of the talent and the level the spot needs. The game learns one level at a time,
    /// so a level more than one above the player's needs the ones between learned first, whatever its conditions say.
    /// </summary>
    public static LockFacts Of(string talentName, int cost, int currentLevel, int neededLevel, bool areConditionsMet, int points) =>
        new(talentName, cost, currentLevel >= neededLevel, areConditionsMet && currentLevel >= neededLevel - 1, points);
}

/// <summary>Where a spot stands on being unlocked, as the editor panel shows it.</summary>
public abstract record LockState
{
    private LockState()
    {
    }

    public sealed record Open : LockState;

    /// <summary>No talent opens it: it opens with that part of the home.</summary>
    public sealed record NotForSale : LockState;

    /// <summary>Buying in the editor is turned off; the panel names the talent that opens it.</summary>
    public sealed record ShownOnly(string Talent, int Cost) : LockState;

    public sealed record Buyable(string Talent, int Cost) : LockState;

    public sealed record TooFewPoints(string Talent, int Cost, int Points) : LockState;

    /// <summary>The talent needs other talents learned first, as its ConditionSet says.</summary>
    public sealed record NeedsOtherTalents(string Talent, int Cost) : LockState;

    /// <summary>The talent is owned and still the spot is locked.</summary>
    public sealed record OwnedStillLocked(string Talent) : LockState;
}

public static class SpotUnlock
{
    /// <summary>A locked spot's state from its talent's facts (null when no talent opens it) and the BuyInEditor setting.</summary>
    public static LockState Decide(bool isLocked, LockFacts? facts, bool isBuyingOn)
    {
        if (!isLocked) return new LockState.Open();
        if (facts is not { } talent) return new LockState.NotForSale();
        if (talent.IsOwned) return new LockState.OwnedStillLocked(talent.TalentName);
        if (!isBuyingOn) return new LockState.ShownOnly(talent.TalentName, talent.Cost);
        if (!talent.ArePrerequisitesMet) return new LockState.NeedsOtherTalents(talent.TalentName, talent.Cost);
        if (talent.Points < talent.Cost) return new LockState.TooFewPoints(talent.TalentName, talent.Cost, talent.Points);

        return new LockState.Buyable(talent.TalentName, talent.Cost);
    }
}
