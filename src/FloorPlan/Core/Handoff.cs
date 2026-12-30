using System;

namespace FloorPlan.Core;

/// <summary>A piece another mod wants the player to place.</summary>
/// <param name="FurnitureId">Its furniture id (Config_Furniture).</param>
/// <param name="Place">Puts the piece on the spot with that name, and answers whether it stands there now.</param>
/// <param name="Ended">Called once, when the player can no longer place it.</param>
public sealed record HandedPiece(int FurnitureId, Func<string, bool> Place, Action Ended);

/// <summary>
/// The piece another mod handed over, one at a time. It stays in the player's hand after it is placed, so they can place
/// the next one, until <see cref="End"/>.
/// </summary>
public sealed class Handoff
{
    public HandedPiece? Piece { get; private set; }

    /// <summary>Raised when a piece is handed over and when one ends.</summary>
    public event Action? Changed;

    /// <summary>Takes a piece over. One that was still going on ends first.</summary>
    public void Begin(HandedPiece piece)
    {
        End();
        Piece = piece;
        Changed?.Invoke();
    }

    /// <summary>
    /// Asks the other mod to put its piece on a spot. False when it said no. An error in the other mod ends the placing,
    /// because the next click would most likely fail the same way, and is then thrown on.
    /// </summary>
    public bool Place(string spot)
    {
        if (Piece is not { } piece) return false;

        var isDone = false;

        try
        {
            var isPlaced = piece.Place(spot);

            isDone = true;

            return isPlaced;
        }
        finally
        {
            if (!isDone) End();
        }
    }

    public void End()
    {
        if (Piece is not { } piece) return;

        // Cleared first, so a call from inside Ended finds nothing left to end.
        Piece = null;

        try
        {
            piece.Ended();
        }
        finally
        {
            Changed?.Invoke();
        }
    }
}
