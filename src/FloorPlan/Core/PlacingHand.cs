using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>
/// A piece from a package, or one being moved, held at the mouse until it is placed on a wall, the floor or the ceiling.
/// The outline and the click both use <see cref="Last"/>, so the piece lands where the outline was.
/// </summary>
/// <remarks>
/// A key press moves the piece exactly one step and nothing lines up again until the mouse really moves, because lining up
/// would pull it straight back.
/// </remarks>
public sealed class PlacingHand
{
    /// <summary>The mouse has moved once its ray turned more than this, about ten pixels.</summary>
    private const double StillTurn = 0.01;

    /// <summary>The camera has moved once it is this far from where it was, in meters.</summary>
    private const double StillMove = 0.05;

    /// <summary>How far the height keys can take a piece from the usual ceiling height, in meters.</summary>
    public const double MaxLift = 1.5;

    private AimGrip _grip;
    private AimHold _hold;
    private Aimed? _aimed;
    private bool _isPinned;

    public PlacingHand(AimPiece piece, SnapSettings snapping, double lift = 0)
    {
        Piece = piece;
        Snapping = snapping;
        Lift = Math.Clamp(lift, -MaxLift, MaxLift);
    }

    public AimPiece Piece { get; }

    public SnapSettings Snapping { get; set; }

    /// <summary>Where the piece would go now, or null when the mouse is on nothing it may go on.</summary>
    public AimResult? Last { get; private set; }

    /// <summary>How far the height keys moved the ceiling up or down, to keep for the next piece on this floor.</summary>
    public double Lift { get; private set; }

    /// <summary>Points the piece with the mouse. A piece just moved with a key stays put until the mouse moves.</summary>
    public AimResult? Aim(SurfaceRay ray, SurfaceHit? floor, AimScene scene, bool snap)
    {
        if (_isPinned && _aimed is { } before && before.Scene.Map == scene.Map && IsStill(before.Ray, ray)) return Last;

        _isPinned = false;

        var aimed = new Aimed(ray, floor, scene);
        var result = At(aimed, snap);

        // What the keys added belongs to the wall or floor it was added on.
        if (HasOffset && result != null && Last != null && (result.Surface != Last.Surface || result.Hold.Face != Last.Hold.Face))
        {
            _grip = _grip with { U = 0, V = 0, X = 0, Z = 0 };
            result = At(aimed, snap);
        }

        return Keep(aimed, result);
    }

    /// <summary>Moves a piece on a wall or ceiling one step up (1) or down (-1). False when it can't: a piece on the floor stays on it.</summary>
    public bool Raise(int direction, int step = Nudge.DefaultStep)
    {
        if (Last is not { Surface: not Surface.Floor } last || _aimed is not { } aimed) return false;

        var distance = Math.Sign(direction) * Nudge.Distances[Nudge.ClampStep(step)];

        if (last.Surface == Surface.Ceiling)
        {
            Lift = Math.Clamp(Lift + distance, -MaxLift, MaxLift);

            return HoldAt(last, aimed);
        }

        if (aimed.Scene.Walls.Hit(aimed.Ray, aimed.Scene.Map, last.Hold.Face, true) is not { } hit) return false;

        var (u, v) = SurfaceAim.GrabOn(hit, last.Pose, Piece.Size);

        _grip = _grip with { U = u, V = v + distance };

        return Pin(aimed);
    }

    /// <summary>Turns a piece on the floor or ceiling one step right (1) or left (-1). False on a wall, where it always faces the room.</summary>
    public bool Turn(int direction, int step = Nudge.DefaultStep)
    {
        if (Last is not { Surface: not Surface.Wall } last || _aimed is not { } aimed) return false;

        var turned = Pose.Angle(last.Pose.Ry + Math.Sign(direction) * Nudge.Turns[Nudge.ClampStep(step)]);

        return HoldAt(last with { Pose = last.Pose with { Ry = turned } }, aimed);
    }

    /// <summary>Sends the piece up to the ceiling, or back down. False when it can't choose.</summary>
    public bool SwitchCeiling()
    {
        if (!Piece.Surfaces.Has(Surface.Ceiling) || (Piece.Surfaces & (SurfaceSet.Floor | SurfaceSet.Wall)) == 0) return false;

        _grip = new AimGrip(0, 0, 0, 0, _grip.Turn, !_grip.OnCeiling);
        _hold = AimHold.None;
        _isPinned = false;
        Last = null;

        return true;
    }

