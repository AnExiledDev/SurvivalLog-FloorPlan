using System;
using System.Collections.Generic;
using System.Linq;

namespace FloorPlan.Core;

/// <summary>A row of Config_GuidanceFurniture, where the game first puts a piece in a new home.</summary>
/// <param name="RowId">The row's id.</param>
/// <param name="FurnitureId">The piece it places.</param>
/// <param name="Point">The spot or fixed point it places it on.</param>
/// <param name="At">Where that point is, or null when it could not be read.</param>
public sealed record FirstPlaceRow(int RowId, int FurnitureId, string Point, Pose? At);

/// <summary>A piece shown in the home: its agent id, its furniture id, the spot or point it is on and where it stands.</summary>
public sealed record StandingPiece(long Id, int FurnitureId, string Slot, Pose? At);

public enum PutBackResult
{
    /// <summary>It may go back.</summary>
    Allowed,

    /// <summary>The game has no first place for it in this home.</summary>
    NoFirstPlace,

    /// <summary>It stands there already.</summary>
    AlreadyThere,

    /// <summary>Another piece stands there.</summary>
    Taken,

    /// <summary>Someone is using it, or something on it.</summary>
    Busy,

    /// <summary>It was allowed, but the game did not move it.</summary>
    Failed,
}

/// <summary>
/// Which first place belongs to which piece. A home can have several of one piece, like the Warehouse Manager's ceiling
/// lamps, each on its own row. Every piece gets its own row, so two never share one.
///
/// Nothing is saved. The match is worked out again each time from where the pieces stand: a piece on its row keeps it,
/// and a moved piece gets the nearest row no other piece has. Pieces of one kind are all the same, so it does not
/// matter which of two moved lamps gets which row, and a save carries nothing of ours that could be left behind when
/// the mod is removed.
/// </summary>
public static class FirstPlaces
{
    /// <summary>How close a piece must stand to a point to be on it, sideways and in height.</summary>
    public const double Near = 0.3;
    public const double NearHeight = 0.5;

    /// <summary>One row per piece and point. Some homes list a piece once per chapter at the same point.</summary>
    public static List<FirstPlaceRow> Distinct(IEnumerable<FirstPlaceRow> rows) =>
        rows.GroupBy(row => (row.FurnitureId, row.Point))
            .Select(same => same.OrderBy(row => row.RowId).First())
            .OrderBy(row => row.RowId)
            .ToList();

    /// <summary>
    /// The row each piece belongs to, by agent id. Pairs are taken closest first, so a piece standing on a row always
    /// gets it. A piece left over when its kind has more pieces than rows has none.
    /// </summary>
    public static Dictionary<long, FirstPlaceRow> Match(IReadOnlyList<StandingPiece> pieces, IReadOnlyList<FirstPlaceRow> rows)
    {
        var pairs = new List<(double Distance, StandingPiece Piece, FirstPlaceRow Row)>();

        foreach (var piece in pieces)
        {
            foreach (var row in rows)
            {
                if (row.FurnitureId == piece.FurnitureId) pairs.Add((Distance(piece, row), piece, row));
            }
        }

        var matched = new Dictionary<long, FirstPlaceRow>();
        var usedRows = new HashSet<int>();

        foreach (var (_, piece, row) in pairs.OrderBy(pair => pair.Distance).ThenBy(pair => pair.Piece.Id).ThenBy(pair => pair.Row.RowId))
        {
            if (matched.ContainsKey(piece.Id) || usedRows.Contains(row.RowId)) continue;

            matched[piece.Id] = row;
            usedRows.Add(row.RowId);
        }

        return matched;
    }

    /// <summary>Whether the piece stands on the row's point.</summary>
    public static bool IsOn(StandingPiece piece, FirstPlaceRow row)
    {
        if (piece.Slot == row.Point) return true;

        return piece.At is { } at && row.At is { } point && at.FlatDistanceTo(point) <= Near && Math.Abs(at.Y - point.Y) <= NearHeight;
    }

    /// <summary>Whether a piece other than <paramref name="selfId"/> stands on the row's point.</summary>
    public static bool IsTaken(FirstPlaceRow row, long selfId, IEnumerable<StandingPiece> pieces) =>
        pieces.Any(piece => piece.Id != selfId && IsOn(piece, row));

    /// <summary>Whether one piece may go back to its first place now.</summary>
    public static PutBackResult MayPutBack(StandingPiece piece, FirstPlaceRow? row, IEnumerable<StandingPiece> pieces, bool isBusy)
    {
        if (row == null) return PutBackResult.NoFirstPlace;
        if (piece.Slot == row.Point) return PutBackResult.AlreadyThere;
        if (IsTaken(row, piece.Id, pieces)) return PutBackResult.Taken;

        return isBusy ? PutBackResult.Busy : PutBackResult.Allowed;
    }

    private static double Distance(StandingPiece piece, FirstPlaceRow row)
    {
        if (piece.Slot == row.Point) return 0;
        if (piece.At is not { } at || row.At is not { } point) return double.MaxValue;

        var dy = at.Y - point.Y;

        return Math.Sqrt(at.FlatDistanceTo(point) * at.FlatDistanceTo(point) + dy * dy);
    }
}
