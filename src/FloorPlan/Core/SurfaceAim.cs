using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>A piece about to be placed: its slot type, its size, and the surfaces it may go on.</summary>
public sealed record AimPiece(int Type, PieceSize Size, SurfaceSet Surfaces)
{
    /// <summary>
    /// How far the piece tips to hang from a ceiling. One that also goes on walls has its back at its rear, so the back
    /// goes up. One made only for ceilings already hangs down.
    /// </summary>
    public double CeilingTilt => Surfaces.Has(Surface.Wall) ? Ceiling.WallPieceTilt : 0;
}

/// <summary>What is around the piece on the floor in view.</summary>
/// <param name="Around">The pieces and windows a piece on a wall lines up with.</param>
/// <param name="Blocks">The boxes and walls a piece on the floor lines up with.</param>
/// <param name="CeilingY">The ceiling's height in the world, or null when the floor has none.</param>
public sealed record AimScene(int Map, WallSet Walls, IReadOnlyList<PlacedPiece> Around, IReadOnlyList<Block> Blocks, double? CeilingY);

/// <summary>
/// How the piece is held: how far its middle is from the mouse along a wall (U, V) and across the floor (X, Z), how far
/// the keys turned it, and whether the ceiling key sent it up.
/// </summary>
public readonly record struct AimGrip(double U, double V, double X, double Z, double Turn, bool OnCeiling);

/// <summary>What the last aim caught. Passed into the next one so the piece does not flicker between two places.</summary>
public readonly record struct AimHold(WallFace? Face, SnapHold Wall, FloorHold Floor)
{
    public static readonly AimHold None = default;
}

/// <summary>Why a piece can't go where it is aimed.</summary>
public enum AimProblem
{
    None,
    CoversWindow,
    TooTall,
}

/// <summary>A guide line on any surface, in world coordinates, and the way that surface faces out.</summary>
public readonly record struct SurfaceGuide((double X, double Y, double Z) From, (double X, double Y, double Z) To, (double X, double Y, double Z) Outward)
{
    public static SurfaceGuide OnFloor(GuideLine line, double y) => new((line.X1, y, line.Z1), (line.X2, y, line.Z2), (0, 1, 0));

    /// <summary>
    /// The four corners of the line drawn as a strip: that much to each side of it, longer by the same at both ends, and
    /// off the surface by the lift so it shows. In the order that faces outward in Unity (0 1 2, 0 2 3).
    /// </summary>
    public ((double X, double Y, double Z) A, (double X, double Y, double Z) B, (double X, double Y, double Z) C, (double X, double Y, double Z) D) Strip(double half, double lift)
    {
        var (dx, dy, dz) = (To.X - From.X, To.Y - From.Y, To.Z - From.Z);
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        if (length > 1e-9) (dx, dy, dz) = (dx / length * half, dy / length * half, dz / length * half);
        else (dx, dy, dz) = Math.Abs(Outward.Y) > 0.5 ? (half, 0.0, 0.0) : (0.0, half, 0.0);

        var (nx, ny, nz) = Outward;
        var (wx, wy, wz) = (dy * nz - dz * ny, dz * nx - dx * nz, dx * ny - dy * nx);
        var (fx, fy, fz) = (From.X - dx + nx * lift, From.Y - dy + ny * lift, From.Z - dz + nz * lift);
        var (tx, ty, tz) = (To.X + dx + nx * lift, To.Y + dy + ny * lift, To.Z + dz + nz * lift);

        return ((fx - wx, fy - wy, fz - wz), (fx + wx, fy + wy, fz + wz), (tx + wx, ty + wy, tz + wz), (tx - wx, ty - wy, tz - wz));
    }
}

/// <summary>Where the piece would go, what it lined up with, and whether it may go there.</summary>
public sealed record AimResult(Surface Surface, int Map, Pose Pose, IReadOnlyList<SurfaceGuide> Guides, AimProblem Problem, AimHold Hold)
{
    public bool IsAllowed => Problem == AimProblem.None;

    /// <summary>The height of the furniture top the piece stands on, or null when it stands on none.</summary>
    public double? TopY { get; init; }
}

