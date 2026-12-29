using System;

namespace FloorPlan.Core;

/// <summary>
/// Turns presses and mouse moves into drags in the editor. A press on a spot only remembers it. Once the mouse moves
/// past <see cref="Threshold"/> pixels with the button down, the spot is taken in the hand and follows the mouse, keeping
/// the point where it was grabbed under the mouse. Letting go drops it. A press that never moved that far is a click,
/// which the game reports as one (it does the same check), so it selects the spot as before.
/// </summary>
public sealed class DragControl
{
    /// <summary>The game counts a press that moved less than this many pixels as a click (CameraTouch.OnEndDrag).</summary>
    public const double Threshold = 20;

    private readonly Editor _editor;
    private Pressed? _press;

    public DragControl(Editor editor) => _editor = editor;

    /// <summary>The Drag to move setting. While it is off, a press never starts a drag.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Whether a spot is being dragged now.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>Whether the camera must keep still: the mouse pressed on a spot that may be dragged, or is dragging one.</summary>
    public bool IsHoldingCamera => _press != null || IsDragging;

    /// <summary>The mouse pressed at screen point (mouseX, mouseY), on the spot of that name (null for none) at floor point (x, z).</summary>
    public void Press(string? spot, double mouseX, double mouseY, double? x, double? z, SurfaceRay? ray = null)
    {
        _press = null;

        if (!IsEnabled || spot == null || _editor.Mode is not ClickMode.Picking || !IsEditable(spot)) return;

        _press = new Pressed(spot, mouseX, mouseY, x, z, ray);
    }

    /// <summary>
    /// The mouse is at screen point (mouseX, mouseY) with the button down, over floor point (x, y, z) of that map. Starts
    /// the drag once it moved far enough, then aims the spot there. Gives the note to show when the drag starts, else null.
    /// </summary>
    public Outcome? Move(double mouseX, double mouseY, double x, double y, double z, int map, bool snap)
    {
        var started = Start(mouseX, mouseY);

        if (IsDragging && map != 0) _editor.Aim(x, y, z, map, snap);

        return started;
    }

    /// <summary>The same with the mouse's ray, so a wall spot follows it along the walls. Floor is the floor under it, or null.</summary>
    public Outcome? Move(double mouseX, double mouseY, SurfaceRay ray, SurfaceHit? floor, int viewMap, bool snap)
    {
        var started = Start(mouseX, mouseY);

        if (IsDragging) _editor.Aim(ray, floor, viewMap, snap);

        return started;
    }

    /// <summary>Takes the pressed spot in the hand once the mouse moved far enough. Gives the note to show then, else null.</summary>
    private Outcome? Start(double mouseX, double mouseY)
    {
        Outcome? started = null;

        if (!IsDragging && _press is { } press && Math.Sqrt(Square(mouseX - press.MouseX) + Square(mouseY - press.MouseY)) >= Threshold)
        {
            started = _editor.Grab(press.Spot, press.X, press.Z, press.Ray);
            IsDragging = _editor.Hand is { IsDrag: true };
            _press = null;
        }

        return started;
    }

    /// <summary>
    /// The button was let go. A drag drops the spot where it was last aimed; a drop the editor refuses keeps the spot in
    /// the hand, and the next click on the floor puts it down. Null when no drag was going.
    /// </summary>
    public Outcome? Release()
    {
        _press = null;

        if (!IsDragging) return null;

        IsDragging = false;

        return _editor.Drop();
    }

    /// <summary>Esc: whatever is in the hand goes back where it was, and nothing is saved.</summary>
    public Outcome Escape()
    {
        _press = null;
        IsDragging = false;

        return _editor.Cancel();
    }

    /// <summary>Forgets a press or drag without touching the editor, for when the editor closes or the screen changes.</summary>
    public void Reset()
    {
        _press = null;
        IsDragging = false;
    }

    private bool IsEditable(string spot)
    {
        foreach (var each in _editor.AllSpots)
        {
            if (each.Name == spot) return SlotTypes.IsEditable(each.Type);
        }

        return false;
    }

    private static double Square(double value) => value * value;

    private sealed record Pressed(string Spot, double MouseX, double MouseY, double? X, double? Z, SurfaceRay? Ray);
}
