using ExiledToolkit.Game;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace FloorPlan.Adapters;

/// <summary>
/// Tells the spots when play starts. AgentManager.StartBattle (0x310c360) runs at every start of play: a load, a new
/// game, a trip out, the way home and the tutorial all reach it through BattleLogicWorld.StartBattle, its only caller.
/// Its first 14 bytes have no relative jump or call. Static because a Harmony postfix has nowhere else to write.
/// </summary>
internal static class StartHook
{
    private static bool _isStarted;

    /// <summary>False when the hook could not go in, so the spots have to keep checking for a new map.</summary>
    public static bool IsWatching { get; private set; }

    public static void Apply(PatchKit hooks) =>
        IsWatching = hooks.Patch(typeof(StartHook), typeof(AgentManager), nameof(AgentManager.StartBattle), new[] { typeof(GameSaveData), typeof(GameMode) },
            postfix: nameof(AfterStart), done: "listening for play starting",
            consequence: "the spots check for a new map once a second instead");

    /// <summary>True once after each start of play.</summary>
    public static bool TryTake()
    {
        if (!_isStarted) return false;

        _isStarted = false;

        return true;
    }

    private static void AfterStart() => _isStarted = true;
}
