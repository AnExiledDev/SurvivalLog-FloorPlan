using System.Linq;

namespace FloorPlan.Core;

/// <summary>The names of the keys that work while a piece is being placed. Move is null when they are the arrow keys.</summary>
public sealed record PlacingKeyNames(string? Move, string Turn, string Height, string Ceiling)
{
    private const string Unbound = "None";

    private static readonly string[] Arrows = { "LeftArrow", "RightArrow", "UpArrow", "DownArrow" };

    /// <summary>From Unity's names for the keys. Move is left, right, away and near.</summary>
    public static PlacingKeyNames Of(string[] move, string[] turn, string[] height, string ceiling) =>
        new(move.SequenceEqual(Arrows) ? null : Names(move), Names(turn), Names(height), Names(ceiling));

    /// <summary>One line that says which keys do what.</summary>
    public string Line(bool zh) => Texts.PlacingKeys.Say(zh, Move ?? Texts.ArrowKeys.Pick(zh), Turn, Height, Ceiling);

    private static string Names(params string[] keys)
    {
        var bound = keys.Where(key => key != Unbound).ToArray();

        return bound.Length == 0 ? KeyLabels.Of(Unbound) : string.Join(" / ", bound.Select(KeyLabels.Of));
    }
}