/// <summary>
/// Turns the mouse ray into a place for a piece on a wall, the floor or the ceiling. Showing the outline and placing the
/// piece both use this result, so the piece lands where the outline was.
/// </summary>
public static class SurfaceAim
{
    /// <summary>Where the piece goes with the mouse on that ray, or null when it points at nothing the piece may go on.</summary>
    public static AimResult? At(SurfaceRay ray, SurfaceHit? floor, AimPiece piece, AimScene scene, AimGrip grip, bool snap, SnapSettings settings, AimHold hold)
    {
        var isUp = piece.Surfaces.Has(Surface.Ceiling)
            && (grip.OnCeiling || (piece.Surfaces & (SurfaceSet.Floor | SurfaceSet.Wall)) == 0);

        if (isUp) return floor is { } under ? OnCeiling(under, piece, scene, grip, snap, settings, hold) : null;

        var top = FurnitureTops.Hit(ray, piece, scene);

        // With the floor out of reach behind the wall's drawn part, only a wall piece looks for the part above it.
        var wall = piece.Surfaces.Has(Surface.Wall)
            ? scene.Walls.Hit(ray, scene.Map, hold.Face, !piece.Surfaces.Has(Surface.Floor) || floor == null)
            : null;

        // The face in use stays in use even where the floor in front of its raised part is nearer.
        var hit = wall is { Face: { } face } && face == hold.Face ? wall : Surfaces.Choose(floor, wall, piece.Surfaces);

        if (top is { } onTop && (hit is not { } other || onTop.Distance < other.Distance)) return OnTop(onTop, piece, scene, grip, snap, settings, hold);

        return hit switch
        {
            { Surface: Surface.Wall, Face: { } on } => OnWall(hit.Value, on, piece, scene, grip, snap, settings, hold),
            { Surface: Surface.Floor } => OnFloor(hit.Value, piece, scene, grip, snap, settings, hold),
            _ => null,
        };
    }

    /// <summary>
    /// How far the middle of a piece already on a wall is from the mouse, so a drag keeps the point where it was
    /// grabbed. Zero when the mouse is not on the wall the piece hangs on.
    /// </summary>
    public static (double U, double V) GrabOn(SurfaceHit hit, Pose pose, PieceSize size)
    {
        if (hit.Face is not { } face || Math.Abs(Pose.Angle(pose.Ry - face.Ry + 180) - 180) > 5) return (0, 0);

        var (u, depth) = face.ToFlat(pose.X, pose.Z);

        if (Math.Abs(depth) > WallFaces.FrontReach) return (0, 0);

        var (mouseU, _) = face.ToFlat(hit.Point.X, hit.Point.Z);

        return (u + (size.MinX + size.MaxX) / 2 - mouseU, pose.Y + (size.MinY + size.MaxY) / 2 - hit.Point.Y);
    }

    /// <summary>
    /// The same piece moved along the wall it is on, u to the right and v up. It stops at the floor, at the top of the
    /// wall and with its middle at either end.
    /// </summary>
    public static AimResult AlongWall(AimResult placed, WallFace face, AimPiece piece, AimScene scene, double du, double dv)
    {
        var floorY = scene.Walls.FloorY;
        var (u, _) = face.ToFlat(placed.Pose.X, placed.Pose.Z);
        var middle = Math.Clamp(u + (piece.Size.MinX + piece.Size.MaxX) / 2 + du, -face.HalfWidth, face.HalfWidth);
        var raw = SnapRect.Centered(middle, placed.Pose.Y + (piece.Size.MinY + piece.Size.MaxY) / 2 + dv, piece.Size.Width, piece.Size.Height);
        var fitted = WallFaces.Fit(face, raw, floorY);
        var rect = fitted ?? raw;
        var problem = fitted == null ? AimProblem.TooTall
            : CoversWindow(face, rect, floorY, scene.Walls.Openings) ? AimProblem.CoversWindow
            : AimProblem.None;

        return placed with { Pose = WallFaces.PoseOn(face, rect, piece.Size), Guides = Array.Empty<SurfaceGuide>(), Problem = problem };
    }

    /// <summary>Whether the ray meets the piece's box at that pose, with a few centimeters to spare on every side.</summary>
    public static bool Meets(SurfaceRay ray, Pose pose, PieceSize size)
    {
        const double Spare = 0.05;

        var (ox, oy, oz) = Local(ray.X - pose.X, ray.Y - pose.Y, ray.Z - pose.Z, pose);
        var (dx, dy, dz) = Local(ray.DX, ray.DY, ray.DZ, pose);
        var (near, far) = (0.0, double.MaxValue);

        return Slab(ox, dx, size.MinX - Spare, size.MaxX + Spare, ref near, ref far)
            && Slab(oy, dy, size.MinY - Spare, size.MaxY + Spare, ref near, ref far)
            && Slab(oz, dz, size.MinZ - Spare, size.MaxZ + Spare, ref near, ref far);
    }

