using System;
using System.Collections.Generic;
using ExiledToolkit.Kit;

namespace FloorPlan.Core;

/// <summary>Where a piece of furniture that no longer fits its spot went.</summary>
public enum Destination
{
    /// <summary>Nowhere would take it, or the game would not let it be removed, so it stays on its spot.</summary>
    Kept,
    Bank,
    Yard,
    ShoppingBag,
    Backpack,
    Floor,

    /// <summary>A piece that has no package goes back to where the game first put it.</summary>
    FirstPlace,
}

/// <summary>The places displaced furniture can go. Each answers whether it took the package.</summary>
public interface IDisplaceTargets
{
    bool HasBank { get; }

    /// <summary>Into Package Bank as a package of that furniture and color, whatever its size and however full the bank is.</summary>
    bool ToBank(int furnitureConfigId, int dye);

    /// <summary>A package in the yard, when a package point is free.</summary>
    bool ToYard(int furnitureConfigId, int dye);

    bool ToShoppingBag(int packageItemId);

    bool ToBackpack(int packageItemId);

    bool ToFloor(int packageItemId);
}

/// <summary>
/// The order displaced furniture is sent: Package Bank when it is installed, else the yard; when neither takes it, its
/// package item goes into the shopping bags, then the backpack until it is full, then onto the floor by the door.
/// Furniture with no package item (story furniture) can only go to the bank or the yard.
/// </summary>
public static class Displacement
{
    public static Destination Deliver(IDisplaceTargets targets, int furnitureConfigId, int dye, int packageItemId)
    {
        if (targets.HasBank && targets.ToBank(furnitureConfigId, dye)) return Destination.Bank;
        if (targets.ToYard(furnitureConfigId, dye)) return Destination.Yard;
        if (packageItemId == 0) return Destination.Kept;
        if (targets.ToShoppingBag(packageItemId)) return Destination.ShoppingBag;
        if (targets.ToBackpack(packageItemId)) return Destination.Backpack;

        return targets.ToFloor(packageItemId) ? Destination.Floor : Destination.Kept;
    }

    /// <summary>
    /// The package item of that furniture in that color: the first one whose dye matches, else the plain one, else none.
    /// </summary>
    public static int ItemFor(IReadOnlyList<int> packageItemIds, Func<int, int> dyeOf, int dye)
    {
        foreach (var id in packageItemIds)
        {
            if (dyeOf(id) == dye) return id;
        }

        foreach (var id in packageItemIds)
        {
            if (dyeOf(id) == 0) return id;
        }

        return 0;
    }
}

/// <summary>A piece of furniture on a spot of the loaded home, as the furniture fix reads it.</summary>
/// <param name="Id">The furniture's agent id.</param>
/// <param name="Slot">The spot it sits on.</param>
/// <param name="SlotType">The spot type the furniture is made for (Config_Furniture.SlotType).</param>
/// <param name="SpotExists">Whether the game still has a spot of that name.</param>
/// <param name="Fits">Whether it may be on that spot now (see <see cref="MoveRules.MayPlace"/>).</param>
/// <param name="At">Where it stands, or null when that could not be read.</param>
/// <param name="Spot">Where its spot is now, or null when that could not be read.</param>
/// <param name="IsBusy">Whether someone is using it, or something on it, right now.</param>
public sealed record PlacedFurniture(long Id, string Slot, int SlotType, bool SpotExists, bool Fits, Pose? At, Pose? Spot, bool IsBusy = false);

public enum FixKind
{
    Relocate,
    Displace,

    /// <summary>It needs a fix but is in use, so it waits until it is free.</summary>
    Wait,
}

public sealed record FurnitureFix(long Id, string Slot, FixKind Kind);

/// <summary>
/// What to do with the furniture on the home's spots after the spots changed: furniture on a Floor Plan spot that is gone, or
/// that it no longer fits, is displaced; furniture away from where its spot now is moves with it. Furniture on a door,
/// window or defense spot, or on another piece of furniture (a sub-spot), is never touched.
/// </summary>
public static class FurnitureFixes
{
    /// <summary>How far furniture may sit from its spot before it is moved there: 5 mm, half a degree.</summary>
    public const double Meters = 0.005;
    public const double Degrees = 0.5;

    public static List<FurnitureFix> Plan(IEnumerable<PlacedFurniture> furniture, bool mayDisplace)
    {
        var fixes = new List<FurnitureFix>();

        foreach (var piece in furniture)
        {
            if (IsSubSpot(piece.Slot) || !MoveRules.IsMovableType(piece.SlotType)) continue;

            // A spot name the game does not know and Floor Plan did not make belongs to someone else: left alone.
            if (!piece.SpotExists && !LiveRows.IsOurs(piece.Slot)) continue;

            if (!piece.SpotExists || !piece.Fits)
            {
                if (mayDisplace) fixes.Add(new FurnitureFix(piece.Id, piece.Slot, WaitWhileBusy(piece, FixKind.Displace)));

                continue;
            }

            if (piece.At is { } at && piece.Spot is { } spot && !SpotMath.IsSame(at, spot, Meters, Degrees)) fixes.Add(new FurnitureFix(piece.Id, piece.Slot, WaitWhileBusy(piece, FixKind.Relocate)));
        }

        return fixes;
    }

    /// <summary>A piece in use is never moved out from under the one using it.</summary>
    private static FixKind WaitWhileBusy(PlacedFurniture piece, FixKind kind) => piece.IsBusy ? FixKind.Wait : kind;

    /// <summary>A spot on top of another piece of furniture is named after it with a separator.</summary>
    public static bool IsSubSpot(string slot) => slot.IndexOf('/') >= 0 || slot.IndexOf(':') >= 0;
}

/// <summary>What one furniture fix did, for the message the player sees afterwards.</summary>
public sealed class FixTally
{
    private readonly Dictionary<Destination, int> _sent = new();

    public int Relocated { get; private set; }

    public bool IsEmpty => Relocated == 0 && _sent.Count == 0;

    public void Relocate() => Relocated++;

    public void Sent(Destination destination) => _sent[destination] = Count(destination) + 1;

    public int Count(Destination destination) => _sent.TryGetValue(destination, out var count) ? count : 0;
}

/// <summary>The message after a furniture fix: one line each for what moved, where displaced pieces went and what stayed.</summary>
public static class FixReport
{
    public static string Text(FixTally tally, bool isChinese)
    {
        var lines = new List<string>();

        if (tally.Relocated > 0) lines.Add(FixTexts.Relocated.Say(isChinese, tally.Relocated));

        var places = new List<string>();

        foreach (var (where, text) in FixTexts.Places)
        {
            if (tally.Count(where) > 0) places.Add(text.Say(isChinese, tally.Count(where)));
        }

        if (places.Count > 0) lines.Add(FixTexts.Displaced.Say(isChinese, string.Join(FixTexts.PlaceComma.Pick(isChinese), places)));
        if (tally.Count(Destination.Kept) > 0) lines.Add(FixTexts.Kept.Say(isChinese, tally.Count(Destination.Kept)));

        return string.Join("\n", lines);
    }
}
