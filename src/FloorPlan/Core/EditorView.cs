using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ExiledToolkit.Kit;

namespace FloorPlan.Core;

/// <summary>
/// What the panel on the Layout screen needs to draw itself, from the plugin's side. Home is null when the character's
/// home is one the mod does not know; Editor is null while the editor is closed. NarrowGaps is how many red gaps the
/// floor in view shows, each narrower than MinGap meters. Snap is whether spots placed with a click line up. Lock is
/// where the selected spot stands on being unlocked. Presets are the home's saved presets, null while there are none to show.
/// CanPutBack is whether the furniture on the selected spot has a first place the Put back button can send it to.
/// Placing is the piece being placed anywhere, null when there is none.
/// </summary>
public sealed record EditorScreen(Home? Home, Editor? Editor, string Note, string FilePath, bool IsChinese, int NarrowGaps = 0, double MinGap = WalkGaps.DefaultMinGap, bool Snap = true, LockState? Lock = null, PresetList? Presets = null, bool CanPutBack = false, PlacingView? Placing = null);

/// <summary>
/// The piece being placed, for the panel while the editor is closed. Pose is where it is set down, null while it still
/// follows the mouse. HeightOver is how far over the floor that is. Big is what the last of the three steps does.
/// </summary>
public sealed record PlacingView(Pose? Pose, double HeightOver, bool CanTurn, bool CanRaise, int Step, BigStep Big, PlacingKeyNames Keys);

