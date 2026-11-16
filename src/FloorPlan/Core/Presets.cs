using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// Saved layouts for a home, each in its own file named after the preset. A name has to work as a Windows file name,
/// and two names that differ only in capitals are the same file there, so they count as the same preset.
/// </summary>
public static class Presets
{
    public const int MaxNameLength = 40;

    private const string BadCharacters = "\\/:*?\"<>|";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>The name trimmed, or null when it can't be a preset's file name.</summary>
    public static string? Clean(string? text)
    {
        var name = (text ?? "").Trim();

        if (name.Length == 0 || name.Length > MaxNameLength) return null;
        if (name.EndsWith(".", StringComparison.Ordinal) || ReservedNames.Contains(name)) return null;

        foreach (var c in name)
        {
            if (char.IsControl(c) || BadCharacters.IndexOf(c) >= 0) return null;
        }

        return name;
    }

    /// <summary>The preset of that name in the list, as the list spells it, or null when there is none.</summary>
    public static string? Find(IEnumerable<string> names, string? name)
    {
        if (name == null) return null;

        foreach (var existing in names)
        {
            if (string.Equals(existing, name.Trim(), StringComparison.OrdinalIgnoreCase)) return existing;
        }

        return null;
    }

    /// <summary>The name a new preset is saved under, and the note to show; the name is null when it can't be made.</summary>
    public static (string? Name, string Note) CheckNew(string? text, IEnumerable<string> existing)
    {
        if (Clean(text) is not { } name) return (null, Texts.Keys.PresetNameBad);
        if (Find(existing, name) != null) return (null, Texts.Keys.PresetNameTaken);

        return (name, Texts.Keys.PresetCreated);
    }
}
