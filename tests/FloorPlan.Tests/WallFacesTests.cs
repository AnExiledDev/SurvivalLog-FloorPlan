using System;
using System.Collections.Generic;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Finding the wall under the mouse and putting a piece on it. The walls here are boxes from a collider's bottom corners,
/// as the game gives them, so a wall at any angle works the same.
/// </summary>
public class WallFacesTests
{
    /// <summary>A 4 m wall along x, 0.2 m thick, from z 0 to 0.2, 2.5 m high.</summary>
    private static readonly WallBox Straight = WallBox.From(new WallPiece((0, 0), (4, 0), (4, 0.2), 0, 2.5));

    private static SurfaceHit? Aim(double x, double y, double z, double dx, double dy, double dz, IReadOnlyList<WallBox> boxes, WallFace? held = null, double floorY = 0) =>
        WallFaces.Hit(new SurfaceRay(x, y, z, dx, dy, dz), boxes, floorY, Floors.Ground, held);

    private static void Near((double X, double Z) expected, (double X, double Z) actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Z, actual.Z, 6);
    }

    [Fact]
    public void Each_side_of_a_wall_gives_the_face_looking_back_at_the_camera()
    {
        var front = Aim(2, 1.2, -3, 0, 0, 1, new[] { Straight })!.Value;
        var back = Aim(2, 1.2, 3, 0, 0, -1, new[] { Straight })!.Value;

        Assert.Equal(Surface.Wall, front.Surface);
        Near((0, -1), front.Face!.Value.Normal);
        Assert.Equal(0, front.Point.Z, 6);
        Assert.Equal(3, front.Distance, 6);

        Near((0, 1), back.Face!.Value.Normal);
        Assert.Equal(0.2, back.Point.Z, 6);
    }

    [Fact]
    public void Of_two_walls_the_ray_takes_the_nearer_one()
    {
        var far = WallBox.From(new WallPiece((0, 2), (4, 2), (4, 2.2), 0, 2.5));
        var boxes = new[] { far, Straight };

        Assert.Equal(Straight, Aim(2, 1.2, -3, 0, 0, 1, boxes)!.Value.Face!.Value.Box);
        Assert.Equal(far, Aim(2, 1.2, 5, 0, 0, -1, boxes)!.Value.Face!.Value.Box);
    }

    [Fact]
    public void A_ray_onto_a_wall_s_top_or_from_inside_it_finds_no_face()
    {
        Assert.Null(Aim(2, 5, 0.1, 0, -1, 0, new[] { Straight }));
        Assert.Null(Aim(2, 1, 0.1, 0, 0, 1, new[] { Straight }));
        Assert.Null(Aim(2, 1.2, -3, 0, 0, -1, new[] { Straight }));
    }

    [Fact]
    public void A_wall_of_another_floor_is_left_out()
    {
        // The floor above: its colliders stay on while the game hides it.
        var upstairs = WallBox.From(new WallPiece((0, 0), (4, 0), (4, 0.2), 3, 5.5));

        Assert.Null(Aim(2, 4, -3, 0, 0, 1, new[] { upstairs }, floorY: 0));
        Assert.NotNull(Aim(2, 4, -3, 0, 0, 1, new[] { upstairs }, floorY: 3));
    }

    [Fact]
    public void The_face_in_use_is_kept_past_a_corner_until_the_ray_is_more_than_its_reach_off_the_edge()
    {
        // A second wall meets the first at its right end and runs off toward the camera, its face looking at -x.
        var side = WallBox.From(new WallPiece((4, -3), (4, 0.2), (4.2, 0.2), 0, 2.5));
        var boxes = new[] { Straight, side };
        var held = Aim(2, 1.2, -3, 0, 0, 1, boxes)!.Value.Face;

        // Aimed 0.1 m past the first wall's end, the ray meets the second wall first.
        var fresh = Aim(3.5, 1.2, -3, 0.6, 0, 3, boxes)!.Value;
        var kept = Aim(3.5, 1.2, -3, 0.6, 0, 3, boxes, held)!.Value;
        var letGo = Aim(3.5, 1.2, -3, 0.8, 0, 3, boxes, held)!.Value;

        Near((-1, 0), fresh.Face!.Value.Normal);
        Assert.Equal(held, kept.Face);
        Assert.Equal(4.1, kept.Point.X, 6);

        // 0.3 m off the end is past the 0.15 m the face is kept for.
        Assert.NotEqual(held, letGo.Face);
    }

    [Fact]
    public void A_held_face_turned_away_from_the_camera_is_let_go()
    {
        var held = Aim(2, 1.2, -3, 0, 0, 1, new[] { Straight })!.Value.Face;
        var fromBehind = Aim(2, 1.2, 3, 0, 0, -1, new[] { Straight }, held)!.Value;

        Near((0, 1), fromBehind.Face!.Value.Normal);
    }

    [Fact]
    public void A_slanted_wall_is_found_and_a_piece_on_it_faces_straight_out()
    {
        var s = Math.Sqrt(0.5);
        var slanted = WallBox.From(new WallPiece((0, 0), (2, 2), (2 - 0.2 * s, 2 + 0.2 * s), 0, 2.5));
        var (mx, mz) = (slanted.MiddleX, slanted.MiddleZ);
        var hit = Aim(mx + 3 * s, 1.2, mz - 3 * s, -s, 0, s, new[] { slanted })!.Value;
        var face = hit.Face!.Value;

        Near((s, -s), face.Normal);
        Assert.Equal(315, face.Ry, 6);

        var size = PieceSize.OfType(SlotTypes.Wall);
        var pose = WallFaces.PoseOn(face, SnapRect.Centered(0, 1.2, size.Width, size.Height), size);
        var (fx, _, fz) = Quat.Of(pose).Rotate(0, 0, -1);

        Near((s, -s), (fx, fz));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_piece_s_front_its_own_minus_z_points_away_from_the_wall_on_every_face(int side)
    {
        var face = new WallFace(Straight, side);
        var size = PieceSize.OfType(SlotTypes.Wall);
        var pose = WallFaces.PoseOn(face, SnapRect.Centered(0, 1.2, size.Width, size.Height), size);
        var (fx, fy, fz) = Quat.Of(pose).Rotate(0, 0, -1);
        var (nx, nz) = face.Normal;

        Assert.Equal(1, fx * nx + fz * nz, 6);
        Assert.Equal(0, fy, 6);
    }

    [Fact]
    public void A_piece_s_back_sits_a_hair_out_from_the_face_wherever_its_point_is()
    {
        var face = new WallFace(Straight, 3);

        // One piece with its point at its back, one with its point in its middle.
        foreach (var size in new[] { new PieceSize(-0.4, 0, -0.3, 0.4, 0.5, 0), new PieceSize(-0.4, -0.25, -0.15, 0.4, 0.25, 0.15) })
        {
            var rect = new SnapRect(-0.4, 1.0, 0.4, 1.5);
            var pose = WallFaces.PoseOn(face, rect, size);
            var turn = Quat.Of(pose);
            var (nearest, lowest, leftmost) = (double.MaxValue, double.MaxValue, double.MaxValue);

            for (var corner = 0; corner < 8; corner++)
            {
                var (cx, cy, cz) = size.Corner(corner);
                var (rx, ry, rz) = turn.Rotate(cx, cy, cz);
                var (u, depth) = face.ToFlat(pose.X + rx, pose.Z + rz);

                nearest = Math.Min(nearest, depth);
                lowest = Math.Min(lowest, pose.Y + ry);
                leftmost = Math.Min(leftmost, u);
            }

            Assert.Equal(WallFaces.Standoff, nearest, 6);
            Assert.Equal(1.0, lowest, 6);
            Assert.Equal(-0.4, leftmost, 6);
        }
    }

    [Fact]
    public void A_low_railing_refuses_a_piece_that_would_hang_above_it()
    {
        var railing = new WallFace(WallBox.From(new WallPiece((0, 0), (4, 0), (4, 0.1), 0, 0.9)), 3);

        Assert.Null(WallFaces.Fit(railing, new SnapRect(0, 0.2, 0.5, 1.2), 0));

        var low = WallFaces.Fit(railing, new SnapRect(0, 0.6, 0.5, 1.0), 0)!.Value;

        Assert.Equal(0.9, low.MaxV, 9);
        Assert.Equal(0.5, low.MinV, 9);
    }

    [Fact]
    public void A_piece_on_a_wall_stays_clear_of_the_floor()
    {
        var fitted = WallFaces.Fit(new WallFace(Straight, 3), new SnapRect(0, -0.3, 0.5, 0.2), 0)!.Value;

        Assert.Equal(WallFaces.FloorClearance, fitted.MinV, 9);
    }

    [Fact]
    public void The_neighbors_are_the_wall_s_own_edges_and_what_stands_close_in_front_of_it()
    {
        var face = new WallFace(Straight, 3);
        var cabinet = new PieceSize(-0.5, 0, -0.3, 0.5, 0.9, 0.3);
        var around = new[]
        {
            // 0.6 m in front, then 1 m in front, then behind the wall.
            new PlacedPiece(new Pose(2.5, 0, -0.9, 0, 0, 0), cabinet, false),
            new PlacedPiece(new Pose(0.5, 0, -1.4, 0, 0, 0), cabinet, false),
            new PlacedPiece(new Pose(2.5, 0, 0.8, 0, 0, 0), cabinet, false),
            new PlacedPiece(new Pose(1, 0, -0.5, 0, 0, 0), new PieceSize(-0.5, 0, -0.5, 0.5, 2.2, 0.5), true),
        };
        var targets = new List<SnapTarget>();

        WallFaces.Neighbors(face, 0, around, targets);

        Assert.Equal(3, targets.Count);
        Assert.Equal(new SnapTarget(new SnapRect(-2, WallFaces.FloorClearance, 2, 2.5), SnapKind.Bounds), targets[0]);
        Assert.Equal(SnapKind.Piece, targets[1].Kind);
        Assert.Equal(0, targets[1].Rect.MinU, 6);
        Assert.Equal(1, targets[1].Rect.MaxU, 6);
        Assert.Equal(0.9, targets[1].Rect.MaxV, 6);
        Assert.Equal(SnapKind.Opening, targets[2].Kind);
    }

    [Fact]
    public void A_shelf_lines_up_with_the_top_and_side_of_a_cabinet_in_front_of_the_wall()
    {
        var face = new WallFace(Straight, 3);
        var cabinet = new PlacedPiece(new Pose(2.5, 0, -0.9, 0, 0, 0), new PieceSize(-0.5, 0, -0.3, 0.5, 0.9, 0.3), false);
        var targets = new List<SnapTarget>();

        WallFaces.Neighbors(face, 0, new[] { cabinet }, targets);

        var shelf = SurfaceSnap.Snap(new SnapRect(0.03, 0.95, 0.83, 1.25), targets, SnapSettings.Default, SnapHold.None, true);

        Assert.Equal(0, shelf.Rect.MinU, 6);
        Assert.Equal(0.9 + Align.SpotGap, shelf.Rect.MinV, 6);
        Assert.Equal(SnapKind.Piece, shelf.U!.Value.With.Kind);
        Assert.Equal(SnapKind.Piece, shelf.V!.Value.With.Kind);

        // A tall piece next to it takes the cabinet's top line.
        var tall = SurfaceSnap.Snap(new SnapRect(1.2, 0.3, 1.6, 0.95), targets, SnapSettings.Default, SnapHold.None, true);

        Assert.Equal(0.9, tall.Rect.MaxV, 6);
        Assert.Equal(0.9, tall.V!.Value.Line, 6);
    }
}
