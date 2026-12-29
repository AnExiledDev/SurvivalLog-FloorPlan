using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A piece's real size, tilt included. A piece made for a wall can hang from the ceiling on its back, and then the floor
/// under it is its height, not its depth, so outlines and checks must read the tilt.
/// </summary>
public class PieceSizeTests
{
    /// <summary>A wall shelf 2 m wide, 0.6 m high and 0.15 m deep, its point on its back.</summary>
    private static readonly PieceSize Shelf = PieceSize.OfType(SlotTypes.Wall);

    [Fact]
    public void An_empty_spot_s_size_matches_its_box_on_the_floor_plan()
    {
        var floor = FloorDump.FootprintOf(SlotTypes.Medium);

        Assert.Equal(floor, PieceSize.OfType(SlotTypes.Medium).Footprint);
        Assert.Equal(new Footprint(-1, -0.15, 1, 0), Shelf.Footprint);
    }

    [Fact]
    public void Hung_from_the_ceiling_on_its_back_a_wall_piece_is_as_deep_as_it_was_high()
    {
        var hung = Shelf.Tilted(Ceiling.WallPieceTilt);

        Assert.Equal(Shelf.Width, hung.Width, 9);
        Assert.Equal(Shelf.Depth, hung.Height, 9);
        Assert.Equal(Shelf.Height, hung.Depth, 9);

        // Its back, where its point is, is now its top.
        Assert.Equal(0, hung.MaxY, 9);
    }

    [Fact]
    public void An_upright_piece_is_left_as_it_is()
    {
        Assert.Equal(Shelf, Shelf.Tilted(0));
        Assert.Equal(Shelf, Shelf.Tilted(360));
    }

    [Fact]
    public void The_outline_on_the_floor_follows_the_tilt()
    {
        var upright = Align.Outline(new Pose(0, 2, 0, 0, 0, 0), Shelf);
        var hung = Align.Outline(new Pose(0, 2, 0, Ceiling.WallPieceTilt, 0, 0), Shelf);

        Assert.Equal(0.15, upright.MaxZ - upright.MinZ, 9);
        Assert.Equal(0.6, hung.MaxZ - hung.MinZ, 9);
        Assert.Equal(2, hung.MaxX - hung.MinX, 9);
    }

    [Fact]
    public void A_ceiling_piece_hangs_with_its_top_a_hair_under_the_ceiling()
    {
        var pose = Ceiling.PoseAt(1, -2, 2.6, Shelf, 90, Ceiling.WallPieceTilt);
        var top = pose.Y + Shelf.Tilted(pose.Rx).MaxY;

        Assert.Equal(2.6 - WallFaces.Standoff, top, 9);
        Assert.Equal(90, pose.Ry);
        Assert.Equal(270, pose.Rx);
    }

    [Fact]
    public void The_ceiling_is_as_high_as_most_walls_on_the_floor_in_view()
    {
        static WallBox Wall(double top) => WallBox.From(new WallPiece((0, 0), (4, 0), (4, 0.2), 0, top));

        // A low railing and a tall chimney don't move it, and walls of the floor above are left out.
        var boxes = new[] { Wall(2.6), Wall(0.9), Wall(2.6), Wall(6), WallBox.From(new WallPiece((0, 0), (4, 0), (4, 0.2), 3, 5.6)) };

        Assert.Equal(2.6, Ceiling.HeightOf(boxes, 0)!.Value, 9);
        Assert.Null(Ceiling.HeightOf(new WallBox[0], 0));
    }
}
