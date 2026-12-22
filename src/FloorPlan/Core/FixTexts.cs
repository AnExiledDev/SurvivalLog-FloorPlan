using ExiledToolkit.Kit;

namespace FloorPlan.Core;

/// <summary>The lines of the message after a furniture fix (FixReport).</summary>
public static class FixTexts
{
    public static readonly Phrase Relocated = new("{0} piece(s) of furniture moved with their spots.", "{0} 件家具已随家具槽位移动。");
    public static readonly Phrase Displaced = new("Furniture that no longer fits its spot: {0}.", "不再适合所在家具槽位的家具：{0}。");
    public static readonly Phrase Kept = new("{0} piece(s) of furniture couldn't be taken out and stayed where they were.", "{0} 件家具无法取出，留在原位。");

    /// <summary>Between the places in the Displaced line.</summary>
    public static readonly Phrase PlaceComma = new(", ", "，");

    /// <summary>Where displaced furniture went, in the order the line names them.</summary>
    public static readonly (Destination Where, Phrase Text)[] Places =
    {
        (Destination.Bank, new Phrase("{0} into Package Bank", "{0} 件存入包裹仓库")),
        (Destination.Yard, new Phrase("{0} to the yard", "{0} 件放到屋外空地")),
        (Destination.ShoppingBag, new Phrase("{0} into the shopping bags", "{0} 件放入购物袋")),
        (Destination.Backpack, new Phrase("{0} into your backpack", "{0} 件放入背包")),
        (Destination.Floor, new Phrase("{0} on the floor by the door", "{0} 件放在门口地上")),
        (Destination.FirstPlace, new Phrase("{0} back where it first stood", "{0} 件放回最初的位置")),
    };
}
