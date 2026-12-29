using System;
using System.Collections.Generic;
using System.Linq;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using GameCore.Scripts;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The AllFree setting, and the Layout screen showing a spot's box once it opens. AreaUnlockConstants.IsSlotUnlocked
/// is what installs and moves ask; with AllFree on it says yes for every furniture spot in a part of the home that is
/// built. Spots sold for Survival Points
/// also ask ConfigManager.GetFurnitureSlotLockState, and with AllFree on that says they are bought. MapNodeSearch.ShowBuildingPos
/// switches off the box of every spot that is not open; after it, the box of each furniture
/// spot that is open now is switched back on and handed to the game's floor filter, the way ShowBuildingPos does for
/// its own. That runs again when AllFree changes or a spot is bought, and a box switched on this way that is locked
/// again is switched off. Static because Harmony patches have nowhere else to look. Fails soft, reported once.
/// </summary>
internal static class UnlockPatches
{
    private const string CubeName = "BuildingPos_Cube";

    private static readonly HashSet<string> Revealed = new();
    private static PatchKit? _hooks;
    private static MapNodeSearch? _search;

    public static bool IsAllFree { get; private set; }

    /// <summary>Called when the Layout screen has just opened, or was drawn again.</summary>
    public static Action? Shown { get; set; }

    public static void Apply(PatchKit hooks)
    {
        _hooks = hooks;
        hooks.Patch(typeof(UnlockPatches), typeof(AreaUnlockConstants), nameof(AreaUnlockConstants.IsSlotUnlocked), postfix: nameof(AfterIsSlotUnlocked),
            consequence: "AllFree will not open locked spots");
        hooks.Patch(typeof(UnlockPatches), typeof(ConfigManager), nameof(ConfigManager.GetFurnitureSlotLockState), postfix: nameof(AfterGetFurnitureSlotLockState),
            consequence: "AllFree will not open spots sold for Survival Points");
        hooks.Patch(typeof(UnlockPatches), typeof(MapNodeSearch), nameof(MapNodeSearch.ShowBuildingPos), postfix: nameof(AfterShowBuildingPos),
            consequence: "opened spots will show only after the game is loaded again");
    }

    /// <summary>Called on the main thread at start and after each change of the AllFree setting.</summary>
    public static void UseAllFree(bool isAllFree)
    {
        var isChanged = IsAllFree != isAllFree;

        IsAllFree = isAllFree;

        if (!Redraw(isChanged)) Refresh();
    }

    /// <summary>
    /// Draws the open Layout screen again the way the game does after a spot is bought with Survival Points
    /// (MapNodeSearch.OnFurnitureSlotUnlockSync): ShowBuildingPos sets every box and price tag again, and its postfix
    /// runs Sync, then RepaintFurnitureSlots applies the current filter. False when nothing was drawn.
    /// </summary>
    private static bool Redraw(bool isChanged)
    {
        try
        {
            if (_search is not { } search || search.Pointer == IntPtr.Zero) return false;
            if (!SpotSale.NeedsRedraw(isChanged, search._buildingPosShowStates?.Count ?? 0)) return false;

            search.ShowBuildingPos();
            search.RepaintFurnitureSlots();
            return true;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("drawing the Layout screen again", ex);
            return false;
        }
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
            _hooks?.Fail("showing opened spots", ex);
        }
    }

    private static void AfterIsSlotUnlocked(string slotName, ref bool __result)
    {
        if (__result || !IsAllFree) return;

        try
        {
            if (GameSingleton.Existing<ConfigManager>() is { } config && IsFreeSpot(config, slotName)) __result = true;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("opening a spot for AllFree", ex);
        }
    }

    private static void AfterGetFurnitureSlotLockState(ConfigManager __instance, string slotName, ref FurnitureSlotLockState __result)
    {
        if (!IsAllFree) return;

        try
        {
            __result = (FurnitureSlotLockState)SpotSale.WithAllFree((int)__result, IsAllFree, IsFreeSpot(__instance, slotName));
        }
        catch (Exception ex)
        {
            _hooks?.Fail("opening a spot for sale for AllFree", ex);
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
            Shown?.Invoke();
        }
        catch (Exception ex)
        {
            _hooks?.Fail("showing opened spots", ex);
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
            LayoutScreen.Show(search, states, name, cube, state);
            Revealed.Add(name);
            isChanged = true;
        }

        if (isChanged) LayoutScreen.Filter(search);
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

    /// <summary>Whether the game shows this new spot's box when the Layout screen opens: its floor and its part of the home are built.</summary>
    public static bool IsBuilt(string name) =>
        GameSingleton.Existing<ConfigManager>() is { } config
        && config.IsMapSlotOpenByName(name)
        && IsFloorOpen(config, name)
        && AreaUnlockConstants.IsSlotUnlocked(name);

    private static bool IsFurnitureSpot(ConfigManager config, string name) =>
        !name.Contains('/') && LiveRows.IsGameSpot(name) && config._mapSlotByName is { } slots && slots.TryGetValue(name, out var slot) && slot != null && SlotTypes.IsEditable(slot.Type);

    /// <summary>A furniture spot AllFree opens: its floor and the part of the home it stands in are built.</summary>
    private static bool IsFreeSpot(ConfigManager config, string name) =>
        IsFurnitureSpot(config, name) && IsFloorOpen(config, name) && IsAreaOpen(config, name);

    /// <summary>
    /// The two tags the game checks for the spot, with the one it is bought with given away. The yards and the warehouse
    /// expansion have their own area tag (WK_YardOpen and the like), so their spots stay shut until they are built.
    /// </summary>
    private static bool IsAreaOpen(ConfigManager config, string name)
    {
        if (GameSingleton.Existing<BattleLogicWorld>()?._TagManager is not { } tags) return false;

        var needed = config.GetSlotAreaUnlockTags(name);

        return FreeSpots.Opens(needed.Item1 ?? "", needed.Item2 ?? "", tags.HasTag, AreaUnlockConstants.IsFurnitureSlotTag);
    }

    /// <summary>A basement or upstairs that must be built first has its own tag (TAG_FLOOR_B1_UNLOCKED and the like).</summary>
    private static bool IsFloorOpen(ConfigManager config, string name)
    {
        if (config._mapSlotByName is not { } slots || !slots.TryGetValue(name, out var slot) || slot == null) return false;

        var tag = config.Get_Config_MapPoint(slot.MapID)?._UnlockTag_k__BackingField;

        return string.IsNullOrEmpty(tag) || GameSingleton.Existing<BattleLogicWorld>()?._TagManager?.HasTag(tag) == true;
    }
}
