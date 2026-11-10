using ExiledToolkit.Game;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;

namespace FloorPlan.Adapters;

/// <summary>
/// Tells the session a game was loaded at home: the game runs SubSlotManager.ResolveOrphansOnLoad once its furniture is
/// placed (BattleLogicWorld.StartBattle), and skips it on expeditions. Static because a Harmony postfix has nowhere else
/// to write.
/// </summary>
internal static class LoadHook
{
    private static bool _isLoaded;

    public static void Apply(PatchKit hooks) =>
        hooks.Patch(typeof(LoadHook), typeof(SubSlotManager), nameof(SubSlotManager.ResolveOrphansOnLoad), postfix: nameof(Loaded),
            done: "listening for games being loaded",
            consequence: "furniture on changed spots is put right only after the next change");

    /// <summary>True once after each load.</summary>
    public static bool TryTake()
    {
        if (!_isLoaded) return false;

        _isLoaded = false;

        return true;
    }

    private static void Loaded(GameMode gameMode)
    {
        if (gameMode != GameMode.Explore) _isLoaded = true;
    }
}