/// <summary>A home's presets by name, the one picked for Load and Update (null when none is), and the folder they are saved in.</summary>
public sealed record PresetList(IReadOnlyList<string> Names, string? Picked, string Folder);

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

            if (screen.Editor is { } editor) Open(json, editor, screen, zh);
            else if (screen is { Home: not null, Placing: { } piece }) Piece(json, piece, zh);

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Open(Utf8JsonWriter json, Editor editor, EditorScreen screen, bool zh)
    {
        var placing = editor.Mode as ClickMode.Placing;

        json.WriteString("note", Texts.Note(screen.Note, zh));
        json.WriteBoolean("placing", placing != null);
        json.WriteBoolean("aligning", editor.Mode is ClickMode.Aligning);
        json.WriteBoolean("snap", screen.Snap);
        json.WriteString("snapLabel", (screen.Snap ? Texts.SnapIsOn : Texts.SnapIsOff).Pick(zh));
        json.WriteBoolean("canNext", editor.Problems.Count > 0);

        if (editor.ShownProblem is { } problem)
        {
            var kind = Texts.ProblemNames.TryGetValue(problem.Kind, out var phrase) ? phrase.Pick(zh) : problem.Kind.ToString();

            json.WriteString("problem", Texts.ProblemLine.Say(zh, editor.ProblemIndex + 1, editor.Problems.Count, Texts.SlotType(problem.Type, zh), kind));
        }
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
        Selection(json, editor, screen, zh);
        Steps(json, editor.Step, zh);

        if (screen.NarrowGaps > 0) json.WriteString("gapHint", Texts.GapHint.SayAmount(zh, screen.MinGap / FloorGrid.Cell, 0));

        json.WriteBoolean("canUndo", editor.Layout.CanUndo);
        json.WriteBoolean("canRedo", editor.Layout.CanRedo);
        json.WriteBoolean("canResetAll", editor.Layout.Spots.Count > 0);
        json.WriteString("summary", Texts.Summary.Say(zh, editor.Layout.NewCount, editor.Layout.ChangedCount, screen.FilePath));
        json.WriteString("notLive", Texts.NotLive.Pick(zh));
        PresetSection(json, screen.Presets ?? new PresetList(Array.Empty<string>(), null, ""), zh);
    }

    private static void Steps(Utf8JsonWriter json, int step, bool zh, BigStep? big = null)
    {
        json.WriteStartArray("steps");

        for (var i = 0; i < Texts.StepLabels.Length; i++)
        {
            json.WriteStartObject();
            json.WriteString("label", big != null && i == BigStep.Index ? Amount(big.Move * 100) + " cm" : Texts.StepLabels[i]);
            json.WriteBoolean("on", step == i);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteString("stepHint", big != null && Nudge.ClampStep(step) == BigStep.Index
            ? Texts.PlacingStep.Say(zh, Amount(big.Move * 100), Amount(big.Turn))
            : Texts.StepHints[Nudge.ClampStep(step)].Pick(zh));
    }

    /// <summary>A number with one decimal, or none when it is whole.</summary>
    private static string Amount(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static void Piece(Utf8JsonWriter json, PlacingView piece, bool zh)
    {
        json.WriteStartObject("piece");
        json.WriteBoolean("set", piece.Pose != null);
        json.WriteString("hint", (piece.Pose == null ? Texts.PieceFollows : Texts.PieceIsSet).Pick(zh));
        json.WriteString("keys", piece.Keys.Line(zh));

        if (piece.Pose is { } pose)
        {
            json.WriteString("pos", Texts.Position.Say(zh, Number(pose.X, 2), Number(piece.HeightOver, 2), Number(pose.Z, 2)));
            json.WriteString("turn", Texts.Turn.SayAmount(zh, pose.Ry, 0));
        }

        json.WriteBoolean("canTurn", piece.Pose != null && piece.CanTurn);
        json.WriteBoolean("canRaise", piece.Pose != null && piece.CanRaise);
        json.WriteEndObject();
        Steps(json, piece.Step, zh, piece.Big);
    }

    private static void PresetSection(Utf8JsonWriter json, PresetList presets, bool zh)
    {
        json.WriteStartObject("presets");
        json.WriteStartArray("names");

        foreach (var name in presets.Names) json.WriteStringValue(name);

        json.WriteEndArray();
        json.WriteString("picked", presets.Picked);

        if (presets.Names.Count == 0) json.WriteString("none", Texts.NoPresets.Pick(zh));
        if (presets.Folder.Length > 0) json.WriteString("hint", Texts.PresetHint.Say(zh, presets.Folder));

        json.WriteEndObject();
    }

    private static void Selection(Utf8JsonWriter json, Editor editor, EditorScreen screen, bool zh)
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
        json.WriteString("turn", Texts.Turn.SayAmount(zh, spot.Pose.Ry, 0));
        json.WriteString("placed", PlacedOn(spot.Type).Say(zh, Number(editor.HeightAboveFloor(spot), 2)));
        json.WriteBoolean("putBack", screen.CanPutBack);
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
        Lock(json, screen.Lock, zh);
        json.WriteEndObject();
    }

    private static Phrase PlacedOn(int type) => type switch
    {
        SlotTypes.Wall => Texts.HeightOnWall,
        SlotTypes.Tabletop => Texts.HeightOnFurniture,
        _ => Texts.HeightOnFloor,
    };

    /// <summary>A locked spot gets a line saying how it opens, and a buy button when buying in the editor is on.</summary>
    private static void Lock(Utf8JsonWriter json, LockState? state, bool zh)
    {
        var line = state switch
        {
            LockState.NotForSale => Texts.LockedNotForSale.Pick(zh),
            LockState.ShownOnly shown => Texts.LockedShownOnly.Say(zh, shown.Talent, shown.Cost),
            LockState.Buyable buyable => Texts.LockedBuyable.Say(zh, buyable.Talent),
            LockState.TooFewPoints few => Texts.LockedTooFew.Say(zh, few.Talent, few.Cost, few.Points),
            LockState.NeedsOtherTalents needs => Texts.LockedNeedsTalents.Say(zh, needs.Talent),
            LockState.OwnedStillLocked owned => Texts.LockedOwned.Say(zh, owned.Talent),
            _ => null,
        };

        if (line == null)
        {
            json.WriteNull("lock");

            return;
        }

        var cost = state switch
        {
            LockState.Buyable buyable => buyable.Cost,
            LockState.TooFewPoints few => few.Cost,
            LockState.NeedsOtherTalents needs => needs.Cost,
            _ => (int?)null,
        };

        json.WriteStartObject("lock");
        json.WriteString("line", line);

        if (cost is { } price)
        {
            json.WriteString("buy", Texts.BuyFor.Say(zh, price));
            json.WriteBoolean("canBuy", state is LockState.Buyable);
        }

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
        Word(json, "redo", Texts.Redo, zh);
        Word(json, "putBack", Texts.PutBackButton, zh);
        Word(json, "resetAll", Texts.ResetAll, zh);
        Word(json, "resetAllAsk", Texts.ResetAllAsk, zh);
        Word(json, "deselect", Texts.Deselect, zh);
        Word(json, "slide", Texts.SlideTo, zh);
        Word(json, "beside", Texts.AddBeside, zh);
        Word(json, "inFront", Texts.InFront, zh);
        Word(json, "lineUp", Texts.LineUp, zh);
        Word(json, "check", Texts.CheckFloor, zh);
        Word(json, "next", Texts.NextProblem, zh);
        Word(json, "fineTune", Texts.FineTune, zh);
        Word(json, "locked", Texts.Locked, zh);
        Word(json, "piece", Texts.PieceTitle, zh);
        Word(json, "place", Texts.PlaceHere, zh);
        Word(json, "presets", Texts.PresetsTitle, zh);
        Word(json, "loadPreset", Texts.LoadPreset, zh);
        Word(json, "updatePreset", Texts.UpdatePreset, zh);
        Word(json, "newPreset", Texts.NewPreset, zh);
        Word(json, "presetName", Texts.PresetName, zh);
        json.WriteEndObject();
    }

    private static void Word(Utf8JsonWriter json, string key, Phrase phrase, bool zh) => json.WriteString(key, phrase.Pick(zh));

    private static string Number(double value, int digits) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
