using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FloorPlan.Core;

/// <summary>
/// Keeps the last view sent to the panel and gives only the top level parts that changed since, so a drag that only
/// changes the note does not send the whole panel each time. A part that is gone is sent as null.
/// </summary>
public sealed class PanelDelta
{
    private Dictionary<string, string>? _last;

    /// <summary>
    /// The view to send: the whole one first (IsWhole true), then only what changed, or null when nothing did. A null
    /// view (the panel taken away) is always whole, and so is the next view after it.
    /// </summary>
    public (string? Json, bool IsWhole)? Next(string? viewJson)
    {
        if (viewJson == null)
        {
            var wasShown = _last != null;

            _last = null;

            return wasShown ? (null, true) : null;
        }

        var parts = PartsOf(viewJson);

        if (_last == null)
        {
            _last = parts;

            return (viewJson, true);
        }

        var changed = Changed(_last, parts);

        _last = parts;

        return changed;
    }

    /// <summary>Sends the whole view next time, for when the page lost it (it reloaded or reinstalled).</summary>
    public void Forget() => _last = null;

    private static (string?, bool)? Changed(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        using var stream = new MemoryStream();
        var count = 0;

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();

            foreach (var (key, raw) in after)
            {
                if (before.TryGetValue(key, out var old) && old == raw) continue;

                json.WritePropertyName(key);
                json.WriteRawValue(raw);
                count++;
            }

            foreach (var key in before.Keys)
            {
                if (after.ContainsKey(key)) continue;

                json.WriteNull(key);
                count++;
            }

            json.WriteEndObject();
        }

        return count == 0 ? null : (Encoding.UTF8.GetString(stream.ToArray()), false);
    }

    private static Dictionary<string, string> PartsOf(string viewJson)
    {
        var parts = new Dictionary<string, string>();

        using var document = JsonDocument.Parse(viewJson);

        foreach (var property in document.RootElement.EnumerateObject()) parts[property.Name] = property.Value.GetRawText();

        return parts;
    }
}
