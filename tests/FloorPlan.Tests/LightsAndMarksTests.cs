using System;
using System.Collections.Generic;
using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

/// <summary>
/// Lights get a Move button and go anywhere. Pieces other mods mark go where they say. Everything else keeps to the
/// normal spots, so a stove never ends up hanging from a ceiling.
/// </summary>
public class LightsAndMarksTests
{
    private static FreeSpot SpotOn(Surface surface, int type) =>
        new(Homes.Student.Key, type, Floors.Ground, surface, new Pose(1, 0, 1, 0, 0, 0));

    // The home lamps listed in the placing notes, with their model names from Config_Furniture. All have no spot type and use power.
    [Theory]
    [InlineData(916, "P_FloorLamp_004_S1_M01")]
    [InlineData(917, "P_Lamp_009_S1_M02")]
    [InlineData(918, "P_Lamp_004_S1_M01")]
    [InlineData(919, "P_WallLamp_001_S1_M02")]
    [InlineData(920, "P_WallLamp_001_S1_M01")]
    [InlineData(921, "P_Lamp_006_S1_M03")]
    [InlineData(80154, "P_WallLight_002_S1_M01")]
    [InlineData(80012, "P_WallLamp_001_S1_M02")]
    [InlineData(80013, "P_WallLamp_001_S1_M02")]
    [InlineData(80045, "P_WallLamp_001_S1_M02")]
    [InlineData(340, "P_WallLight_002_S1_M02")]
    [InlineData(370, "P_Lamp_004_S1_M01")]
    [InlineData(375, "P_Lamp_009_S1_M02")]
    [InlineData(90302, "P_WallLight_002_S1_M01")]
    [InlineData(90303, "P_WallLight_002_S1_M01")]
    [InlineData(90304, "P_WallLight_002_S1_M01")]
    public void Every_home_lamp_is_a_light_that_moves_and_goes_anywhere(int id, string resName)
    {
        var isLight = MoveRules.IsLight(0, true, resName);

        Assert.True(isLight);
        Assert.True(MoveRules.GetsMoveButton(id, 0, isLight, isMovingLights: true, isMovingFixtures: false));
        Assert.Equal(SurfaceSet.Any, MoveRules.FreeSurfaces(id, 0, isLight, null));
    }

    [Theory]
    [InlineData(374, false)]
    [InlineData(90019, false)]
    [InlineData(374, true)]
    public void A_nightstand_is_no_light_even_if_it_used_power(int id, bool isElectrical)
    {
        Assert.False(MoveRules.IsLight(0, isElectrical, "P_Nightstand_001_S1_M03"));
        Assert.False(MoveRules.GetsMoveButton(id, 0, false, isMovingLights: true, isMovingFixtures: false));
    }

    [Fact]
    public void A_light_needs_power_no_spot_type_and_the_capitalized_word()
    {
        Assert.False(MoveRules.IsLight(0, false, "P_Kerosenelamp_001"));

        // The Christmas tree in the game has Lights in its model name but uses no power.
        Assert.False(MoveRules.IsLight(0, false, "P_XmasM3D_TreeLightsDeco01_Broken"));

        Assert.False(MoveRules.IsLight(0, true, "P_Advertisinglight_001"));
        Assert.False(MoveRules.IsLight(SlotTypes.Large, true, "P_FloorLamp_004_S1_M01"));
        Assert.False(MoveRules.IsLight(0, true, null));
    }

    [Fact]
    public void Lights_lose_the_button_when_their_setting_is_off_and_other_fixtures_need_the_wider_setting()
    {
        Assert.False(MoveRules.GetsMoveButton(916, 0, true, isMovingLights: false, isMovingFixtures: false));
        Assert.False(MoveRules.GetsMoveButton(803, 0, false, isMovingLights: true, isMovingFixtures: false));
        Assert.True(MoveRules.GetsMoveButton(803, 0, false, isMovingLights: false, isMovingFixtures: true));
        Assert.False(MoveRules.GetsMoveButton(1, SlotTypes.Door, true, isMovingLights: true, isMovingFixtures: true));
    }

    // 803 is a gas stove with no spot type and no power, 801 a camp stove for tabletops, 9059 a gas stove for medium spots.
    [Theory]
    [InlineData(803, 0)]
    [InlineData(801, SlotTypes.Tabletop)]
    [InlineData(9059, SlotTypes.Medium)]
    public void A_stove_gets_no_free_placing(int id, int pieceType)
    {
        var surfaces = MoveRules.FreeSurfaces(id, pieceType, false, null);

        Assert.Equal(SurfaceSet.None, surfaces);

        foreach (var surface in new[] { Surface.Floor, Surface.Wall, Surface.Ceiling })
        {
            var type = MoveRules.FreeSpotType(pieceType, surface) ?? SlotTypes.Wall;

            Assert.False(MoveRules.MayPlaceFree(SpotOn(surface, type), pieceType, surfaces));
        }
    }

