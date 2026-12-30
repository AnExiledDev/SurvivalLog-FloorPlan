using System.Collections.Generic;
using System.Globalization;
using ExiledToolkit.Kit;

namespace FloorPlan.Core;

/// <summary>The words the editor bar shows. Slot type names are the game's (Config_SlotType).</summary>
public static class Texts
{
    /// <summary>The notes an editor action leaves on the bar, by key.</summary>
    public static class Keys
    {
        public const string ClickToSelect = "clickToSelect";
        public const string ClickToPlace = "clickToPlace";
        public const string ClickToMove = "clickToMove";
        public const string ClickTheFloor = "clickTheFloor";
        public const string NotAFloor = "notAFloor";
        public const string SelectFirst = "selectFirst";
        public const string CannotEdit = "cannotEdit";
        public const string OnlySizes = "onlySizes";
        public const string Selected = "selected";
        public const string Added = "added";
        public const string Moved = "moved";
        public const string Turned = "turned";
        public const string Resized = "resized";
        public const string Deleted = "deleted";
        public const string Reset = "reset";
        public const string NothingToReset = "nothingToReset";
        public const string PackageBankSpot = "packageBankSpot";
        public const string UnknownSpot = "unknownSpot";
        public const string ResetEverything = "resetEverything";
        public const string NothingToResetAll = "nothingToResetAll";
        public const string Undone = "undone";
        public const string NothingToUndo = "nothingToUndo";
        public const string NotSaved = "notSaved";
        public const string Slid = "slid";
        public const string AlreadyTouching = "alreadyTouching";
        public const string NothingAhead = "nothingAhead";
        public const string AddedBeside = "addedBeside";
        public const string AlignClickSpot = "alignClickSpot";
        public const string AlignClickOther = "alignClickOther";
        public const string Aligned = "aligned";
        public const string NoProblems = "noProblems";
        public const string CheckFirst = "checkFirst";
        public const string ProblemShown = "problemShown";
        public const string SnapOn = "snapOn";
        public const string SnapOff = "snapOff";
        public const string OnLocked = "onLocked";
        public const string HomeFull = "homeFull";
        public const string Bought = "bought";
        public const string BuyFailed = "buyFailed";
        public const string BoughtStillLocked = "boughtStillLocked";
        public const string NotBuyable = "notBuyable";
        public const string PresetPicked = "presetPicked";
        public const string PresetLoaded = "presetLoaded";
        public const string PresetLoadedSome = "presetLoadedSome";
        public const string PresetCreated = "presetCreated";
        public const string PresetUpdated = "presetUpdated";
        public const string PresetNameBad = "presetNameBad";
        public const string PresetNameTaken = "presetNameTaken";
        public const string PresetPickFirst = "presetPickFirst";
        public const string PresetUnreadable = "presetUnreadable";
        public const string PresetNotSaved = "presetNotSaved";
        public const string Dragging = "dragging";
        public const string AddedOverlapping = "addedOverlapping";
        public const string MovedOverlapping = "movedOverlapping";
        public const string NothingToRedo = "nothingToRedo";
        public const string Redone = "redone";
        public const string HandMoved = "handMoved";
        public const string HandTurned = "handTurned";
        public const string PutBack = "putBack";
        public const string PutBackTaken = "putBackTaken";
        public const string PutBackBusy = "putBackBusy";
        public const string PutBackNoFirst = "putBackNoFirst";
        public const string PutBackFailed = "putBackFailed";
        public const string CantPlace = "cantPlace";
        public const string CoversWindow = "coversWindow";
        public const string TooTall = "tooTall";
        public const string PlaceHint = "placeHint";
        public const string PlacedOverlapping = "placedOverlapping";
        public const string PlacedNoStand = "placedNoStand";
        public const string CantReach = "cantReach";
        public const string WallFaces = "wallFaces";
    }

