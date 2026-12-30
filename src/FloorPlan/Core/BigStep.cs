using System;

namespace FloorPlan.Core;

/// <summary>
/// The biggest of the three steps while a piece is being placed, and the one it starts with: how far one press moves it,
/// in meters, and how far it turns it, in degrees. The two smaller steps are the first two in <see cref="Nudge"/>.
/// </summary>
public sealed record BigStep(double Move, double Turn)
{
    /// <summary>Which of the three steps this is.</summary>
    public const int Index = 2;

    public static readonly BigStep Default = new(0.25, 45);

    public double MoveFor(int step) => Nudge.ClampStep(step) == Index ? Move : Nudge.Distances[Nudge.ClampStep(step)];

    /// <summary>
    /// The angle one press turns a piece to. The big step stops at whole steps, so a piece at 37 degrees goes to 45 and
    /// not to 82. A small step just adds up.
    /// </summary>
    public double TurnFrom(double angle, int direction, int step)
    {
        const double slack = 0.001;
        var sign = Math.Sign(direction);

        if (Nudge.ClampStep(step) != Index) return Pose.Angle(angle + sign * Nudge.Turns[Nudge.ClampStep(step)]);
        if (Turn <= 0 || sign == 0) return angle;

        var steps = angle / Turn;

        return Pose.Angle((sign > 0 ? Math.Floor(steps + slack) + 1 : Math.Ceiling(steps - slack) - 1) * Turn);
    }
}
