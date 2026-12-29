using System.Collections.Generic;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// A piece placed freely gets a spot of its own, and the spot's name carries where it is, so a save keeps it without a
/// file of our own. A name must read back as exactly what was written, and anything else must be refused quietly.
/// </summary>
public class FreeSpotNameTests
{
    private static FreeSpot OnFloor(double x, double y, double z, double ry = 0) =>
        new(Homes.Student.Key, SlotTypes.Small, Floors.Ground, Surface.Floor, new Pose(x, y, z, 0, ry, 0));

    [Fact]
    public void A_name_reads_back_as_exactly_the_spot_written_after_rounding()
    {
        var spot = new FreeSpot(Homes.Veteran.Key, SlotTypes.Wall, Floors.Upstairs, Surface.Ceiling, new Pose(1.234, 2.711, -2.346, 269.6, 89.6, 3), 2);
        var name = FreeSpotName.Write(spot);
        var read = FreeSpotName.Read(name);

        Assert.Equal(FreeSpotName.Rounded(spot), read);
        Assert.Equal(new Pose(1.23, 2.71, -2.35, 270, 90, 0), read!.Pose);
        Assert.Equal(2, read.Copy);
        Assert.StartsWith(FreeSpotName.Marker, name);
    }

    [Fact]
    public void Every_home_type_floor_and_surface_survives_the_name()
    {
        foreach (var home in Homes.All)
        {
            for (var type = SlotTypes.Small; type <= SlotTypes.Bed; type++)
            {
                foreach (var map in new[] { Floors.Ground, Floors.Basement, Floors.Upstairs })
                {
                    foreach (var surface in new[] { Surface.Floor, Surface.Wall, Surface.Ceiling })
                    {
                        var spot = new FreeSpot(home.Key, type, map, surface, new Pose(-12.345, 0.5, 7.891, 0, 181, 0));

                        Assert.Equal(FreeSpotName.Rounded(spot), FreeSpotName.Read(FreeSpotName.Write(spot)));
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    [InlineData(45)]
    public void Rounding_a_wall_piece_never_moves_it_into_the_wall(double ry)
    {
        var pose = new Pose(1.23456, 1.5, -4.56789, 0, ry, 0);
        var rounded = FreeSpotName.Rounded(new FreeSpot(Homes.Student.Key, SlotTypes.Wall, Floors.Ground, Surface.Wall, pose)).Pose;
        var radians = ry * System.Math.PI / 180.0;

        // Out from the wall is the piece's front, its own minus z.
        var outward = (rounded.X - pose.X) * -System.Math.Sin(radians) + (rounded.Z - pose.Z) * -System.Math.Cos(radians);

        Assert.True(outward >= -1e-9, $"moved {outward} m toward the wall");
    }

    [Fact]
    public void Rounding_a_ceiling_piece_never_moves_it_up_into_the_ceiling()
    {
        var rounded = FreeSpotName.Rounded(new FreeSpot(Homes.Student.Key, SlotTypes.Small, Floors.Ground, Surface.Ceiling, new Pose(0, 2.4567, 0, 0, 0, 0)));

        Assert.Equal(2.45, rounded.Pose.Y, 9);
    }

    [Fact]
    public void Two_pieces_at_the_same_rounded_place_get_different_names()
    {
        var taken = new HashSet<string>();
        var first = FreeSpotName.NewName(OnFloor(1.001, 0, 2), taken.Contains)!;

        taken.Add(first);

        var second = FreeSpotName.NewName(OnFloor(1.002, 0, 2), taken.Contains)!;

        Assert.NotEqual(first, second);
        Assert.Equal(1, FreeSpotName.Read(second)!.Copy);
    }

    [Fact]
    public void A_free_spot_name_is_never_taken_for_a_numbered_new_spot()
    {
        var name = FreeSpotName.Write(OnFloor(1, 0, 2));
        var layout = new FloorLayout(Homes.Student, new[] { new EditedSpot(name, true, SlotTypes.Small, Floors.Ground, 0, default) });

        Assert.False(name.StartsWith(FloorLayout.NewNamePrefix, System.StringComparison.Ordinal));
        Assert.Equal("FloorPlan_student_01", layout.Add(SlotTypes.Small, Floors.Ground, 1, default));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Slot_Small_01")]
    [InlineData("FloorPlan_student_01")]
    [InlineData("FloorPlan_student_f1_1_0_123_0_m235_90")]
    [InlineData("FloorPlanPiece_")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_m235_90_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_m235_90_0_0_0")]
    [InlineData("FloorPlanPiece_nobody_1_1_f_123_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_8_1_f_123_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_5_f_123_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_x_123_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_0123_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_m0_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_-235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_m235_360_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_123_0_m235_90_0_1000")]
    [InlineData("FloorPlanPiece_student_1_1_f_99999999999999999999_0_m235_90_0_0")]
    [InlineData("FloorPlanPiece_student_1_1_f_1.5_0_m235_90_0_0")]
    public void A_name_of_another_kind_or_changed_by_hand_is_refused(string? name)
    {
        Assert.Null(FreeSpotName.Read(name));
        Assert.False(FreeSpotName.IsFree(name));
    }

    [Fact]
    public void A_name_as_written_is_read()
    {
        Assert.NotNull(FreeSpotName.Read("FloorPlanPiece_student_1_1_f_123_0_m235_90_0_0"));
    }
}
