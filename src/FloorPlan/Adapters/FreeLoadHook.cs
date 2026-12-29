using System;
using System.Collections.Generic;
using ExiledToolkit.Game;
using FloorPlan.Core;
using GameCore.HotUpdate;
using GameCore.HotUpdate.Battle.Logic;
using Il2CppAgentSaves = Il2CppSystem.Collections.Generic.List<GameCore.HotUpdate.AgentSave>;

namespace FloorPlan.Adapters;

/// <summary>
/// Makes the spots a save's pieces stand on before the game builds its furniture, so each piece finds its spot.
/// AgentManager.StartBattle runs at every start of play and calls DeduplicateAgentSavesForLoad (0x33f1610) with the
/// save's pieces before it builds them. A new game has no saved pieces and never calls it. So the spots are emptied
/// at the start of every play, and the ones the save names are made just before its furniture is built: one save's
/// spots never reach the next one. Neither method has a relative jump or call in its first 14 bytes. Static because a
/// Harmony prefix has nowhere else to write.
/// </summary>
internal static class FreeLoadHook
{
    private static PatchKit? _hooks;
    private static Action<IReadOnlyList<FreeSpot>>? _useFromSave;

    /// <summary><paramref name="useFromSave"/> replaces every spot made for one piece with these, and the spots' rows exist when it returns.</summary>
    public static void Apply(PatchKit hooks, Action<IReadOnlyList<FreeSpot>> useFromSave)
    {
        _hooks = hooks;
        _useFromSave = useFromSave;
        hooks.Patch(typeof(FreeLoadHook), typeof(AgentManager), nameof(AgentManager.StartBattle), new[] { typeof(GameSaveData), typeof(GameMode) },
            prefix: nameof(BeforeStart), consequence: "the spots made for one piece in the last game stay until the next save is loaded");
        hooks.Patch(typeof(FreeLoadHook), typeof(AgentManager), "DeduplicateAgentSavesForLoad",
            prefix: nameof(BeforeBuild), consequence: "pieces on spots made for one piece load without their spot");
    }

    private static void BeforeStart()
    {
        try
        {
            PendingPlace.Clear();
            FurnitureFixer.Active?.Forget();
            _useFromSave?.Invoke(Array.Empty<FreeSpot>());
        }
        catch (Exception ex)
        {
            _hooks?.Fail("emptying the spots made for one piece", ex);
        }
    }

    private static void BeforeBuild(Il2CppAgentSaves __0)
    {
        try
        {
            if (__0 == null || _useFromSave == null) return;

            var names = new List<string?>();

            for (var i = 0; i < __0.Count; i++) names.Add(__0[i]?.SlotPosPoint);

            _useFromSave(SaveSpots.From(names));
        }
        catch (Exception ex)
        {
            _hooks?.Fail("reading the spots made for one piece in the save", ex);
        }
    }
}
