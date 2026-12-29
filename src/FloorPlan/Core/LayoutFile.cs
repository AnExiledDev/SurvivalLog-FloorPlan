using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FloorPlan.Core;

/// <summary>
/// A home's layout as a JSON file, one per home. A spot with an "original" is one of the game's spots, changed; one
/// without is new. Numbers are written to a tenth of a millimeter or a hundredth of a degree, which is finer than the
/// editor's smallest step.
/// </summary>
public static class LayoutFile
{
    public const int Format = 1;

    public static string Write(FloorLayout layout)
    {
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("format", Format);
            json.WriteString("home", layout.Home.Key);
            json.WriteNumber("playerSelectId", layout.Home.Id);
            json.WriteNumber("highestNumber", layout.HighestNumber);
            json.WriteStartArray("spots");

            foreach (var spot in layout.Spots) WriteSpot(json, spot);

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The spots in a file's text, and what was wrong with it; a spot that cannot be read is left out and counted.</summary>
    public static LayoutRead Read(string text)
    {
        var spots = new List<EditedSpot>();
        var skipped = 0;

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object) return new LayoutRead(spots, 0, "not a layout file", 0);
            if (!TryInt(root, "format", out var number) || number != Format)
            {
                var given = TryInt(root, "format", out _) ? number : (int?)null;

                return new LayoutRead(spots, 0, "unknown format", 0) { IsUnknownFormat = true, FileFormat = given };
            }

            var highest = TryInt(root, "highestNumber", out var kept) && kept > 0 ? kept : 0;

            if (!root.TryGetProperty("spots", out var list) || list.ValueKind != JsonValueKind.Array) return new LayoutRead(spots, 0, null, highest);

            foreach (var element in list.EnumerateArray())
            {
                if (ReadSpot(element) is { } spot && spots.Find(other => other.Name == spot.Name) == null) spots.Add(spot);
                else skipped++;
            }

            return new LayoutRead(spots, skipped, null, highest);
        }
        catch (JsonException ex)
        {
            return new LayoutRead(spots, 0, "not valid JSON: " + ex.Message, 0);
        }
    }

    private static void WriteSpot(Utf8JsonWriter json, EditedSpot spot)
    {
        json.WriteStartObject();
        json.WriteString("name", spot.Name);

        if (!spot.IsNew) json.WriteString("original", spot.Name);

        json.WriteNumber("type", spot.Type);
        json.WriteNumber("map", spot.Map);
        json.WriteNumber("room", spot.Room);
        WriteTriple(json, "position", spot.Pose.X, spot.Pose.Y, spot.Pose.Z, 4);
        WriteTriple(json, "rotation", spot.Pose.Rx, spot.Pose.Ry, spot.Pose.Rz, 2);
        json.WriteEndObject();
    }

    private static void WriteTriple(Utf8JsonWriter json, string name, double a, double b, double c, int digits)
    {
        json.WriteStartArray(name);
        json.WriteNumberValue(Math.Round(a, digits));
        json.WriteNumberValue(Math.Round(b, digits));
        json.WriteNumberValue(Math.Round(c, digits));
        json.WriteEndArray();
    }

    private static EditedSpot? ReadSpot(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (!TryString(element, "name", out var name) || name.Length == 0) return null;
        if (!TryInt(element, "type", out var type) || !SlotTypes.IsEditable(type)) return null;
        if (!TryInt(element, "map", out var map) || !Floors.IsKnown(map)) return null;
        if (!TryInt(element, "room", out var room)) return null;
        if (!TryTriple(element, "position", out var x, out var y, out var z)) return null;
        if (!TryTriple(element, "rotation", out var rx, out var ry, out var rz)) return null;

        var isNew = !TryString(element, "original", out var original);

        if (!isNew && original != name) return null;

        return new EditedSpot(name, isNew, type, map, room, new Pose(x, y, z, rx, ry, rz));
    }

    private static bool TryString(JsonElement element, string name, out string value)
    {
        value = "";

        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) return false;

        value = property.GetString() ?? "";

        return true;
    }

    private static bool TryInt(JsonElement element, string name, out int value)
    {
        value = 0;

        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt32(out value);
    }

    private static bool TryTriple(JsonElement element, string name, out double a, out double b, out double c)
    {
        a = b = c = 0;

        if (!element.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.Array || property.GetArrayLength() != 3) return false;

        var values = new double[3];
        var index = 0;

        foreach (var item in property.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetDouble(out values[index]) || !double.IsFinite(values[index])) return false;

            index++;
        }

        (a, b, c) = (values[0], values[1], values[2]);

        return true;
    }
}

/// <summary>
/// What reading a layout file gave: the spots, how many entries were left out, why the file as a whole could not be read
/// (null when it could), and the highest number a new spot has had (0 in a file from before it was kept).
/// </summary>
public sealed record LayoutRead(IReadOnlyList<EditedSpot> Spots, int Skipped, string? Error, int HighestNumber)
{
    /// <summary>
    /// The file is a layout this version cannot read, most likely made by a newer version of the mod. It is not an empty
    /// layout: saving over it would lose it, so leave the file as it is.
    /// </summary>
    public bool IsUnknownFormat { get; init; }

    /// <summary>The format number such a file gives, or null when it gives none.</summary>
    public int? FileFormat { get; init; }
}
