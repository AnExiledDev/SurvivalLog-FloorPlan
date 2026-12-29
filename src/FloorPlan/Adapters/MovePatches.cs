using System;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using GameCore.HotUpdate.Battle.Show;
using GameCore.HotUpdate.ReduxUI;
using RowButtons = Il2CppSystem.Collections.Generic.List<int>;

namespace FloorPlan.Adapters;

/// <summary>
/// The AnySpot, lights and MoveFixtures settings, at home only. InstallPlanManager asks two methods whether a piece matches a
/// spot, one for moves and one for packages, and ConfigManager whether its room is right; their answers are loosened
/// here. Furniture with a Move button but no spot type is let onto any spot without a setting, since the game has none
/// it could go on. A piece without a Move button gets one while the game builds its menu and while it handles the
/// click: both read the button from the furniture's config row, so the row has it only during those two calls. Lights
/// get it by default, every other fixture only with MoveFixtures. A spot made for one piece takes only the pieces that may
/// go on its surface (see <see cref="MoveRules.MayPlaceFree"/>), whatever the game says. Static because Harmony patches
/// have nowhere else to look. Fails soft, reported once.
/// </summary>
internal static class MovePatches
{
    private static PatchKit? _hooks;

    public static bool IsAnySpot { get; private set; }

    public static bool IsMovingFixtures { get; private set; }

    public static bool IsMovingLights { get; private set; } = true;

    public static void Apply(PatchKit hooks)
    {
        _hooks = hooks;
        hooks.Patch(typeof(MovePatches), typeof(InstallPlanManager), nameof(InstallPlanManager.IsSlotTypeMatchedForMove), postfix: nameof(AfterMatchedForMove),
            consequence: "furniture moves only to spots made for it");
        hooks.Patch(typeof(MovePatches), typeof(InstallPlanManager), nameof(InstallPlanManager.IsSlotTypeMatched), postfix: nameof(AfterMatched),
            consequence: "packages can be placed only on spots made for them");
        hooks.Patch(typeof(MovePatches), typeof(ConfigManager), nameof(ConfigManager.IsFurnitureRoomAllowed), postfix: nameof(AfterRoomAllowed),
            consequence: "AnySpot will not allow other rooms");
        hooks.Patch(typeof(MovePatches), typeof(MapNodeSearch), nameof(MapNodeSearch.FilterBuildingPosSlots), prefix: nameof(BeforeFilter),
            consequence: "AnySpot will not show every spot while you place furniture");
        hooks.Patch(typeof(MovePatches), typeof(Furniture), nameof(Furniture.BuildPlanModeBtnDataList), prefix: nameof(BeforeMenu), finalizer: nameof(AfterMenu),
            consequence: "MoveFixtures will not add the Move button");
        hooks.Patch(typeof(MovePatches), typeof(Reducer_Web_SelectMenu), nameof(Reducer_Web_SelectMenu.HandleBtnClick), prefix: nameof(BeforeClick), finalizer: nameof(AfterClick),
            consequence: "the Move button MoveFixtures adds will not work");
    }

    /// <summary>Called on the main thread at start and after each change of either setting. The game asks again on every click.</summary>
    public static void Use(bool isAnySpot, bool isMovingFixtures)
    {
        IsAnySpot = isAnySpot;
        IsMovingFixtures = isMovingFixtures;
    }

    /// <summary>Like the other Use, with the lights setting too. Called on the main thread at start and after each change of any of them.</summary>
    public static void Use(bool isAnySpot, bool isMovingLights, bool isMovingFixtures)
    {
        Use(isAnySpot, isMovingFixtures);
        IsMovingLights = isMovingLights;
    }

    private static void AfterMatchedForMove(string __0, Furniture __1, ref bool __result)
    {
        try
        {
            if (__1 != null) __result = MayPlace(__result, __0, __1.AgentConfigId);
        }
        catch (Exception ex)
        {
            _hooks?.Fail("checking a spot for a move", ex);
        }
    }

    private static void AfterMatched(InstallPlanManager __instance, string __0, ref bool __result)
    {
        try
        {
            if ((!__result || FreeSpotName.IsFree(__0)) && PendingFurniture(__instance) is > 0 and var configId) __result = MayPlace(__result, __0, configId);
        }
        catch (Exception ex)
        {
            _hooks?.Fail("checking a spot for a package", ex);
        }
    }