    /// <summary>A direction in the world as the piece sees it. Placed pieces turn about y and tip about x, never about z.</summary>
    private static (double X, double Y, double Z) Local(double x, double y, double z, Pose pose)
    {
        var (sinY, cosY) = Math.SinCos(pose.Ry * Math.PI / 180.0);
        var (sinX, cosX) = Math.SinCos(pose.Rx * Math.PI / 180.0);
        var (ax, az) = (x * cosY - z * sinY, x * sinY + z * cosY);

        return (ax, y * cosX + az * sinX, az * cosX - y * sinX);
    }

    private static bool Slab(double origin, double direction, double min, double max, ref double near, ref double far)
    {
        if (Math.Abs(direction) < 1e-12) return origin >= min && origin <= max;

        var (a, b) = ((min - origin) / direction, (max - origin) / direction);

        near = Math.Max(near, Math.Min(a, b));
        far = Math.Min(far, Math.Max(a, b));

        return near <= far;
    }

    /// <summary>The wall face a piece already hanging at that pose has its back to, or null when there is none.</summary>
    public static WallFace? FaceBehind(Pose pose, PieceSize size, WallSet walls)
    {
        WallFace? best = null;
        var bestGap = 0.1;

        foreach (var box in walls.Usable)
        {
            if (!WallFaces.IsInView(box, walls.FloorY)) continue;

            for (var side = 0; side < 4; side++)
            {
                var face = new WallFace(box, side);

                if (Math.Abs(Pose.Angle(pose.Ry - face.Ry + 180) - 180) > 5) continue;

                var (u, depth) = face.ToFlat(pose.X, pose.Z);
                var gap = Math.Abs(depth - WallFaces.Standoff - size.MaxZ);

                if (Math.Abs(u) > face.HalfWidth + 0.01 || gap >= bestGap) continue;

                (best, bestGap) = (face, gap);
            }
        }

        return best;
    }

    private static AimResult OnWall(SurfaceHit hit, WallFace face, AimPiece piece, AimScene scene, AimGrip grip, bool snap, SnapSettings settings, AimHold hold)
    {
        var floorY = scene.Walls.FloorY;
        var (u, _) = face.ToFlat(hit.Point.X, hit.Point.Z);
        var raw = SnapRect.Centered(u + grip.U, hit.Point.Y + grip.V, piece.Size.Width, piece.Size.Height);
        var kept = new AimHold(face, hold.Face == face ? hold.Wall : SnapHold.None, FloorHold.None);

        if (WallFaces.Fit(face, raw, floorY) is not { } fitted)
        {
            return new AimResult(Surface.Wall, hit.Map, WallFaces.PoseOn(face, raw, piece.Size), Array.Empty<SurfaceGuide>(), AimProblem.TooTall, kept);
        }

        var targets = new List<SnapTarget>();

        WallFaces.Neighbors(face, floorY, scene.Around, targets);

        var guides = new List<SurfaceGuide>();
        var rect = fitted;

        if (snap)
        {
            var snapped = SurfaceSnap.Snap(fitted, targets, settings, kept.Wall, true);

            // Lining up may push it past the floor or the top of the wall, so it is fitted again.
            rect = WallFaces.Fit(face, snapped.Rect, floorY) ?? fitted;
            kept = kept with { Wall = snapped.Hold };

            if (snapped.U is { } atU) guides.Add(Line(face, atU.Line, Math.Min(rect.MinV, atU.With.Rect.MinV), atU.Line, Math.Max(rect.MaxV, atU.With.Rect.MaxV)));
            if (snapped.V is { } atV && Math.Abs(rect.MinV - snapped.Rect.MinV) < 1e-9)
            {
                guides.Add(Line(face, Math.Min(rect.MinU, atV.With.Rect.MinU), atV.Line, Math.Max(rect.MaxU, atV.With.Rect.MaxU), atV.Line));
            }
        }

        var problem = CoversWindow(face, rect, floorY, scene.Walls.Openings) ? AimProblem.CoversWindow : AimProblem.None;

        return new AimResult(Surface.Wall, hit.Map, WallFaces.PoseOn(face, rect, piece.Size), guides, problem, kept);
    }

