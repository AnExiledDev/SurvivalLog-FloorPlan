using System;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>
/// What the editor panel on the Layout screen asks for. It sends "slmod|floorplan|" followed by a verb and its argument;
/// anything else parses to Unknown so it can be logged rather than acted on (the script's "diag|..." notes land there on
/// purpose).
/// </summary>
public abstract record PageCommand
{
    public const string Prefix = "slmod|floorplan|";

    private PageCommand()
    {
    }

    /// <summary>The panel's title button: opens the editor, or closes it when it is open.</summary>
    public sealed record Toggle : PageCommand;

    /// <summary>The next click on the floor puts a new spot of this type there.</summary>
    public sealed record Add(int Type) : PageCommand;

    /// <summary>The next click on the floor moves the selected spot there.</summary>
    public sealed record Move : PageCommand;

    public sealed record Cancel : PageCommand;

    /// <summary>Place the piece that is set down where it is.</summary>
    public sealed record Place : PageCommand;

    public sealed record Step(int Index) : PageCommand;

    public sealed record Nudge(NudgeDirection Direction) : PageCommand;

    /// <summary>Turn the selected spot: 1 clockwise seen from above, -1 the other way.</summary>
    public sealed record Turn(int Direction) : PageCommand;

    public sealed record Size(int Type) : PageCommand;

    public sealed record Delete : PageCommand;

    /// <summary>Slide the selected spot that way until it touches something.</summary>
    public sealed record Slide(NudgeDirection Direction) : PageCommand;

    /// <summary>Add a copy of the selected spot beside it.</summary>
    public sealed record Beside(BesideSide Side) : PageCommand;

    /// <summary>The next click on a spot lines the selected spot up with it.</summary>
    public sealed record Align : PageCommand;

    /// <summary>Look over the floor in view for problems.</summary>
    public sealed record Check : PageCommand;

    public sealed record Next : PageCommand;

    /// <summary>Turn snapping on or off.</summary>
    public sealed record Snap : PageCommand;

    public sealed record Undo : PageCommand;

    public sealed record Redo : PageCommand;

    /// <summary>Send the furniture on the selected spot back to where the game first put it.</summary>
    public sealed record PutBack : PageCommand;

    /// <summary>Put every spot of the home back to default. The page has asked the player first.</summary>
    public sealed record ResetAll : PageCommand;

    public sealed record Deselect : PageCommand;

    /// <summary>Learn the talent that opens the selected locked spot.</summary>
    public sealed record Buy : PageCommand;

    /// <summary>Pick the preset that Load and Update work on. Names travel URL-encoded, so a "|" in one can't split the message.</summary>
    public sealed record PresetPick(string Name) : PageCommand;

    /// <summary>Load the picked preset into the layout.</summary>
    public sealed record PresetLoad : PageCommand;

    /// <summary>Save the current layout into the picked preset.</summary>
    public sealed record PresetUpdate : PageCommand;

    /// <summary>Save the current layout as a new preset of this name, as typed.</summary>
    public sealed record PresetNew(string Name) : PageCommand;

    /// <summary>The preset name box took the keyboard (true) or let it go (false).</summary>
    public sealed record Focus(bool IsTyping) : PageCommand;

    /// <summary>The page script just installed itself.</summary>
    public sealed record Ready : PageCommand;

    /// <summary>The page has no script, usually because the web view reloaded.</summary>
    public sealed record NoScript : PageCommand;

    public sealed record Unknown(string Text) : PageCommand;

    public static bool IsOurs(string? message) => message is not null && message.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Parses a whole message, prefix included.</summary>
    public static PageCommand Parse(string message)
    {
        if (!IsOurs(message)) return new Unknown(message);

        var parts = message.Substring(Prefix.Length).Split('|');

        return (parts[0], parts.Length) switch
        {
            ("toggle", 1) => new Toggle(),
            ("add", 2) when TryNumber(parts[1], out var type) && SlotTypes.IsEditable(type) => new Add(type),
            ("move", 1) => new Move(),
            ("cancel", 1) => new Cancel(),
            ("place", 1) => new Place(),
            ("step", 2) when TryNumber(parts[1], out var index) && index < Core.Nudge.Distances.Length => new Step(index),
            ("nudge", 2) when Core.Nudge.Parse(parts[1]) is { } direction => new Nudge(direction),
            ("turn", 2) when parts[1] is "1" or "-1" => new Turn(parts[1] == "1" ? 1 : -1),
            ("size", 2) when TryNumber(parts[1], out var size) && SlotTypes.IsSize(size) => new Size(size),
            ("delete", 1) => new Delete(),
            ("slide", 2) when Core.Nudge.Parse(parts[1]) is { } way && way is not (NudgeDirection.Up or NudgeDirection.Down) => new Slide(way),
            ("beside", 2) when SideOf(parts[1]) is { } side => new Beside(side),
            ("align", 1) => new Align(),
            ("check", 1) => new Check(),
            ("next", 1) => new Next(),
            ("snap", 1) => new Snap(),
            ("undo", 1) => new Undo(),
            ("redo", 1) => new Redo(),
            ("putback", 1) => new PutBack(),
            ("resetall", 1) => new ResetAll(),
            ("deselect", 1) => new Deselect(),
            ("buy", 1) => new Buy(),
            ("presetpick", 2) => new PresetPick(Uri.UnescapeDataString(parts[1])),
            ("presetload", 1) => new PresetLoad(),
            ("presetupdate", 1) => new PresetUpdate(),
            ("presetnew", 2) => new PresetNew(Uri.UnescapeDataString(parts[1])),
            ("focus", 2) when parts[1] is "0" or "1" => new Focus(parts[1] == "1"),
            ("ready", 1) => new Ready(),
            ("noscript", 1) => new NoScript(),
            _ => new Unknown(message),
        };
    }

    private static BesideSide? SideOf(string text) => text switch
    {
        "left" => BesideSide.Left,
        "right" => BesideSide.Right,
        "front" => BesideSide.Front,
        _ => null,
    };

    private static bool TryNumber(string text, out int number) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
