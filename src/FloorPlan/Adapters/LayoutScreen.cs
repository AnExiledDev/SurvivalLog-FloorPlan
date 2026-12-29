using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate.Battle.Show;
using GameCore.Scripts;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>
/// The Layout screen's list of boxes in the game. MapNodeSearch.ShowBuildingPos fills it from every box under BuildingPos
/// when the screen opens and HideBuildingPos empties it, and the floor buttons and the package filter go over only the
/// boxes in it. A box joins it here the way ShowBuildingPos adds one.
/// </summary>
internal sealed class LayoutScreen : IShownBoxes
{
    private const string CubeName = "BuildingPos_Cube";
    private const string BaseState = "State01";

    /// <summary>The map on screen, or null when no game is running.</summary>
    public static MapNodeSearch? Search() => GameSingleton.Existing<BattleShowWorld>()?._MapNodeSearch;

    public void Leave(string name)
    {
        if (Search() is not { } search) return;

        search._buildingPosShowStates?.Remove(name);
        search._slotBaseStates?.Remove(name);

        if (search._hoveredSlotNode == name) search._hoveredSlotNode = null;
        if (search._hoverPaintedSlot == name) search._hoverPaintedSlot = null;
    }

    public void Join(string name)
    {
        if (Search() is not { } search || OpenRoot(search) is not { } root || search._buildingPosShowStates is not { } states) return;
        if (!UnlockPatches.IsBuilt(name)) return;
        if (root.Find(name) is not { } box || box.Find(CubeName) is not { } cube || cube.GetComponent<ShowState>() is not { } state) return;

        box.gameObject.SetActive(true);
        Show(search, states, name, cube, state);
    }

    public void Filter()
    {
        if (Search() is { } search && OpenRoot(search) != null) Filter(search);
    }

    /// <summary>Puts a box that is switched on into the list, in the state the game gives an open spot.</summary>
    public static void Show(MapNodeSearch search, Il2CppSystem.Collections.Generic.Dictionary<string, ShowState> states, string name, Transform cube, ShowState state)
    {
        MapNodeSearch.ApplyWallSlotCubePose(name, cube);
        states[name] = state;
        search.SetSlotState(name, state, BaseState, "FloorPlan");
    }

    /// <summary>The game's filters decide which of the shown boxes the floor in view and a waiting package keep.</summary>
    public static void Filter(MapNodeSearch search)
    {
        if (search._pendingFilterSlotType > 0) search.FilterBuildingPosSlots(search._pendingFilterSlotType);
        else if (search._pendingFilterFloorId > 0) search.OnSwitchFloor(search._pendingFilterFloorId);
    }

    /// <summary>The boxes' holder while the screen is open: the game switches it off when the screen closes.</summary>
    private static Transform? OpenRoot(MapNodeSearch search) =>
        search.MapRootTransform is { } map && map.Find(GameHome.SpotRootName) is { } root && root.gameObject.activeSelf ? root : null;
}