    [Fact]
    public void A_piece_made_for_wall_spots_goes_on_walls_only()
    {
        var surfaces = MoveRules.FreeSurfaces(9064, SlotTypes.Wall, false, null);

        Assert.Equal(SurfaceSet.Wall, surfaces);
        Assert.True(MoveRules.MayPlaceFree(SpotOn(Surface.Wall, SlotTypes.Wall), SlotTypes.Wall, surfaces));
        Assert.False(MoveRules.MayPlaceFree(SpotOn(Surface.Ceiling, SlotTypes.Wall), SlotTypes.Wall, surfaces));
    }

    [Fact]
    public void A_mark_decides_for_its_piece_but_never_for_doors()
    {
        Assert.Equal(SurfaceSet.Ceiling, MoveRules.FreeSurfaces(803, 0, false, SurfaceSet.Ceiling));
        Assert.Equal(SurfaceSet.Floor, MoveRules.FreeSurfaces(916, 0, true, SurfaceSet.Floor));
        Assert.Equal(SurfaceSet.None, MoveRules.FreeSurfaces(1, SlotTypes.Door, false, SurfaceSet.Any));
    }

    [Fact]
    public void A_spot_made_for_one_piece_must_have_the_type_its_piece_gets()
    {
        Assert.Equal(SlotTypes.Wall, MoveRules.FreeSpotType(0, Surface.Floor));
        Assert.Equal(SlotTypes.Wall, MoveRules.FreeSpotType(SlotTypes.Large, Surface.Ceiling));
        Assert.Equal(SlotTypes.Large, MoveRules.FreeSpotType(SlotTypes.Large, Surface.Floor));
        Assert.Null(MoveRules.FreeSpotType(SlotTypes.Door, Surface.Floor));

        // A cabinet's floor spot would pass the game's type check for any cabinet, but a lamp may not use it.
        Assert.False(MoveRules.MayPlaceFree(SpotOn(Surface.Floor, SlotTypes.Large), 0, SurfaceSet.Any));
        Assert.True(MoveRules.MayPlaceFree(SpotOn(Surface.Floor, SlotTypes.Wall), 0, SurfaceSet.Any));
    }

    [Fact]
    public void A_bad_mark_is_skipped_and_the_rest_are_kept()
    {
        var marks = new PieceMarks();
        var log = new List<string>();

        var added = marks.Read("Pictures", () => new Dictionary<int, string>
        {
            [70001] = "wall",
            [70002] = "wall+ceiling",
            [70003] = "sideways",
            [70004] = " Floor + roof ",
        }, log.Add);

        Assert.Equal(3, added);
        Assert.Equal(SurfaceSet.Wall, marks.Of(70001));
        Assert.Equal(SurfaceSet.Wall | SurfaceSet.Ceiling, marks.Of(70002));
        Assert.Null(marks.Of(70003));
        Assert.Equal(SurfaceSet.Floor, marks.Of(70004));
        Assert.Contains(log, line => line.Contains("70003") && line.Contains("no surface"));
        Assert.Contains(log, line => line.Contains("roof"));
    }

    [Fact]
    public void A_mod_whose_list_throws_adds_nothing_and_the_other_mods_keep_theirs()
    {
        var marks = new PieceMarks();
        var log = new List<string>();

        marks.Read("Pictures", () => new Dictionary<int, string> { [70001] = "wall" }, log.Add);

        var added = marks.Read("Broken", Throwing, log.Add);

        Assert.Equal(0, added);
        Assert.Null(marks.Of(70010));
        Assert.Equal(SurfaceSet.Wall, marks.Of(70001));
        Assert.Contains(log, line => line.StartsWith("Broken:"));

        static IEnumerable<KeyValuePair<int, string>> Throwing()
        {
            yield return new KeyValuePair<int, string>(70010, "any");

            throw new InvalidOperationException("broken list");
        }
    }

    [Fact]
    public void The_first_mod_to_mark_a_piece_keeps_it()
    {
        var marks = new PieceMarks();
        var log = new List<string>();

        marks.Read("First", () => new Dictionary<int, string> { [70001] = "wall" }, log.Add);
        marks.Read("Second", () => new Dictionary<int, string> { [70001] = "floor", [70002] = "floor" }, log.Add);

        Assert.Equal(SurfaceSet.Wall, marks.Of(70001));
        Assert.Equal(SurfaceSet.Floor, marks.Of(70002));
        Assert.Contains(log, line => line.Contains("Second") && line.Contains("First"));
    }
}