    public static readonly IReadOnlyDictionary<string, Phrase> Notes = new Dictionary<string, Phrase>
    {
        [Keys.ClickToSelect] = new("Click a spot to select it, or add a new one.", "点击一个家具槽位将其选中，或添加新的家具槽位。"),
        [Keys.ClickToPlace] = new("Click where the new spot goes.", "点击新家具槽位要放的位置。"),
        [Keys.ClickToMove] = new("Click where the spot goes.", "点击家具槽位的新位置。"),
        [Keys.ClickTheFloor] = new("Click where it goes, or Cancel.", "请点击要放的位置，或点「取消」。"),
        [Keys.NotAFloor] = new("That is not a floor of your home. Click the floor inside.", "那里不是家中的地面，请点击屋内地面。"),
        [Keys.SelectFirst] = new("Select a spot first.", "请先选中一个家具槽位。"),
        [Keys.CannotEdit] = new("Doors, windows, tower defense spots and extra large spots can't be changed.", "门、窗、塔防装置槽位和超大槽位无法更改。"),
        [Keys.OnlySizes] = new("Only small, medium and large spots change size.", "只有小、中、大家具槽位可以更改尺寸。"),
        [Keys.Selected] = new("Spot selected. To move it, click Move to. To nudge or turn it, open Fine tune.", "已选中家具槽位。要移动它，点「移到」；要微调或旋转它，打开「微调」。"),
        [Keys.Added] = new("Spot added.", "已添加家具槽位。"),
        [Keys.Moved] = new("Spot moved.", "已移动家具槽位。"),
        [Keys.Turned] = new("Spot turned.", "已旋转家具槽位。"),
        [Keys.Resized] = new("Size changed.", "已更改尺寸。"),
        [Keys.Deleted] = new("Spot deleted.", "已删除家具槽位。"),
        [Keys.Reset] = new("Spot reset to default.", "家具槽位已重置为默认。"),
        [Keys.NothingToReset] = new("This spot has no changes.", "这个家具槽位没有更改。"),
        [Keys.PackageBankSpot] = new("Package Bank added this spot, so Floor Plan can't change it.", "这个家具槽位是 Package Bank 添加的，Floor Plan 无法更改。"),
        [Keys.UnknownSpot] = new("Floor Plan can't change this spot.", "Floor Plan 无法更改这个家具槽位。"),
        [Keys.ResetEverything] = new("All spots in this home are back to default. Undo takes it back.", "这个家的所有家具槽位已重置为默认。点「撤销」可以恢复。"),
        [Keys.NothingToResetAll] = new("No spot in this home has changes.", "这个家的家具槽位都没有更改。"),
        [Keys.Undone] = new("Undone.", "已撤销。"),
        [Keys.NothingToUndo] = new("Nothing to undo.", "没有可撤销的操作。"),
        [Keys.NotSaved] = new("Could not save the layout file. See BepInEx/floor-plan.log.", "无法保存布局文件，详见 BepInEx/floor-plan.log。"),
        [Keys.Slid] = new("Spot slid until it touched.", "家具槽位已滑动到贴紧为止。"),
        [Keys.AlreadyTouching] = new("The spot already touches something on that side.", "家具槽位这一侧已经贴紧了。"),
        [Keys.NothingAhead] = new("There is nothing in that direction for the spot to slide up to.", "这个方向没有可以贴靠的东西。"),
        [Keys.AddedBeside] = new("New spot added beside the last one and selected. Press again to add another.", "已在旁边添加新的家具槽位并选中。再按一次可继续添加。"),
        [Keys.AlignClickSpot] = new("Click the spot to line it up with, or Cancel.", "点击要对齐的家具槽位，或点「取消」。"),
        [Keys.AlignClickOther] = new("Click a different spot to line it up with.", "请点击另一个家具槽位来对齐。"),
        [Keys.Aligned] = new("Spot lined up. It faces the same way and its edges are in line.", "家具槽位已对齐，朝向相同，边缘对齐。"),
        [Keys.NoProblems] = new("No problems found on this floor.", "这一层没有发现问题。"),
        [Keys.CheckFirst] = new("Click Check floor first.", "请先点「检查楼层」。"),
        [Keys.ProblemShown] = new("The spot with the problem is selected.", "已选中有问题的家具槽位。"),
        [Keys.SnapOn] = new("Snap is on: spots you add or move line up with walls and nearby spots.", "吸附已开启：添加或移动的家具槽位会与墙壁和附近的家具槽位对齐。"),
        [Keys.SnapOff] = new("Snap is off: spots go exactly where you click.", "吸附已关闭：家具槽位会放在点击的位置。"),
        [Keys.HomeFull] = new("This home already has 999 new spots, the most Floor Plan can add. Delete one to add another.", "这个家新增的家具槽位已达上限 999 个。删除一个后才能再添加。"),
        [Keys.OnLocked] = new("That would put the spot on top of a locked spot. Pick another place.", "这样会与一个未解锁的家具槽位重叠，请换个位置。"),
        [Keys.Bought] = new("Spot unlocked.", "家具槽位已解锁。"),
        [Keys.BuyFailed] = new("The unlock didn't go through. See BepInEx/floor-plan.log.", "解锁失败，详见 BepInEx/floor-plan.log。"),
        [Keys.BoughtStillLocked] = new("Talent learned, but the spot is still locked. See BepInEx/floor-plan.log.", "已学会天赋，但家具槽位仍未解锁，详见 BepInEx/floor-plan.log。"),
        [Keys.NotBuyable] = new("This spot can't be unlocked right now.", "这个家具槽位现在无法解锁。"),
        [Keys.PresetPicked] = new("Preset picked. Load sets your spots to match it. Update saves your spots into it.", "已选择预设。点「载入」按预设摆放家具槽位，点「更新」把当前的家具槽位存入预设。"),
        [Keys.PresetLoaded] = new("Preset loaded. Undo takes it back.", "已载入预设。点「撤销」可以恢复。"),
        [Keys.PresetLoadedSome] = new("Preset loaded, but some of its spots were left out because they would sit on a locked spot. Undo takes it back.", "已载入预设，但部分家具槽位会与未解锁的家具槽位重叠，已略过。点「撤销」可以恢复。"),
        [Keys.PresetCreated] = new("Preset saved from your current spots.", "已用当前的家具槽位保存预设。"),
        [Keys.PresetUpdated] = new("Preset updated with your current spots.", "已用当前的家具槽位更新预设。"),
        [Keys.PresetNameBad] = new("Type a name for the preset, up to 40 letters, without \\ / : * ? \" < > |.", "请输入预设名称，最多 40 个字，不能包含 \\ / : * ? \" < > |。"),
        [Keys.PresetNameTaken] = new("There is already a preset with that name. Pick it and click Update to save over it.", "已有同名预设。选中它后点「更新」即可覆盖。"),
        [Keys.PresetPickFirst] = new("Pick a preset first.", "请先选择一个预设。"),
        [Keys.PresetUnreadable] = new("Could not read that preset. See BepInEx/floor-plan.log.", "无法读取这个预设，详见 BepInEx/floor-plan.log。"),
        [Keys.PresetNotSaved] = new("Could not save the preset. See BepInEx/floor-plan.log.", "无法保存预设，详见 BepInEx/floor-plan.log。"),
        [Keys.Dragging] = new("Drag it where it goes and let go. Esc puts it back.", "拖到目标位置后松开。按 Esc 放回原处。"),
        [Keys.AddedOverlapping] = new("Spot added. It overlaps another spot, so their furniture may overlap too.", "已添加家具槽位。它与另一个家具槽位重叠，上面的家具也可能重叠。"),
        [Keys.MovedOverlapping] = new("Spot moved. It overlaps another spot, so their furniture may overlap too.", "已移动家具槽位。它与另一个家具槽位重叠，上面的家具也可能重叠。"),
        [Keys.NothingToRedo] = new("Nothing to redo.", "没有可重做的操作。"),
        [Keys.Redone] = new("Redone.", "已重做。"),
        [Keys.HandMoved] = new("The spot in your hand moved. Click to put it down.", "手中的家具槽位已移动。点击即可放下。"),
        [Keys.HandTurned] = new("The spot in your hand turned. Click to put it down.", "手中的家具槽位已旋转。点击即可放下。"),
        [Keys.PutBack] = new("Moved back to where it first stood.", "已移回最初的位置。"),
        [Keys.PutBackTaken] = new("Something else stands where this first stood.", "原来的位置已经放了别的东西。"),
        [Keys.PutBackBusy] = new("Someone is using it. Try again when they're done.", "有人正在使用它，等用完再试。"),
        [Keys.PutBackNoFirst] = new("This home has no first place for it.", "这个家里没有它原来的位置。"),
        [Keys.PutBackFailed] = new("It could not be moved back.", "无法把它移回原处。"),
        [Keys.CantPlace] = new("You can't place it there.", "不能放在那里。"),
        [Keys.CoversWindow] = new("A piece can't cover a window.", "家具不能挡住窗户。"),
        [Keys.TooTall] = new("It's too tall for this wall.", "它太高，这面墙放不下。"),
        [Keys.PlaceHint] = new("Click a wall, the floor or the ceiling to set it down, then click it again to place it. {0} Not every piece can go everywhere.", "点击墙面、地面或天花板放下它，再点一次即可放置。{0}并非每件家具都能放在所有地方。"),
        [Keys.PlacedOverlapping] = new("It overlaps other furniture.", "它与其他家具重叠。"),
        [Keys.PlacedNoStand] = new("There's nowhere to stand in front of it, so you may not be able to use it.", "它前面没有可以站的地方，可能无法使用。"),
        [Keys.CantReach] = new("You couldn't open it there. There's nowhere to stand in front of it.", "放在那里就打不开了，它前面没有可以站的地方。"),
        [Keys.WallFaces] = new("A spot on a wall always faces the room, so it can't be turned.", "墙上的家具槽位始终朝向房间，无法旋转。"),
    };

