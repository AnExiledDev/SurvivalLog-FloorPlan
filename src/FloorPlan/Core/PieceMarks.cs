using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// The surfaces other mods give their own pieces. A mod marks them with a public static class FloorPlanPieces, in any
/// namespace, whose Pieces() method lists furniture id to "wall", "floor", "ceiling", "top" or "any", or several joined
/// with a plus, like "wall+ceiling". "top" is the top of other furniture, and goes with "floor". "any" does
/// not include it. Both types come with .NET, so neither mod needs the other. An unknown word is skipped,
/// so new words can come later. The first mod to name an id keeps it.
/// </summary>
public sealed class PieceMarks
{
    public const string ClassName = "FloorPlanPieces";
    public const string MethodName = "Pieces";

    private readonly Dictionary<int, Mark> _marks = new();

    public int Count => _marks.Count;

    /// <summary>The surfaces a mod gave the piece, or null when no mod marked it.</summary>
    public SurfaceSet? Of(int furnitureId) => _marks.TryGetValue(furnitureId, out var mark) ? mark.Surfaces : null;

    /// <summary>
    /// Reads one mod's marks and returns how many it added. When its list throws, none of that mod's pieces are marked,
    /// and the other mods are not affected.
    /// </summary>
    public int Read(string mod, Func<IEnumerable<KeyValuePair<int, string>>?> pieces, Action<string> log)
    {
        var listed = new List<KeyValuePair<int, string>>();

        try
        {
            // Read in full here, so a list that throws halfway adds nothing.
            listed.AddRange(pieces() ?? Array.Empty<KeyValuePair<int, string>>());
        }
        catch (Exception ex)
        {
            log($"{mod}: could not read its pieces, so none of them get free placing ({ex.GetType().Name}: {ex.Message})");

            return 0;
        }

        var added = 0;

        foreach (var (id, text) in listed)
        {
            var surfaces = Words(text, word => log($"{mod}: piece {id} names a surface Floor Plan does not know, \"{word}\", which is skipped"));

            if (surfaces == SurfaceSet.None)
            {
                log($"{mod}: piece {id} names no surface Floor Plan knows, so it gets no free placing");

                continue;
            }

            if (_marks.TryGetValue(id, out var first))
            {
                log($"{mod}: piece {id} was already marked by {first.Mod}, which keeps it");

                continue;
            }

            _marks[id] = new Mark(surfaces, mod);
            added++;
        }

        return added;
    }

    /// <summary>The surfaces in a mark like "wall+ceiling". Case and spaces don't matter. Each unknown word goes to <paramref name="unknown"/>.</summary>
    public static SurfaceSet Words(string? text, Action<string> unknown)
    {
        var surfaces = SurfaceSet.None;

        foreach (var part in (text ?? "").Split('+'))
        {
            var word = part.Trim();

            if (Word(word) is { } surface) surfaces |= surface;
            else unknown(word);
        }

        return surfaces;
    }

    private static SurfaceSet? Word(string word) => word.ToLowerInvariant() switch
    {
        "wall" => SurfaceSet.Wall,
        "floor" => SurfaceSet.Floor,
        "ceiling" => SurfaceSet.Ceiling,
        // A place on furniture is a floor place higher up, so one always comes with the other.
        "top" => SurfaceSet.Top | SurfaceSet.Floor,
        "any" => SurfaceSet.Any,
        _ => null,
    };

    private sealed record Mark(SurfaceSet Surfaces, string Mod);
}