    private static AimResult OnFloor(SurfaceHit hit, AimPiece piece, AimScene scene, AimGrip grip, bool snap, SnapSettings settings, AimHold hold)
    {
        // A piece made for a wall may have its point in its middle, so it is raised to stand on its bottom.
        var y = hit.Point.Y - (piece.Type == SlotTypes.Wall ? piece.Size.MinY : 0);
        var raw = new Pose(hit.Point.X + grip.X, y, hit.Point.Z + grip.Z, 0, Pose.Angle(grip.Turn), 0);

        return Flat(Surface.Floor, hit, raw, piece.Size.Footprint, piece.Type != SlotTypes.Tabletop, hit.Point.Y, scene.Blocks, snap, settings, hold);
    }

    /// <summary>On a table or another piece. The height keys move it up or down from there, to reach a shelf below the top.</summary>
    private static AimResult OnTop(SurfaceHit hit, AimPiece piece, AimScene scene, AimGrip grip, bool snap, SnapSettings settings, AimHold hold)
    {
        var topY = hit.Point.Y;
        var y = Math.Max(scene.Walls.FloorY, topY + grip.V) - piece.Size.MinY;
        var raw = new Pose(hit.Point.X + grip.X, y, hit.Point.Z + grip.Z, 0, Pose.Angle(grip.Turn), 0);
        var placed = Flat(Surface.Floor, hit, raw, piece.Size.Footprint, false, topY, FurnitureTops.Beside(scene, topY), snap, settings, hold);

        return placed with { TopY = topY };
    }

    private static AimResult? OnCeiling(SurfaceHit under, AimPiece piece, AimScene scene, AimGrip grip, bool snap, SnapSettings settings, AimHold hold)
    {
        if (scene.CeilingY is not { } ceilingY) return null;

        var tilt = piece.CeilingTilt;
        var raw = Ceiling.PoseAt(under.Point.X + grip.X, under.Point.Z + grip.Z, ceilingY, piece.Size, grip.Turn, tilt);
        var walls = new List<Block>();

        foreach (var block in scene.Blocks)
        {
            if (block.IsWall) walls.Add(block);
        }

        return Flat(Surface.Ceiling, under, raw, piece.Size.Tilted(tilt).Footprint, false, ceilingY, walls, snap, settings, hold);
    }

    private static AimResult Flat(Surface surface, SurfaceHit hit, Pose raw, Footprint footprint, bool canFaceWall, double guideY, IReadOnlyList<Block> blocks, bool snap, SnapSettings settings, AimHold hold)
    {
        if (!snap) return new AimResult(surface, hit.Map, raw, Array.Empty<SurfaceGuide>(), AimProblem.None, AimHold.None);

        var snapped = Align.Snap(raw, footprint, canFaceWall, blocks, settings, hold.Floor);
        var guides = new List<SurfaceGuide>();

        foreach (var guide in new[] { snapped.WallGuide, snapped.GuideX, snapped.GuideZ })
        {
            if (guide is { } line) guides.Add(SurfaceGuide.OnFloor(line, guideY) with { Outward = (0, surface == Surface.Ceiling ? -1 : 1, 0) });
        }

        return new AimResult(surface, hit.Map, snapped.Pose, guides, AimProblem.None, new AimHold(null, SnapHold.None, snapped.Hold));
    }

    private static bool CoversWindow(WallFace face, SnapRect rect, double floorY, IReadOnlyList<PlacedPiece> openings)
    {
        if (openings.Count == 0) return false;

        var targets = new List<SnapTarget>();

        WallFaces.Neighbors(face, floorY, openings, targets);

        foreach (var target in targets)
        {
            if (target.Kind == SnapKind.Opening && rect.OverlapOn(0, target.Rect) > Align.Tolerance && rect.OverlapOn(1, target.Rect) > Align.Tolerance) return true;
        }

        return false;
    }

    private static SurfaceGuide Line(WallFace face, double u1, double v1, double u2, double v2)
    {
        var (x1, z1) = face.ToWorld(u1, 0);
        var (x2, z2) = face.ToWorld(u2, 0);
        var (nx, nz) = face.Normal;

        return new SurfaceGuide((x1, v1, z1), (x2, v2, z2), (nx, 0, nz));
    }
}
