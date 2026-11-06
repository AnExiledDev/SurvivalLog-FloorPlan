using System;
using System.Collections.Generic;
using System.Linq;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using GameCore.Scripts;
using HarmonyLib;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The AllFree setting, and the Layout screen showing a spot's box once it opens. AreaUnlockConstants.IsSlotUnlocked
/// is what installs and moves ask; with AllFree on it says yes for every furniture spot. MapNodeSearch.ShowBuildingPos
/// switches off the box of every spot that is not open (see game/placement.md); after it, the box of each furniture
/// spot that is open now is switched back on and handed to the game's floor filter, the way ShowBuildingPos does for
/// its own. That runs again when AllFree changes or a spot is bought, and a box switched on this way that is locked
/// again is switched off. Static because Harmony patches have nowhere else to look. Fails soft, reported once.
/// </summary>
internal static class UnlockPatches
{
    private const string CubeName = "BuildingPos_Cube";
    private const string BaseState = "State01";

    private static readonly HashSet<string> Revealed = new();
    private static readonly HashSet<string> Reported = new();
    private static Action<string> _log = _ => { };
    private static MapNodeSearch? _search;

    public static bool IsAllFree { get; private set; }

    public static void Apply(Harmony harmony, Action<string> log)
    {
        _log = log;
        Patch(harmony, AccessTools.Method(typeof(AreaUnlockConstants), nameof(AreaUnlockConstants.IsSlotUnlocked)), nameof(AfterIsSlotUnlocked), "AreaUnlockConstants.IsSlotUnlocked, AllFree will not open locked spots");
        Patch(harmony, AccessTools.Method(typeof(MapNodeSearch), nameof(MapNodeSearch.ShowBuildingPos)), nameof(AfterShowBuildingPos), "MapNodeSearch.ShowBuildingPos, opened spots will show only after the game is loaded again");
    }

    /// <summary>Called on the main thread at start and after each change of the AllFree setting.</summary>
    public static void UseAllFree(bool isAllFree)
    {
        IsAllFree = isAllFree;
        Refresh();
    }

    /// <summary>Shows the boxes of spots that opened and hides those that locked again, on the Layout screen last shown.</summary>
    public static void Refresh()
    {
        try
        {
            if (_search != null && _search.Pointer != IntPtr.Zero) Sync(_search);
        }
        catch (Exception ex)
        {
            ReportOnce("showing opened spots", ex);
        }
    }

    private static void Patch(Harmony harmony, System.Reflection.MethodBase? target, string postfix, string failure)
    {
        try
        {
            if (target == null) throw new MissingMethodException(failure);

            harmony.Patch(target, postfix: new HarmonyMethod(typeof(UnlockPatches), postfix));
        }
        catch (Exception ex)
        {
            _log(HookFailure.Prefix + " " + failure + ": " + ex.Message);
        }
    }

    private static void AfterIsSlotUnlocked(string slotName, ref bool __result)
    {
        if (__result || !IsAllFree) return;

        try
        {
            if (GameSingleton.Existing<ConfigManager>() is { } config && IsFurnitureSpot(config, slotName)) __result = true;
        }
        catch (Exception ex)
        {
            ReportOnce("opening a spot for AllFree", ex);
        }
    }

    private static void AfterShowBuildingPos(MapNodeSearch __instance)
    {
        try
        {
            // The game just switched every box off or on from scratch, so nothing is still switched on by Floor Plan.
            Revealed.Clear();
            _search = __instance;
            Sync(__instance);
        }
        catch (Exception ex)
        {
            ReportOnce("showing opened spots", ex);
        }
    }

    private static void Sync(MapNodeSearch search)
    {
        if (GameSingleton.Existing<ConfigManager>() is not { } config || GameHome.SpotRoot() is not { } root || search._buildingPosShowStates is not { } states) return;

        var isChanged = Hide(root, states);

        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            var name = child.name;

            if (child.gameObject.activeSelf || states.ContainsKey(name) || !IsShowable(config, name)) continue;
            if (child.Find(CubeName) is not { } cube || cube.GetComponent<ShowState>() is not { } state) continue;

            child.gameObject.SetActive(true);
            MapNodeSearch.ApplyWallSlotCubePose(name, cube);
            states[name] = state;
            search.SetSlotState(name, state, BaseState, "FloorPlan");
            Revealed.Add(name);
            isChanged = true;
        }

        if (!isChanged) return;

        // The game's own filters decide which of the shown boxes the floor in view and a waiting package keep.
        if (search._pendingFilterSlotType > 0) search.FilterBuildingPosSlots(search._pendingFilterSlotType);
        else if (search._pendingFilterFloorId > 0) search.OnSwitchFloor(search._pendingFilterFloorId);
    }

    /// <summary>Switches off the boxes Floor Plan switched on whose spots are locked again.</summary>
    private static bool Hide(Transform root, Il2CppSystem.Collections.Generic.Dictionary<string, ShowState> states)
    {
        var isChanged = false;

        foreach (var name in Revealed.ToList())
        {
            if (AreaUnlockConstants.IsSlotUnlocked(name)) continue;

            if (root.Find(name) is { } box) box.gameObject.SetActive(false);

            states.Remove(name);
            Revealed.Remove(name);
            isChanged = true;
        }

        return isChanged;
    }

    /// <summary>A furniture spot the game hid that is open now: open in its table, its floor built, and unlocked.</summary>
    private static bool IsShowable(ConfigManager config, string name) =>
        IsFurnitureSpot(config, name)
        && config.IsMapSlotOpenByName(name)
        && !config.IsTrapSlotByName(name)
        && IsFloorOpen(config, name)
        && AreaUnlockConstants.IsSlotUnlocked(name);

    private static bool IsFurnitureSpot(ConfigManager config, string name) =>
        !name.Contains('/') && config._mapSlotByName is { } slots && slots.TryGetValue(name, out var slot) && slot != null && SlotTypes.IsEditable(slot.Type);

    /// <summary>A basement or upstairs that must be built first has its own tag (TAG_FLOOR_B1_UNLOCKED and the like).</summary>
    private static bool IsFloorOpen(ConfigManager config, string name)
    {
        if (config._mapSlotByName is not { } slots || !slots.TryGetValue(name, out var slot) || slot == null) return false;

        var tag = config.Get_Config_MapPoint(slot.MapID)?._UnlockTag_k__BackingField;

        return string.IsNullOrEmpty(tag) || GameSingleton.Existing<BattleLogicWorld>()?._TagManager?.HasTag(tag) == true;
    }

    private static void ReportOnce(string what, Exception ex)
    {
        if (Reported.Add(what)) _log($"{what} failed (reported once): {ex}");
    }
}