    /// <summary>Whether a piece at that place reaches into another one.</summary>
    public static bool Overlaps(Pose pose, PieceSize size, IReadOnlyList<PlacedPiece> around)
    {
        var area = Align.Outline(pose, size);
        var tilted = size.Tilted(pose.Rx, pose.Rz);

        for (var i = 0; i < around.Count; i++)
        {
            var other = around[i];

            if (other.IsOpening) continue;

            var otherTilted = other.Size.Tilted(other.Pose.Rx, other.Pose.Rz);
            var shared = Math.Min(pose.Y + tilted.MaxY, other.Pose.Y + otherTilted.MaxY) - Math.Max(pose.Y + tilted.MinY, other.Pose.Y + otherTilted.MinY);

            if (shared <= FloorCheck.Slack) continue;

            var (x, z) = Align.Overlaps(area, Align.Outline(other.Pose, other.Size));

            if (x > FloorCheck.Slack && z > FloorCheck.Slack) return true;
        }

        return false;
    }

    private bool HasOffset => _grip.U != 0 || _grip.V != 0 || _grip.X != 0 || _grip.Z != 0;

    /// <summary>Keeps the piece at that place on the floor plan, with its turn, whatever it had lined up with.</summary>
    private bool HoldAt(AimResult place, Aimed aimed)
    {
        if (aimed.Floor is not { } floor) return false;

        _grip = _grip with { X = place.Pose.X - floor.Point.X, Z = place.Pose.Z - floor.Point.Z, Turn = place.Pose.Ry };

        return Pin(aimed);
    }

    private bool Pin(Aimed aimed)
    {
        var result = At(aimed, false);

        if (result == null) return false;

        Keep(aimed, result);
        _isPinned = true;

        return true;
    }

    private AimResult? At(Aimed aimed, bool snap)
    {
        var scene = aimed.Scene with { CeilingY = aimed.Scene.CeilingY + Lift };

        return SurfaceAim.At(aimed.Ray, aimed.Floor, Piece, scene, _grip, snap, Snapping, _hold);
    }

    private AimResult? Keep(Aimed aimed, AimResult? result)
    {
        _aimed = aimed;
        _hold = result?.Hold ?? AimHold.None;

        return Last = result;
    }

    private static bool IsStill(SurfaceRay a, SurfaceRay b)
    {
        var (mx, my, mz) = (a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        if (mx * mx + my * my + mz * mz > StillMove * StillMove) return false;

        var (cx, cy, cz) = (a.DY * b.DZ - a.DZ * b.DY, a.DZ * b.DX - a.DX * b.DZ, a.DX * b.DY - a.DY * b.DX);
        var lengths = (a.DX * a.DX + a.DY * a.DY + a.DZ * a.DZ) * (b.DX * b.DX + b.DY * b.DY + b.DZ * b.DZ);

        return cx * cx + cy * cy + cz * cz <= StillTurn * StillTurn * lengths;
    }

    private sealed record Aimed(SurfaceRay Ray, SurfaceHit? Floor, AimScene Scene);
}

/// <summary>What a piece from a package is placed among: the home's real furniture, its walls and its windows.</summary>
public static class PlacingScene
{
    /// <summary>A piece lower than this, like a rug, is walked and stood on, so nothing lines up with it on the floor.</summary>
    public const double Flat = 0.05;

    /// <param name="pieces">The furniture standing on that floor, without the piece in the hand.</param>
    /// <param name="held">The size of the piece in the hand. Only what stands lower than its top is in its way on the floor.</param>
    /// <param name="ceiling">How far the ceiling is over the floor.</param>
    public static AimScene Of(int map, WallSet walls, IReadOnlyList<FloorRect> wallAreas, IReadOnlyList<PlacedPiece> pieces, PieceSize held, double ceiling)
    {
        var around = new List<PlacedPiece>(pieces);
        var blocks = new List<Block>();

        around.AddRange(walls.Openings);

        foreach (var piece in pieces)
        {
            var tilted = piece.Size.Tilted(piece.Pose.Rx, piece.Pose.Rz);

            if (piece.Pose.Y + tilted.MaxY < walls.FloorY + Flat || piece.Pose.Y + tilted.MinY >= walls.FloorY + Math.Max(held.Height, Flat)) continue;

            blocks.Add(new Block(Align.Outline(piece.Pose, piece.Size), false));
        }

        foreach (var area in wallAreas) blocks.Add(new Block(area, true));

        return new AimScene(map, walls, around, blocks, walls.FloorY + ceiling);
    }
}
