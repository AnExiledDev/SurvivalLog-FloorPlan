using System;
using FloorPlan.Adapters;

namespace FloorPlan.Api;

/// <summary>
/// Lets another mod have the player place a piece anywhere, the way Floor Plan places its own. The outline follows the
/// mouse and each click makes a spot. The other mod then puts its piece on that spot.
/// </summary>
/// <remarks>
/// A mod can look this class up by name, without a reference to Floor Plan. So every parameter is a plain .NET type, and
/// the names and parameters stay as they are. Call it on the main thread.
/// </remarks>
public static class FloorPlanApi
{
    internal static PlacingSession? Session { get; set; }

    /// <summary>Whether a piece with this furniture id can be placed anywhere now. False away from home and when PlaceAnywhere is off.</summary>
    public static bool CanPlace(int furnitureId) => Session?.CanTake(furnitureId) == true;

    /// <summary>Whether the player is placing a piece from another mod now.</summary>
    public static bool IsPlacing => Session?.IsHanded == true;

    /// <summary>
    /// Puts the piece in the player's hand. False when it can't be placed now, and then neither callback is called.
    /// </summary>
    /// <param name="furnitureId">Its furniture id (Config_Furniture).</param>
    /// <param name="place">
    /// Called for each click with the name of the new spot. Put the piece on it and answer true. On false the spot is
    /// taken out again. The piece stays in the hand either way.
    /// </param>
    /// <param name="ended">Called once when placing stops: a right click, <see cref="Cancel"/>, a loaded save, or another piece.</param>
    public static bool Begin(int furnitureId, Func<string, bool> place, Action ended) => Session?.HandOver(furnitureId, place, ended) == true;

    /// <summary>Takes the piece out of the player's hand.</summary>
    public static void Cancel() => Session?.EndHanded();
}
