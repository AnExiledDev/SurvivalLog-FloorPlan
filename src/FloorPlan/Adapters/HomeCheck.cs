using ExiledToolkit.Game;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace FloorPlan.Adapters;

/// <summary>Whether the player is in their own home in a normal game. Floor Plan changes no furniture anywhere else.</summary>
internal static class HomeCheck
{
    public static bool IsHome() =>
        GameSingleton.Existing<BattleLogicWorld>() is { } world
        && world.GameModeKey == GameMode.Default
        && world._AgentManager is { } agents
        && agents.IsHomeMap(ExploreSearchStateManager.GetCurrentMapId());
}
