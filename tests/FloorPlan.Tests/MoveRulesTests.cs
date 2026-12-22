using FloorPlan.Core;
using Xunit;

namespace FloorPlan.Tests;

public class MoveRulesTests
{
    private const string Spot = "HomeBuildingPos09";

    private static bool MayPlace(int spotType, int pieceType, string spot = Spot, bool gameSays = false, bool isRoomAllowed = true, bool isAnySpot = false, int configId = 1) =>
        MoveRules.MayPlace(gameSays, spot, spotType, configId, pieceType, isRoomAllowed, isAnySpot);

    [Fact]
    public void WithAnySpotOffTheGameDecidesForFurnitureThatHasASpotType()
    {
        Assert.True(MayPlace(SlotTypes.Small, SlotTypes.Small, gameSays: true));
        Assert.False(MayPlace(SlotTypes.Small, SlotTypes.Large));
        Assert.False(MayPlace(SlotTypes.Small, SlotTypes.Small, isRoomAllowed: false));
    }

    [Theory]
    [InlineData(SlotTypes.Small, SlotTypes.Large)]
    [InlineData(SlotTypes.Wall, SlotTypes.Bed)]
    [InlineData(SlotTypes.ExtraLarge, SlotTypes.Tabletop)]
    public void AnySpotAllowsAnotherTypeAndRoom(int spotType, int pieceType) =>
        Assert.True(MayPlace(spotType, pieceType, isRoomAllowed: false, isAnySpot: true));

    [Fact]
    public void FurnitureWithoutASpotTypeGoesOnAnySpotInARoomItIsAllowedIn()
    {
        Assert.True(MayPlace(SlotTypes.Wall, 0));
        Assert.False(MayPlace(SlotTypes.Wall, 0, isRoomAllowed: false));
        Assert.True(MayPlace(SlotTypes.Wall, 0, isRoomAllowed: false, isAnySpot: true));
    }

    [Fact]
    public void APlaceThatIsNoSpotIsRefusedEvenWhenTheGameCallsItAMatch() =>
        Assert.False(MayPlace(0, 0, "Veterans_After_100", gameSays: true, isAnySpot: true));

    [Theory]
    [InlineData(SlotTypes.Door)]
    [InlineData(SlotTypes.Window)]
    [InlineData(SlotTypes.Defense)]
    public void DoorsWindowsAndDefensesKeepTheirOwnSpots(int type)
    {
        Assert.False(MayPlace(SlotTypes.Large, type, isAnySpot: true));
        Assert.False(MayPlace(type, SlotTypes.Large, isAnySpot: true));
        Assert.False(MayPlace(type, 0, isAnySpot: true));
        Assert.True(MayPlace(type, type, gameSays: true, isAnySpot: true));
    }

    [Fact]
    public void SpotsOnTopOfFurnitureKeepTheGamesRules()
    {
        Assert.False(MayPlace(SlotTypes.Tabletop, SlotTypes.Small, Spot + "/12:1", isAnySpot: true));
        Assert.True(MayPlace(SlotTypes.Tabletop, SlotTypes.Tabletop, Spot + "/12:1", gameSays: true));
    }

    [Fact]
    public void StairsStayPutOnEverySettingEvenThoughSomeHaveAMoveButton() => Assert.False(MayPlace(SlotTypes.Large, 0, isAnySpot: true, configId: 80055));

    [Theory]
    [InlineData(358, 0, true)] // junk pile
    [InlineData(333, 0, true)] // oil barrel
    [InlineData(916, 0, true)] // floor lamp
    [InlineData(90678, SlotTypes.Large, true)] // crate
    [InlineData(211, SlotTypes.Door, false)]
    [InlineData(212, SlotTypes.Window, false)]
    [InlineData(879, 0, false)] // stairs
    [InlineData(90299, SlotTypes.Large, false)] // basement entrance
    [InlineData(90617, 0, false)] // gate
    [InlineData(71005, 0, false)] // missile truck
    public void FixturesThatArePartOfTheBuildingStayPut(int configId, int pieceType, bool isMovable) =>
        Assert.Equal(isMovable, MoveRules.IsMovable(configId, pieceType));

    [Theory]
    [InlineData(0, true, true)] // a wall lamp: it has a Move button, but the game has no spot for it
    [InlineData(0, false, true)] // a junk pile
    [InlineData(SlotTypes.Large, false, true)] // a crate
    [InlineData(SlotTypes.Large, true, false)]
    public void FurnitureTheGameCantMoveGoesBackBeforeTheModIsRemoved(int pieceType, bool hasMoveButton, bool goesBack) =>
        Assert.Equal(goesBack, MoveRules.NeedsFirstPlace(pieceType, hasMoveButton));

    [Fact]
    public void FurnitureWithoutASpotTypeFollowsItsSpotAndLeavesADeletedOne()
    {
        var at = new Pose(1, 0, 1, 0, 0, 0);
        var moved = new PlacedFurniture(1, Spot, 0, true, true, at, new Pose(2, 0, 1, 0, 0, 0));
        var deleted = new PlacedFurniture(2, LiveRowsName(), 0, false, false, at, null);

        var fixes = FurnitureFixes.Plan(new[] { moved, deleted }, true);

        Assert.Equal(new[] { new FurnitureFix(1, Spot, FixKind.Relocate), new FurnitureFix(2, LiveRowsName(), FixKind.Displace) }, fixes);
    }

    private static string LiveRowsName() => FloorLayout.NewNamePrefix + "1";
}
