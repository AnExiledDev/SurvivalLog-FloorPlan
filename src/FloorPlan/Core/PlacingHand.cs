using System;
using System.Collections.Generic;

namespace FloorPlan.Core;

/// <summary>How a piece is held when it is picked up: its turn in degrees, and whether it goes on the ceiling.</summary>
public readonly record struct HandStart(double Turn, bool OnCeiling);

/// <summary>
/// A piece from a package, or one being moved, held at the mouse until it is placed on a wall, the floor or the ceiling.
/// The outline and the click both use <see cref="Last"/>, so the piece lands where the outline was.
/// </summary>
/// <remarks>
/// Once it is set down (<see cref="IsSet"/>) it no longer follows the mouse, and the buttons and keys move it from where
/// it is. Before that, a key press moves the piece exactly one step and nothing lines up again until the mouse really
/// moves, because lining up would pull it straight back.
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
    private AimScene? _scene;
    private bool _isPinned;

    public PlacingHand(AimPiece piece, SnapSettings snapping, double lift = 0, HandStart start = default)
    {
        Piece = piece;
        Snapping = snapping;
        Lift = Math.Clamp(lift, -MaxLift, MaxLift);
        _grip = new AimGrip(0, 0, 0, 0, start.Turn, start.OnCeiling);
    }

    public AimPiece Piece { get; }

    public SnapSettings Snapping { get; set; }

    /// <summary>What the biggest step moves and turns.</summary>
    public BigStep Big { get; set; } = BigStep.Default;

    /// <summary>Where the piece would go now, or null when the mouse is on nothing it may go on.</summary>
    public AimResult? Last { get; private set; }

    /// <summary>How far the height keys moved the ceiling up or down, to keep for the next piece on this floor.</summary>
    public double Lift { get; private set; }

    /// <summary>Whether the piece is set down: it stays where it is until it is placed or set down somewhere else.</summary>
    public bool IsSet { get; private set; }

    /// <summary>How the piece is held now, to start the next one of its kind the same way.</summary>
    public HandStart Start => new(IsSet ? TurnNow : _grip.Turn, _grip.OnCeiling);

    /// <summary>Whether it can be turned now. On a wall it always faces the room.</summary>
    public bool CanTurn => Last is { Surface: not Surface.Wall };

    /// <summary>Whether it can go up and down now. On the floor it stays on the floor; on furniture it can be lowered to a shelf.</summary>
    public bool CanRaise => Last is { } last && MayRaise(last);

    /// <summary>Sets the piece down where the outline is. False when there is no outline.</summary>
    public bool SetDown()
    {
        if (Last == null) return false;

        return IsSet = true;
    }

    /// <summary>
    /// Sets the piece down where it stands already, for moving one that was placed before. False when the wall it hung
    /// on is gone; it then follows the mouse.
    /// </summary>
    public bool SetDownAt(Surface surface, Pose pose, AimScene scene)
    {
        WallFace? face = null;

        if (surface == Surface.Wall)
        {
            face = SurfaceAim.FaceBehind(pose, Piece.Size, scene.Walls);

            if (face == null) return false;
        }

        if (surface == Surface.Ceiling && scene.CeilingY is { } ceiling)
        {
            Lift = Math.Clamp(pose.Y - Ceiling.PoseAt(pose.X, pose.Z, ceiling, Piece.Size, pose.Ry, pose.Rx).Y, -MaxLift, MaxLift);
        }

        _scene = scene;
        _grip = new AimGrip(0, 0, 0, 0, surface == Surface.Wall ? 0 : pose.Ry, surface == Surface.Ceiling);
        Last = new AimResult(surface, scene.Map, pose, Array.Empty<SurfaceGuide>(), AimProblem.None, new AimHold(face, SnapHold.None, FloorHold.None))
        {
            TopY = surface == Surface.Floor && (Piece.Surfaces & SurfaceSet.Top) != 0 && FurnitureTops.IsRaised(pose.Y + Piece.Size.MinY, scene.Walls.FloorY)
                ? pose.Y + Piece.Size.MinY
                : null,
        };

        return IsSet = true;
    }

    /// <summary>Lets the piece follow the mouse again.</summary>
    public void PickUp()
    {
        if (!IsSet) return;

        IsSet = false;
        _isPinned = false;
        _grip = _grip with { U = 0, V = 0, X = 0, Z = 0, Turn = TurnNow };
    }

    /// <summary>
    /// Moves the piece one step, the way the camera sees it. One that still follows the mouse is set down first. On a
    /// wall it stays on the wall, so forward and back go up and down. False when it is nowhere or can't go that way.
    /// </summary>
    public bool Move(NudgeDirection direction, int step, double cameraForwardX, double cameraForwardZ)
    {
        if ((!IsSet && !SetDown()) || Last is not { } last || _scene is not { } scene) return false;

        var distance = Big.MoveFor(step);

        if (last.Surface == Surface.Wall)
        {
            if (last.Hold.Face is not { } face) return false;

            var (wx, wy, wz) = Nudge.OnWallBy(direction, distance, last.Pose.Ry, cameraForwardX, cameraForwardZ);
            var (alongX, alongZ) = face.Along;

            return Change(SurfaceAim.AlongWall(last, face, Piece, scene, wx * alongX + wz * alongZ, wy));
        }

        var (dx, dy, dz) = Nudge.DeltaBy(direction, distance, cameraForwardX, cameraForwardZ);

        if (dy != 0)
        {
            if (!MayRaise(last)) return false;

            if (last.TopY != null)
            {
                dy = Math.Max(scene.Walls.FloorY - Piece.Size.MinY, last.Pose.Y + dy) - last.Pose.Y;
            }
            else
            {
                var before = Lift;

                Lift = Math.Clamp(Lift + dy, -MaxLift, MaxLift);
                dy = Lift - before;
            }
        }

        return Change(last with { Pose = last.Pose with { X = last.Pose.X + dx, Y = last.Pose.Y + dy, Z = last.Pose.Z + dz }, Guides = Array.Empty<SurfaceGuide>() });
    }

    /// <summary>Whether the ray meets the piece where it is set down. A small piece is easier to hit than it looks.</summary>
    public bool IsHit(SurfaceRay ray) => IsSet && Last is { } last && SurfaceAim.Meets(ray, last.Pose, Piece.Size);

    private bool Change(AimResult to)
    {
        if (to.Pose == Last?.Pose) return false;

        Last = to;

        return true;
    }

    /// <summary>Points the piece with the mouse. A piece just moved with a key stays put until the mouse moves.</summary>
    public AimResult? Aim(SurfaceRay ray, SurfaceHit? floor, AimScene scene, bool snap)
    {
        if (IsSet) return Last;
        if (_isPinned && _aimed is { } before && before.Scene.Map == scene.Map && IsStill(before.Ray, ray)) return Last;

        _isPinned = false;

        var aimed = new Aimed(ray, floor, scene);
        var result = At(aimed, snap);

        // What the keys added belongs to the wall, floor or furniture it was added on.
        if (HasOffset && result != null && Last != null && (result.Surface != Last.Surface || result.Hold.Face != Last.Hold.Face || result.TopY != Last.TopY))
        {
            _grip = _grip with { U = 0, V = 0, X = 0, Z = 0 };
            result = At(aimed, snap);
        }

        return Keep(aimed, result);
    }

    /// <summary>Moves a piece on a wall, ceiling or furniture one step up (1) or down (-1). False when it can't: a piece on the floor stays on it.</summary>
    public bool Raise(int direction, int step = Nudge.DefaultStep)
    {
        if (IsSet) return Move(direction > 0 ? NudgeDirection.Up : NudgeDirection.Down, step, 0, 1);
        if (Last is not { } last || !MayRaise(last) || _aimed is not { } aimed) return false;

        var distance = Math.Sign(direction) * Big.MoveFor(step);

        if (last.TopY is { } topY)
        {
            _grip = _grip with { V = Math.Max(aimed.Scene.Walls.FloorY - topY, _grip.V + distance) };

            return HoldAt(last, aimed);
        }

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
        if (Last is not { Surface: not Surface.Wall } last) return false;

        var turned = Big.TurnFrom(last.Pose.Ry, direction, step);

        if (IsSet) return Change(last with { Pose = last.Pose with { Ry = turned }, Guides = Array.Empty<SurfaceGuide>() });
        if (_aimed is not { } aimed) return false;

        return HoldAt(last with { Pose = last.Pose with { Ry = turned } }, aimed);
    }

    /// <summary>Sends the piece up to the ceiling, or back down. False when it can't choose.</summary>
    public bool SwitchCeiling()
    {
        if (!Piece.Surfaces.Has(Surface.Ceiling) || (Piece.Surfaces & (SurfaceSet.Floor | SurfaceSet.Wall)) == 0) return false;

        _grip = new AimGrip(0, 0, 0, 0, _grip.Turn, !_grip.OnCeiling);
        _hold = AimHold.None;
        _isPinned = false;
        IsSet = false;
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

    private static bool MayRaise(AimResult place) => place.Surface != Surface.Floor || place.TopY != null;

    /// <summary>The turn the piece shows. A wall turns the piece itself, so there it is the turn from before.</summary>
    private double TurnNow => Last is { Surface: not Surface.Wall } last ? last.Pose.Ry : _grip.Turn;

    private bool HasOffset => _grip.U != 0 || _grip.V != 0 || _grip.X != 0 || _grip.Z != 0;

    /// <summary>Keeps the piece at that place on the floor plan, with its turn, whatever it had lined up with.</summary>
    private bool HoldAt(AimResult place, Aimed aimed)
    {
        // On furniture the mouse is on its top, not on the floor behind it.
        if ((place.TopY != null ? FurnitureTops.Hit(aimed.Ray, Piece, aimed.Scene) : aimed.Floor) is not { } under) return false;

        _grip = _grip with { X = place.Pose.X - under.Point.X, Z = place.Pose.Z - under.Point.Z, Turn = place.Pose.Ry };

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
        _scene = aimed.Scene;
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
