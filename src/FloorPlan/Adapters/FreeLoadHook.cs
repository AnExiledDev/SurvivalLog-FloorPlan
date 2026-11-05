using System;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using HarmonyLib;
using UnityEngine;
using Il2CppAgentSaves = Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.AgentSave>;

namespace FloorPlan.Adapters;

/// <summary>
/// Gives every free spot a save names its row before the save's furniture is built. The game keeps only a spot's name
/// with a piece of furniture (AgentSave.SlotPosPoint) and reads its type from the row when it loads it, so the rows
/// must be there first: the prefix runs where the game gathers a chapter's saves, before any of them is created (the
/// same hook Wind Power uses; no relative jump or call in its first 14 bytes). Static because a Harmony prefix has
/// nowhere else to write.
/// </summary>
internal static class FreeLoadHook
{
    private static FreeSpots? _free;
    private static Action _adopted = () => { };
    private static Action<string> _log = _ => { };
    private static bool _hasFailed;

    /// <summary>When a chapter's saves were last read (unscaled seconds): free spots are not taken out for a while after, as its furniture is still being built.</summary>
    public static double LastLoadAt { get; private set; } = double.MinValue;

    public static void Apply(Harmony harmony, FreeSpots free, Action adopted, Action<string> log)
    {
        _free = free;
        _adopted = adopted;
        _log = log;

        try
        {
            harmony.Patch(AccessTools.Method(typeof(AgentManager), "DeduplicateAgentSavesForLoad"), prefix: new HarmonyMethod(typeof(FreeLoadHook), nameof(Adopt)));
            log("listening for saves with free spots");
        }
        catch (Exception ex)
        {
            log(HookFailure.Prefix + " AgentManager.DeduplicateAgentSavesForLoad, furniture placed freely loads off its spot: " + ex.Message);
        }
    }

    private static void Adopt(Il2CppAgentSaves __0)
    {
        try
        {
            var now = Time.unscaledTime;

            LastLoadAt = now;

            if (__0 == null || _free == null) return;

            var count = 0;

            for (var i = 0; i < __0.Count; i++)
            {
                var slot = __0[i]?.SlotPosPoint;

                if (string.IsNullOrEmpty(slot)) continue;

                if (_free.Adopt(FreeSpotName.Root(slot), now)) count++;
            }

            if (count == 0) return;

            _log($"save names {count} free spot(s) not made this session: rows added before it loads");
            _adopted();
        }
        catch (Exception ex)
        {
            if (_hasFailed) return;

            _hasFailed = true;
            _log("reading the free spots of a save failed (reported once): " + ex);
        }
    }
}