    /// <summary>What each kind of problem Check floor finds says about its spot.</summary>
    public static readonly IReadOnlyDictionary<ProblemKind, Phrase> ProblemNames = new Dictionary<ProblemKind, Phrase>
    {
        [ProblemKind.Overlap] = new("overlaps another spot", "与另一个家具槽位重叠"),
        [ProblemKind.InWall] = new("reaches into a wall", "伸进了墙里"),
        [ProblemKind.Doorway] = new("stands in a doorway", "挡住了门口"),
        [ProblemKind.Unreachable] = new("can't be walked up to", "人走不到它跟前"),
        [ProblemKind.CutOff] = new("is cut off from the other doors and stairs", "与其他门和楼梯之间的路被堵住了"),
        [ProblemKind.Narrow] = new("has a gap beside it too narrow to walk through", "旁边的空隙太窄，无法通过"),
    };

    public static readonly IReadOnlyDictionary<int, Phrase> SlotTypeNames = new Dictionary<int, Phrase>
    {
        [SlotTypes.Small] = new("Small", "小"),
        [SlotTypes.Medium] = new("Medium", "中"),
        [SlotTypes.Large] = new("Large", "大"),
        [SlotTypes.Wall] = new("Wall-Hanging", "挂壁"),
        [SlotTypes.Center] = new("Central", "中央"),
        [SlotTypes.Tabletop] = new("Tabletop", "桌上"),
        [SlotTypes.Bed] = new("Bed", "床"),
        [SlotTypes.Door] = new("Door", "门"),
        [SlotTypes.Window] = new("Window", "窗"),
        [SlotTypes.Defense] = new("Tower Defense Device", "塔防装置"),
        [SlotTypes.ExtraLarge] = new("Extra Large", "超大"),
    };

