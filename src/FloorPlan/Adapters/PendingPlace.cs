using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using UnityEngine;

namespace FloorPlan.Adapters;

/// <summary>A piece the player is placing: from its package, or a move of one that stands somewhere.</summary>
/// <param name="FurnitureId">Its furniture id (Config_Furniture).</param>
/// <param name="AgentId">The package's id for an install, the piece's own id for a move.</param>
/// <param name="IsMove">Whether it is a move.</param>
/// <param name="Surfaces">Where it may be placed freely. None when only the normal spots take it.</param>
public sealed record WaitingPiece(int FurnitureId, long AgentId, bool IsMove, SurfaceSet Surfaces);

/// <summary>
/// Notices when a package or a move waits for a spot, and places it on a spot made for it. The game's menu buttons
/// start both through InstallPlanManager.OnSetPendingInstallBag and OnSetPendingMoveFurniture, and leaving placing
/// clears both in OnExitPlanMode. None of the three has a relative jump or call in its first 14 bytes.
///
/// Placing makes the spot, then hands it to the game's OnSelectBuildingPos, the method a click on a spot box calls. So
/// every check the game makes still runs: the night wave lock, the areas and floors not open yet, the install limits,
/// a spot taken by another piece. When the game says no, the spot is taken out again and the piece keeps waiting.
/// The normal spot boxes are left as they are. Static because Harmony patches have nowhere else to write. Fails soft.
/// </summary>
internal static class PendingPlace
{
    private static PatchKit? _hooks;
    private static WaitingPiece? _waiting;

    /// <summary>The piece waiting for a spot at home, or null.</summary>
    public static WaitingPiece? Waiting => _waiting != null && HomeCheck.IsHome() ? _waiting : null;

    /// <summary>Raised on the main thread when a piece starts or stops waiting.</summary>
    public static event Action? Changed;

    /// <summary>Raised when a save loads, before its furniture is built.</summary>
    public static event Action? Cleared;

    public static void Apply(PatchKit hooks)
    {
        _hooks = hooks;
        hooks.Patch(typeof(PendingPlace), typeof(InstallPlanManager), nameof(InstallPlanManager.OnSetPendingInstallBag), postfix: nameof(AfterPending),
            consequence: "pieces can't be placed from their package on a spot made for them");
        hooks.Patch(typeof(PendingPlace), typeof(InstallPlanManager), nameof(InstallPlanManager.OnSetPendingMoveFurniture), postfix: nameof(AfterPending),
            consequence: "pieces can't be moved to a spot made for them");
        hooks.Patch(typeof(PendingPlace), typeof(InstallPlanManager), nameof(InstallPlanManager.OnExitPlanMode), postfix: nameof(AfterPending),
            consequence: "the outline for placing a piece may stay after placing is cancelled");
    }

    /// <summary>
    /// Places the waiting piece on a spot made for it, through the game's checks. <paramref name="add"/> makes the
    /// spot and returns its name, or null; <paramref name="remove"/> takes it out again.
    /// </summary>
    public static PlaceResult Place(FreeSpot spot, Func<FreeSpot, string?> add, Func<string, bool> remove)
    {
        try
        {
            if (Waiting is not { } waiting || !waiting.Surfaces.Has(spot.Surface)) return PlaceResult.Refused;
            if (GameSingleton.Existing<BattleLogicWorld>()?._InstallPlanManager is not { } plans) return PlaceResult.Refused;

            var (result, _) = FreePlacing.Place(spot, add, made => Select(plans, waiting, made, spot), remove);

            Refresh(plans);

            return result;
        }
        catch (Exception ex)
        {
            _hooks?.Fail("placing a piece on a spot made for it", ex);

            return PlaceResult.Refused;
        }
    }

    /// <summary>Forgets the waiting piece. Called when a save loads.</summary>
    public static void Clear()
    {
        Cleared?.Invoke();

        if (_waiting == null) return;

        _waiting = null;
        Changed?.Invoke();
    }

    /// <summary>What is on its way to a spot now, or null while the game has no install plan.</summary>
    public static SpotAims? Aims()
    {
        if (GameSingleton.Existing<BattleLogicWorld>()?._InstallPlanManager is not { } plans) return null;

        // The game keeps an install or move it has started until its action ends, and drops the ones that ended here.
        plans.SweepStaleInstallTargets();
        plans.SweepStaleMoveTargets();

        var targets = new HashSet<string>(StringComparer.Ordinal);

        if (plans.PendingInstallTargets is { } installs)
        {
            foreach (var target in installs) targets.Add(target.Value);
        }

        if (plans.PendingMoveTargets is { } moves)
        {
            foreach (var target in moves) targets.Add(target.Value);
        }

        var isChoosing = plans._PendingBagFurnitureId_k__BackingField > 0 || plans._PendingMoveFurnitureId_k__BackingField > 0;

        return new SpotAims(isChoosing, plans._InstallNodeName_k__BackingField, plans._MoveTargetNodeName_k__BackingField, targets);
    }

    private static void AfterPending(InstallPlanManager __instance)
    {
        try
        {
            Refresh(__instance);
        }
        catch (Exception ex)
        {
            _hooks?.Fail("noticing a piece waiting for a spot", ex);
        }
    }

    /// <summary>
    /// Reads what waits after the game is done: an install already in progress makes the game drop the package. A spot
    /// made for a placing the player then called off is looked for from here.
    /// </summary>
    private static void Refresh(InstallPlanManager plans)
    {
        var waiting = Read(plans);

        FurnitureFixer.Active?.LookForEmptySpots();

        if (waiting == _waiting) return;

        _waiting = waiting;
        Changed?.Invoke();
    }

    private static WaitingPiece? Read(InstallPlanManager plans)
    {
        if (GameSingleton.Existing<BattleLogicWorld>()?._AgentManager is not { } agents || GameSingleton.Existing<ConfigManager>() is not { } config) return null;
        if (!HomeCheck.IsHome()) return null;

        var bagId = plans._PendingBagFurnitureId_k__BackingField;
        var moveId = plans._PendingMoveFurnitureId_k__BackingField;

        if (bagId > 0 && agents.GetAgent(bagId)?.TryCast<BagFurniture>() is { } bag) return WaitingFor(config, bag._FurnitureConfigId_k__BackingField, bagId, false);
        if (moveId > 0 && agents.GetAgent(moveId)?.TryCast<Furniture>() is { } furniture) return WaitingFor(config, furniture.AgentConfigId, moveId, true);

        return null;
    }

    private static WaitingPiece WaitingFor(ConfigManager config, int furnitureId, long agentId, bool isMove) =>
        new(furnitureId, agentId, isMove, MovePatches.FreeSurfaces(config, furnitureId));

    /// <summary>Hands the spot to the game, as a click on its box would, and answers whether the game took it.</summary>
    private static bool Select(InstallPlanManager plans, WaitingPiece waiting, string name, FreeSpot spot)
    {
        plans.OnSelectBuildingPos(name, new Vector3((float)spot.Pose.X, (float)spot.Pose.Y, (float)spot.Pose.Z));

        if (!waiting.IsMove) return plans._InstallNodeName_k__BackingField == name || plans.PendingInstallTargets?.ContainsValue(name) == true;
        if (plans._MoveTargetNodeName_k__BackingField == name || plans.PendingMoveTargets?.ContainsValue(name) == true) return true;

        // A move the game makes at once has already put the piece there.
        return GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAgent(waiting.AgentId)?.TryCast<Furniture>() is { } furniture
            && AgentTools.GetAgentComponent<SlotComponent>(furniture)?._SlotName_k__BackingField == name;
    }
}
