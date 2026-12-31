using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// The tops of the furniture in the home, for small pieces that go on a table or a shelf. A top is the top of the box
/// around the whole model, so on a chair it is the top of the back. The height keys lower a piece from there.
/// </summary>
public static class FurnitureTops
{
    /// <summary>A top less than this over the floor, like a rug's, counts as the floor.</summary>
    public const double Lowest = PlacingScene.Flat;

    /// <summary>A top higher than this over the floor, like a ceiling lamp's, is out of reach.</summary>
    public const double Highest = 2.4;

    /// <summary>Two pieces with their undersides this close in height stand on the same top.</summary>
    private const double SameHeight = 0.05;

    /// <summary>The nearest furniture top the ray comes down on, or null when there is none or the piece may not go on one.</summary>
    public static SurfaceHit? Hit(SurfaceRay ray, AimPiece piece, AimScene scene)
    {
        if ((piece.Surfaces & SurfaceSet.Top) == 0 || ray.DY >= -1e-9) return null;

        var length = Math.Sqrt(ray.DX * ray.DX + ray.DY * ray.DY + ray.DZ * ray.DZ);
        SurfaceHit? best = null;

        for (var i = 0; i < scene.Around.Count; i++)
        {
            var other = scene.Around[i];

            if (other.IsOpening) continue;

            var size = other.Size.Tilted(other.Pose.Rx, other.Pose.Rz);
            var topY = other.Pose.Y + size.MaxY;
            var over = topY - scene.Walls.FloorY;

            if (over < Lowest || over > Highest) continue;

            var t = (topY - ray.Y) / ray.DY;
            var distance = t * length;

            if (t < 0 || (best is { } known && known.Distance <= distance)) continue;

            var point = ray.At(t);
            var (x, z) = Align.ToLocal(other.Pose, point.X, point.Z);

            if (x < size.MinX || x > size.MaxX || z < size.MinZ || z > size.MaxZ) continue;

            best = new SurfaceHit(Surface.Floor, scene.Map, (point.X, topY, point.Z), (0, 1, 0), null, distance);
        }

        return best;
    }

    /// <summary>What a piece on that top lines up with: the walls, and the other pieces standing at the same height.</summary>
    public static List<Block> Beside(AimScene scene, double topY)
    {
        var blocks = new List<Block>();

        foreach (var other in scene.Around)
        {
            if (other.IsOpening) continue;

            var bottom = other.Pose.Y + other.Size.Tilted(other.Pose.Rx, other.Pose.Rz).MinY;

            if (Math.Abs(bottom - topY) <= SameHeight) blocks.Add(new Block(Align.Outline(other.Pose, other.Size), false));
        }

        foreach (var block in scene.Blocks)
        {
            if (block.IsWall) blocks.Add(block);
        }

        return blocks;
    }

    /// <summary>Whether a piece placed on the floor stands up on furniture, by the height of its underside.</summary>
    public static bool IsRaised(double bottom, double floorY) => bottom - floorY >= Lowest;
}