    public static readonly Phrase Title = new("Floor Plan", "户型规划");
    public static readonly Phrase OpenEditor = new("Edit spots", "编辑家具槽位");
    public static readonly Phrase CloseEditor = new("Done", "完成");
    public static readonly Phrase UnknownHome = new("Floor Plan doesn't support this character's home.", "户型规划不支持这个角色的家。");
    public static readonly Phrase AddNew = new("Add a spot", "添加家具槽位");
    public static readonly Phrase Selection = new("Selected spot", "选中的家具槽位");
    public static readonly Phrase NoneSelected = new("None selected", "未选中");
    public static readonly Phrase NewSpot = new("new", "新增");
    public static readonly Phrase ChangedSpot = new("changed", "已更改");
    public static readonly Phrase GameSpot = new("unchanged", "未更改");
    public static readonly Phrase Where = new("{0}, room {1}", "{0}，房间 {1}");
    public static readonly Phrase Position = new("x {0}  y {1}  z {2}", "x {0}  y {1}  z {2}");
    public static readonly Counted Turn = new(new("turned {0} degree", "旋转 {0} 度"), new("turned {0} degrees", "旋转 {0} 度"));
    public static readonly Phrase Step = new("Step", "步长");
    public static readonly Phrase Left = new("Left", "左");
    public static readonly Phrase Right = new("Right", "右");
    public static readonly Phrase Forward = new("Away", "远");
    public static readonly Phrase Back = new("Near", "近");
    public static readonly Phrase Up = new("Up", "上");
    public static readonly Phrase Down = new("Down", "下");
    public static readonly Phrase TurnLeft = new("Turn left", "左转");
    public static readonly Phrase TurnRight = new("Turn right", "右转");
    public static readonly Phrase MoveTo = new("Move to", "移到");
    public static readonly Phrase Cancel = new("Cancel", "取消");
    public static readonly Phrase Size = new("Size", "尺寸");
    public static readonly Phrase Delete = new("Delete", "删除");
    public static readonly Phrase ResetSpot = new("Reset", "重置");
    public static readonly Phrase ResetAll = new("Reset all", "全部重置");
    public static readonly Phrase ResetAllAsk = new("Reset every spot in this home, on all floors? Spots you added are deleted, and furniture on them is packed up when you click Done. Undo takes it back.", "要重置这个家所有楼层的家具槽位吗？你添加的家具槽位会被删除，上面的家具会在你点「完成」时打包收走。点「撤销」可以恢复。");
    public static readonly Phrase Undo = new("Undo", "撤销");
    public static readonly Phrase Deselect = new("Deselect", "取消选中");
    public static readonly Phrase Redo = new("Redo", "重做");
    public static readonly Phrase PutBackButton = new("Put back", "放回原处");
    public static readonly Phrase HeightOnFloor = new("Height {0} m, on the floor", "高度 {0} 米，在地面上");
    public static readonly Phrase HeightOnWall = new("Height {0} m, on a wall", "高度 {0} 米，在墙上");
    public static readonly Phrase HeightOnFurniture = new("Height {0} m, on other furniture", "高度 {0} 米，在其他家具上");
    public static readonly Phrase Summary = new("{0} new, {1} changed. Saved to {2}", "新增 {0} 个，更改 {1} 个。已保存到 {2}");
    public static readonly Phrase NotLive = new("Changes work in the game right away, and furniture moves with its spot. Furniture that no longer fits its spot is taken out when you click Done or leave Layout.", "更改会立即在游戏中生效，家具会随家具槽位移动。不再适合所在家具槽位的家具会在点「完成」或离开「布局」界面时取出。");

