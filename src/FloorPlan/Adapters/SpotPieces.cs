using System;
using ExiledToolkit.Game;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace FloorPlan.Adapters;

/// <summary>A piece of furniture on a spot: its logic id and its Config_Furniture id.</summary>
internal readonly record struct SpotPiece(long Id, int ConfigId);

/// <summary>Finds the furniture standing on a spot in the loaded home. Fails soft: null when it can't tell.</summary>
internal static class SpotPieces
{
    /// <summary>The piece shown on the spot of that name, or null when none is, or the home is not loaded.</summary>
    public static SpotPiece? On(string spot, Action<string> log)
    {
        try
        {
            if (!HomeCheck.IsHome() || GameSingleton.Existing<BattleLogicWorld>()?._AgentManager?.GetAllFurnitures() is not { } all) return null;

            foreach (var furniture in all)
            {
                if (furniture == null || !furniture._IsShow_k__BackingField) continue;
                if (AgentTools.GetAgentComponent<SlotComponent>(furniture)?._SlotName_k__BackingField == spot) return new SpotPiece(furniture.InstanceId, furniture.AgentConfigId);
            }
        }
        catch (Exception ex)
        {
            log($"could not look for the furniture on spot {spot}: {ex.GetType().Name}: {ex.Message}");
        }

        return null;
    }
}
