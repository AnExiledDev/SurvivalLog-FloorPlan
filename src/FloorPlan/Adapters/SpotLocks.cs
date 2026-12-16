using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace FloorPlan.Adapters;

/// <summary>
/// Which of the home's spots are still locked, the talent that opens each, and buying that talent the way the game's
/// talent screen did (FaithManager.OnTalentUpgradeRequest: one level up, paid in Planning Points at the row's
/// LvUpCost, its prerequisites checked first). Every read fails soft and is reported once.
/// </summary>
internal sealed class SpotLocks
{
    private readonly Func<int> _playerSelectId;
    private readonly Action<string> _log;
    private readonly HashSet<string> _reported = new();

    // The talent rows and buff rows, read once per table.
    private IntPtr _talentTable;
    private IntPtr _buffTable;
    private List<TalentRow> _talents = new();
    private List<BuffRow> _buffs = new();

    public SpotLocks(Func<int> playerSelectId, Action<string> log)
    {
        _playerSelectId = playerSelectId;
        _log = log;
    }

    /// <summary>Whether the game would refuse furniture on the spot because it is not unlocked (false when it can't tell).</summary>
    public bool IsLocked(string name)
    {
        try
        {
            return !AreaUnlockConstants.IsSlotUnlocked(name);
        }
        catch (Exception ex)
        {
            ReportOnce("lock check", ex);

            return false;
        }
    }

    /// <summary>Where the spot stands on being unlocked, for the editor panel.</summary>
    public LockState StateOf(string name, bool isBuyingOn)
    {
        if (!IsLocked(name)) return new LockState.Open();

        try
        {
            return SpotUnlock.Decide(true, Facts(name), isBuyingOn);
        }
        catch (Exception ex)
        {
            ReportOnce("reading a locked spot's talent", ex);

            return new LockState.NotForSale();
        }
    }

    /// <summary>Learns the talent that opens the spot, the same call the talent screen makes. Returns the note the panel shows.</summary>
    public string Buy(string name)
    {
        try
        {
            if (StateOf(name, true) is not LockState.Buyable || TalentFor(name) is not { } talent) return Texts.Keys.NotBuyable;
            if (GameSingleton.Existing<BattleLogicWorld>() is not { _FaithManager: { } faith } world) return Texts.Keys.BuyFailed;

            faith.OnTalentUpgradeRequest(talent.TalentId, talent.Level, talent.Cost);

            if (CurrentLevel(world, talent.TalentId) < talent.Level)
            {
                _log($"buying talent {talent.TalentId} level {talent.Level} for spot {name} was refused by the game");

                return Texts.Keys.BuyFailed;
            }

            _log($"bought talent {talent.TalentId} level {talent.Level} for {talent.Cost} Planning Points to open spot {name}");

            if (!IsLocked(name)) return Texts.Keys.Bought;

            _log($"spot {name} is still locked after its talent {talent.TalentId} was learned");

            return Texts.Keys.BoughtStillLocked;
        }
        catch (Exception ex)
        {
            ReportOnce("buying a spot", ex);

            return Texts.Keys.BuyFailed;
        }
    }

    private LockFacts? Facts(string name)
    {
        if (TalentFor(name) is not { } talent) return null;

        var world = GameSingleton.Existing<BattleLogicWorld>();
        var points = world?._FaithManager?.GetFaithPoint() ?? 0;
        var prerequisitesMet = talent.ConditionSetId <= 0 || world?._ConditionSetManager?.CheckConditionSet(talent.ConditionSetId, 0, false) == true;
        var title = ConstantTextTools.GetLocalText(talent.NameKey);

        return LockFacts.Of(string.IsNullOrEmpty(title) ? talent.NameKey : title, talent.Cost, CurrentLevel(world, talent.TalentId), talent.Level, prerequisitesMet, points);
    }

    /// <summary>
    /// The talent level that gives the tag the spot's own row asks for, or null when its lock is not a talent. Its cost is
    /// read from the live row, so a price another mod changed is the price charged.
    /// </summary>
    private TalentRow? TalentFor(string name)
    {
        if (GameSingleton.Existing<ConfigManager>() is not { } config) return null;

        ReadTables(config);

        if (SpotTalents.For(config.GetMapSlotUnlockTagByName(name), _buffs, _talents, _playerSelectId()) is not { } talent) return null;

        var live = config.GetTalentConfig(talent.TalentId, talent.Level);

        return live == null ? talent : talent with { Cost = live._LvUpCost_k__BackingField, ConditionSetId = live._ConditionSetId_k__BackingField };
    }

    private static int CurrentLevel(BattleLogicWorld? world, int talentId)
    {
        var role = world?._AgentManager?.GetLeadingRole();
        var talents = role == null ? null : AgentTools.GetAgentComponent<TalentComponent>(role);

        return talents?.GetCurrentLv(talentId) ?? 0;
    }

    private void ReadTables(ConfigManager config)
    {
        var talentTable = config._Config_Talent_Dict;
        var buffTable = config._Config_Buff_Dict;

        if (talentTable == null || buffTable == null) return;
        if (talentTable.Pointer == _talentTable && buffTable.Pointer == _buffTable) return;

        _talents = new List<TalentRow>();
        _buffs = new List<BuffRow>();

        foreach (var pair in talentTable)
        {
            var row = pair.Value;

            if (row == null) continue;

            var players = new List<int>();

            if (row._PlayerSelectId_k__BackingField is { } ids)
            {
                foreach (var id in ids) players.Add(id);
            }

            _talents.Add(new TalentRow(row._TalentID_k__BackingField, row._Lv_k__BackingField, row._BuffID_k__BackingField, row._LvUpCost_k__BackingField, row._ConditionSetId_k__BackingField, row._Name_k__BackingField ?? "", players));
        }

        foreach (var pair in buffTable)
        {
            var row = pair.Value;
            var tags = new List<string>();

            if (row?._EventTag_k__BackingField is not { } eventTags || eventTags.Count == 0) continue;

            foreach (var tag in eventTags) tags.Add(tag);

            _buffs.Add(new BuffRow(row._ID_k__BackingField, tags));
        }

        _talentTable = talentTable.Pointer;
        _buffTable = buffTable.Pointer;
        _log($"talent table read: {_talents.Count} talent levels, {_buffs.Count} buffs that give tags");
    }

    private void ReportOnce(string what, Exception ex)
    {
        if (_reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