    public static readonly string[] StepLabels = { "1 cm", "10 cm", "1 m" };

    /// <summary>What one press does at each step size, in grid squares (one square is 10 cm).</summary>
    public static readonly Phrase[] StepHints =
    {
        new("One press moves 1 cm (a tenth of a grid square) or turns 1 degree.", "每按一次移动 1 厘米（网格一格的十分之一），或旋转 1 度。"),
        new("One press moves 10 cm (one grid square) or turns 15 degrees.", "每按一次移动 10 厘米（网格一格），或旋转 15 度。"),
        new("One press moves 1 m (ten grid squares) or turns 90 degrees.", "每按一次移动 1 米（网格十格），或旋转 90 度。"),
    };

    public static readonly Phrase FineTune = new("Fine tune", "微调");
    public static readonly Phrase PieceTitle = new("Placing furniture", "放置家具");
    public static readonly Phrase PlaceHere = new("Place here", "放在这里");
    public static readonly Phrase PieceFollows = new("Click where you want it. Before you place it, you can move and turn it with the keys or the buttons here.", "点击想放的位置。放置前可以用按键或这里的按钮移动和旋转它。");
    public static readonly Phrase PlacingKeys = new("Move: {0}. Turn: {1}. Height: {2}. Ceiling: {3}.", "移动：{0}。旋转：{1}。高度：{2}。天花板：{3}。");
    public static readonly Phrase ArrowKeys = new("arrow keys", "方向键");
    public static readonly Phrase PlacingStep = new("One press moves {0} cm or turns {1} degrees.", "每按一次移动 {0} 厘米，或旋转 {1} 度。");
    public static readonly Phrase PieceIsSet = new("Click it again or press Place here to place it. Click somewhere else to move it there.", "再次点击它，或点「放在这里」即可放置。点击其他位置可把它移到那里。");
    public static readonly Phrase Locked = new("Locked", "未解锁");
    public static readonly Phrase LockedNotForSale = new("Locked. No talent opens this spot. If the Layout screen shows a price on it, you can buy it there with Survival Points. If not, it opens when this part of your home opens up.", "未解锁。没有天赋可以解锁这个家具槽位。如果「布局」界面上显示了它的价格，可以在那里用生存点购买；否则它会随家中这一部分开放而解锁。");
    public static readonly Phrase LockedShownOnly = new("Locked. The talent {0} ({1} Planning Points) opens it. That talent is no longer on the talent screen, but with the BuyInEditor setting on you can learn it here.", "未解锁。天赋「{0}」（{1} 信念点）可以解锁它。天赋界面上已经没有这个天赋，打开 BuyInEditor 设置后可以在这里学会。");
    public static readonly Phrase LockedBuyable = new("Locked. The talent {0} unlocks it.", "未解锁。天赋「{0}」可以解锁它。");
    public static readonly Phrase LockedTooFew = new("Locked. The talent {0} costs {1} Planning Points, and you have {2}.", "未解锁。天赋「{0}」需要 {1} 信念点，你现在有 {2}。");
    public static readonly Phrase LockedNeedsTalents = new("Locked. The talent {0} needs other talents learned first. Unlock this home's other locked spots here first. Spots bought with Survival Points don't count, because buying a spot doesn't learn its talent.", "未解锁。天赋「{0}」需要先学会其他天赋。请先在这里解锁家中其他未解锁的家具槽位。用生存点购买的家具槽位不算，因为购买不会学会对应的天赋。");
    public static readonly Phrase LockedOwned = new("Still locked, even though you have the talent {0}.", "仍未解锁，虽然你已拥有天赋「{0}」。");
    public static readonly Phrase BuyFor = new("Unlock for {0} Planning Points", "花费 {0} 信念点解锁");

