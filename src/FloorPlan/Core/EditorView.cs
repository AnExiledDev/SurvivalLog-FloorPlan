using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace FloorPlan.Core;

/// <summary>
/// What the panel on the Layout screen needs to draw itself, from the plugin's side. Home is null when the character's
/// home is one the mod does not know; Editor is null while the editor is closed. NarrowGaps is how many red gaps the
/// floor in view shows, each narrower than MinGap meters.
/// </summary>
public sealed record EditorScreen(Home? Home, Editor? Editor, string Note, string FilePath, bool IsChinese, int NarrowGaps = 0, double MinGap = WalkGaps.DefaultMinGap, FreeView? Free = null, bool CanEdit = true);

/// <summary>
/// The free placement part of the panel, shown while a package or a move waits on the Layout screen. Problem is why the
/// piece can't go where the mouse is (None when it fits or the mouse is off the floor); NarrowGaps counts the red gaps
/// beside it; With names what is in the way, only when the player asked to see it.
/// </summary>
public sealed record FreeView(FreeProblem Problem, int NarrowGaps, string? With = null);

/// <summary>
/// The panel's view as JSON, every word already in the game's language, so the page script holds no text of its own and
/// a language switch shows at the next redraw.
/// </summary>
public static class EditorView
{
    public static string Json(EditorScreen screen)
    {
        var zh = screen.IsChinese;
        using var stream = new MemoryStream();

        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            Words(json, zh);
            json.WriteString("home", screen.Home?.Name(zh));

            if (screen.Home == null) json.WriteString("unknown", Texts.UnknownHome.Pick(zh));

            json.WriteBoolean("open", screen.Editor != null);
            json.WriteBoolean("edit", screen.CanEdit);

            if (screen.Editor is { } editor) Open(json, editor, screen, zh);

            if (screen.Free is { } free && screen.Editor == null) Free(json, free, zh);

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Open(Utf8JsonWriter json, Editor editor, EditorScreen screen, bool zh)
    {
        var placing = editor.Mode as ClickMode.Placing;

        json.WriteString("note", Texts.Note(screen.Note, zh));
        json.WriteBoolean("placing", placing != null);
        json.WriteStartArray("types");

        foreach (var type in SlotTypes.Placeable)
        {
            json.WriteStartObject();
            json.WriteNumber("t", type);
            json.WriteString("label", Texts.SlotType(type, zh));
            json.WriteBoolean("on", placing?.NewType == type);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        Selection(json, editor, zh);
        json.WriteStartArray("steps");

        for (var i = 0; i < Texts.StepLabels.Length; i++)
        {
            json.WriteStartObject();
            json.WriteString("label", Texts.StepLabels[i]);
            json.WriteBoolean("on", editor.Step == i);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteString("stepHint", Texts.StepHints[Nudge.ClampStep(editor.Step)].Pick(zh));

        if (screen.NarrowGaps > 0) json.WriteString("gapHint", Texts.GapHint.Say(zh, Number(screen.MinGap / FloorGrid.Cell, 0)));

        json.WriteBoolean("canUndo", editor.Layout.CanUndo);
        json.WriteString("summary", Texts.Summary.Say(zh, editor.Layout.NewCount, editor.Layout.ChangedCount, screen.FilePath));
        json.WriteString("notLive", Texts.NotLive.Pick(zh));
    }

    private static void Free(Utf8JsonWriter json, FreeView free, bool zh)
    {
        json.WriteStartObject("free");
        json.WriteString("title", Texts.FreeTitle.Pick(zh));
        json.WriteString("note", Texts.FreeNote.Pick(zh));
        json.WriteBoolean("ok", free.Problem == FreeProblem.None);

        if (free.Problem != FreeProblem.None) json.WriteString("problem", Texts.FreeProblemText(free.Problem, zh));
        if (free.NarrowGaps > 0) json.WriteString("gapNote", Texts.FreeGapNote.Pick(zh));
        if (free.Problem != FreeProblem.None && !string.IsNullOrEmpty(free.With)) json.WriteString("with", Texts.FreeWith.Say(zh, free.With!));

        json.WriteEndObject();
    }

    private static void Selection(Utf8JsonWriter json, Editor editor, bool zh)
    {
        if (editor.Current is not { } spot)
        {
            json.WriteNull("sel");

            return;
        }

        var state = spot.IsNew ? Texts.NewSpot : editor.Layout.Find(spot.Name) != null ? Texts.ChangedSpot : Texts.GameSpot;
        var isMoving = editor.Mode is ClickMode.Placing { NewType: null };

        json.WriteStartObject("sel");
        json.WriteString("name", spot.Name);
        json.WriteString("type", Texts.SlotType(spot.Type, zh));
        json.WriteString("state", state.Pick(zh));
        json.WriteString("where", Texts.Where.Say(zh, Floors.Label(spot.Map), spot.Room));
        json.WriteString("pos", Texts.Position.Say(zh, Number(spot.Pose.X, 2), Number(spot.Pose.Y, 2), Number(spot.Pose.Z, 2)));
        json.WriteString("turn", Texts.Turn.Say(zh, Number(spot.Pose.Ry, 0)));
        json.WriteBoolean("moving", isMoving);
        json.WriteString("del", (spot.IsNew ? Texts.Delete : Texts.ResetSpot).Pick(zh));
        json.WriteBoolean("canDel", editor.Layout.Find(spot.Name) != null);
        json.WriteStartArray("sizes");

        if (SlotTypes.IsSize(spot.Type))
        {
            foreach (var size in SlotTypes.Sizes)
            {
                json.WriteStartObject();
                json.WriteNumber("t", size);
                json.WriteString("label", Texts.SlotType(size, zh));
                json.WriteBoolean("on", spot.Type == size);
                json.WriteEndObject();
            }
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void Words(Utf8JsonWriter json, bool zh)
    {
        json.WriteStartObject("words");
        Word(json, "title", Texts.Title, zh);
        Word(json, "openEditor", Texts.OpenEditor, zh);
        Word(json, "closeEditor", Texts.CloseEditor, zh);
        Word(json, "add", Texts.AddNew, zh);
        Word(json, "selection", Texts.Selection, zh);
        Word(json, "none", Texts.NoneSelected, zh);
        Word(json, "step", Texts.Step, zh);
        Word(json, "left", Texts.Left, zh);
        Word(json, "right", Texts.Right, zh);
        Word(json, "forward", Texts.Forward, zh);
        Word(json, "back", Texts.Back, zh);
        Word(json, "up", Texts.Up, zh);
        Word(json, "down", Texts.Down, zh);
        Word(json, "turnLeft", Texts.TurnLeft, zh);
        Word(json, "turnRight", Texts.TurnRight, zh);
        Word(json, "moveTo", Texts.MoveTo, zh);
        Word(json, "cancel", Texts.Cancel, zh);
        Word(json, "size", Texts.Size, zh);
        Word(json, "undo", Texts.Undo, zh);
        Word(json, "deselect", Texts.Deselect, zh);
        json.WriteEndObject();
    }

    private static void Word(Utf8JsonWriter json, string key, Phrase phrase, bool zh) => json.WriteString(key, phrase.Pick(zh));

    private static string Number(double value, int digits) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
