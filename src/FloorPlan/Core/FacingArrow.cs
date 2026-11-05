using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>One flat triangle on the floor, its corners in world x and z.</summary>
public readonly record struct FloorTriangle((double X, double Z) A, (double X, double Z) B, (double X, double Z) C);

/// <summary>
/// The arrow the editor draws on the selected spot to show which way it faces: from the spot's point out of the front
/// of its box (the spot's own -z side; its back, +z, is the side that goes against a wall), so it turns with the spot.
/// </summary>
public static class FacingArrow
{
    public const double ShaftWidth = 0.06;
    public const double HeadWidth = 0.24;
    public const double HeadLength = 0.2;

    /// <summary>How far past the front of the box the tip reaches, so it shows outside the box.</summary>
    public const double Overhang = 0.3;

    /// <summary>
    /// The arrow's triangles for a spot at that pose whose box reaches front metres forward of its point (half a metre
    /// when the box size is not known).
    /// </summary>
    public static List<FloorTriangle> Triangles(Pose pose, double? front)
    {
        var tip = (front ?? 0.5) + Overhang;
        var neck = tip - HeadLength;
        var shaft = ShaftWidth / 2.0;
        var head = HeadWidth / 2.0;

        // The arrow is built pointing along +z and turned half round, so it points out of the front.
        (double X, double Z) At(double x, double z) => Footprint.ToWorld(pose, -x, -z);

        return new List<FloorTriangle>
        {
            new(At(-shaft, 0), At(-shaft, neck), At(shaft, neck)),
            new(At(-shaft, 0), At(shaft, neck), At(shaft, 0)),
            new(At(-head, neck), At(0, tip), At(head, neck)),
        };
    }
}