    public static readonly Phrase PresetsTitle = new("Presets", "预设");
    public static readonly Phrase NoPresets = new("No presets for this home yet. Type a name and click Save as new.", "这个家还没有预设。输入名称后点「另存为新预设」。");
    public static readonly Phrase LoadPreset = new("Load", "载入");
    public static readonly Phrase UpdatePreset = new("Update", "更新");
    public static readonly Phrase NewPreset = new("Save as new", "另存为新预设");
    public static readonly Phrase PresetName = new("Preset name", "预设名称");
    public static readonly Phrase PresetHint = new("Presets are saved in {0}", "预设保存在 {0}");

    public static readonly Phrase SlideTo = new("Slide until it touches", "滑动到贴紧");
    public static readonly Phrase AddBeside = new("Add beside", "在旁边添加");
    public static readonly Phrase InFront = new("In front", "前方");
    public static readonly Phrase LineUp = new("Line up with", "对齐到");
    public static readonly Phrase CheckFloor = new("Check floor", "检查楼层");
    public static readonly Phrase NextProblem = new("Next problem", "下一个问题");
    public static readonly Phrase SnapIsOn = new("Snap: on", "吸附：开");
    public static readonly Phrase SnapIsOff = new("Snap: off", "吸附：关");
    public static readonly Phrase ProblemLine = new("Problem {0} of {1}: this {2} spot {3}.", "问题 {0}/{1}：这个{2}家具槽位{3}。");

    public static readonly Counted GapHint = new(new("Red floor between spots is too narrow to walk through (under {0} square). Your character can't reach furniture behind it.", "家具槽位之间的红色区域太窄，无法通过（不足 {0} 格）。角色无法走到其后的家具。"), new("Red floor between spots is too narrow to walk through (under {0} squares). Your character can't reach furniture behind it.", "家具槽位之间的红色区域太窄，无法通过（不足 {0} 格）。角色无法走到其后的家具。"));

    public static string Note(string key, bool isChinese) => Notes.TryGetValue(key, out var phrase) ? phrase.Pick(isChinese) : "";

    public static string SlotType(int type, bool isChinese) => SlotTypeNames.TryGetValue(type, out var phrase) ? phrase.Pick(isChinese) : type.ToString(CultureInfo.InvariantCulture);
}
