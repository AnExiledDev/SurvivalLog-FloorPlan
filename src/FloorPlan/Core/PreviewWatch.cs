namespace FloorPlan.Core;

/// <summary>
/// What the outline of the spot in the hand was last drawn from: the ray from the camera through the mouse, and
/// whether the Place freely key is held. The ray changes when the mouse moves and also when the camera moves under a
/// still mouse.
/// </summary>
public readonly record struct PreviewInput(SurfaceRay Ray, bool IsFree);

/// <summary>
/// Says when the outline of the spot in the hand needs drawing again. The preview and a drop then aim from the same
/// camera, so the outline shows where the piece lands even after the camera moved.
/// </summary>
public sealed class PreviewWatch
{
    private PreviewInput? _last;

    /// <summary>Whether the outline must be drawn again for this input. Remembers it when so.</summary>
    public bool IsDue(PreviewInput input)
    {
        if (_last == input) return false;

        _last = input;

        return true;
    }

    /// <summary>Draws again on the next check, whatever it is given. For when the boxes or settings changed.</summary>
    public void Invalidate() => _last = null;
}