    /// <summary>A spot made for one piece belongs to no room, so its room never decides.</summary>
    private static void AfterRoomAllowed(ConfigManager __instance, int __0, string __1, ref bool __result)
    {
        if (__result || (!IsAnySpot && !FreeSpotName.IsFree(__1))) return;

        try
        {
            if (Row(__instance, __0) is not { } row || !MoveRules.IsMovable(__0, row._SlotType_k__BackingField)) return;

            __result = (MoveRules.IsOpenSpot(__1, __instance.GetMapSlotTypeByName(__1)) || FreeSpotName.IsFree(__1)) && HomeCheck.IsHome();
        }
        catch (Exception ex)
        {
            _hooks?.Fail("checking a spot's room", ex);
        }
    }

    /// <summary>With 0 the game shows every spot, as it does for furniture with no spot type.</summary>
    private static void BeforeFilter(ref int __0)
    {
        if (!IsAnySpot || __0 <= 0 || !MoveRules.IsMovableType(__0)) return;

        try
        {
            if (HomeCheck.IsHome()) __0 = 0;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("showing every spot", ex);
        }
    }

    private static void BeforeMenu(Furniture __instance, out LentRow? __state) => __state = Lend(() => __instance.AgentConfigId);

    private static void AfterMenu(LentRow? __state) => TakeBack(__state);

    private static void BeforeClick(State_Web_SelectMenu __1, out LentRow? __state) => __state = Lend(() => __1?._SelectConfigId_k__BackingField ?? 0);

    private static void AfterClick(LentRow? __state) => TakeBack(__state);

    private static bool MayPlace(bool gameSays, string spot, int configId)
    {
        if (GameSingleton.Existing<ConfigManager>() is not { } config || !HomeCheck.IsHome()) return gameSays;
        if (FreeSpotName.Read(spot) is { } free) return Row(config, configId) is { } row && MoveRules.MayPlaceFree(free, row._SlotType_k__BackingField, FreeSurfaces(row));

        return MoveRules.MayPlace(gameSays, spot, config.GetMapSlotTypeByName(spot), configId, Row(config, configId)?._SlotType_k__BackingField ?? SlotTypes.Door, config.IsFurnitureRoomAllowed(configId, spot), IsAnySpot);
    }

    /// <summary>Puts the Move button in the row of a fixture that has none, and returns what was there before, or null when nothing was changed.</summary>
    private static LentRow? Lend(Func<int> configId)
    {
        if (!IsMovingFixtures && !IsMovingLights) return null;

        try
        {
            if (GameSingleton.Existing<ConfigManager>() is not { } config || Row(config, configId()) is not { } row) return null;
            if (HasMoveButton(row) || !MoveRules.GetsMoveButton(row._ID_k__BackingField, row._SlotType_k__BackingField, IsLight(row), IsMovingLights, IsMovingFixtures)) return null;
            if (!HomeCheck.IsHome()) return null;

            var lent = new LentRow(row, row._MoveFunc_k__BackingField);
            var button = new RowButtons();

            button.Add(MoveRules.MoveFunc);
            row._MoveFunc_k__BackingField = button;

            return lent;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("adding the Move button", ex);

            return null;
        }
    }

    private static void TakeBack(LentRow? lent)
    {
        if (lent == null) return;

        try
        {
            lent.Row._MoveFunc_k__BackingField = lent.Buttons;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("taking the Move button back", ex);
        }
    }

    public static bool HasMoveButton(Config_Furniture row) => row._MoveFunc_k__BackingField is { Count: > 0 };

    public static bool IsLight(Config_Furniture row) =>
        MoveRules.IsLight(row._SlotType_k__BackingField, row._IsElectrical_k__BackingField, row._ResName_k__BackingField);

    /// <summary>The surfaces a piece may be placed on freely, with the marks other mods gave their pieces.</summary>
    public static SurfaceSet FreeSurfaces(ConfigManager config, int configId) =>
        Row(config, configId) is { } row ? FreeSurfaces(row) : SurfaceSet.None;

    public static SurfaceSet FreeSurfaces(Config_Furniture row) =>
        MoveRules.FreeSurfaces(row._ID_k__BackingField, row._SlotType_k__BackingField, IsLight(row), PieceFinder.Marks.Of(row._ID_k__BackingField));

    public static Config_Furniture? Row(ConfigManager config, int configId) =>
        config._Config_Furniture_Dict is { } rows && rows.TryGetValue(configId, out var row) ? row : null;

    /// <summary>The furniture in the package being placed, or 0.</summary>
    private static int PendingFurniture(InstallPlanManager plans) =>
        GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAgent(plans._PendingBagFurnitureId_k__BackingField)?.TryCast<BagFurniture>()?._FurnitureConfigId_k__BackingField ?? 0;

    /// <summary>A config row with the Move button in it for now, and the buttons it had.</summary>
    private sealed record LentRow(Config_Furniture Row, RowButtons? Buttons);
}
