using System.Collections.Generic;
using System.Globalization;

namespace FloorPlan.Core;

/// <summary>One piece of on-screen text in the two languages the game ships. {0}, {1} are filled in by Say.</summary>
public readonly record struct Phrase(string En, string Zh)
{
    public string Pick(bool isChinese) => isChinese ? Zh : En;

    public string Say(bool isChinese, params object[] args) => string.Format(CultureInfo.InvariantCulture, Pick(isChinese), args);
}

/// <summary>The words the editor bar shows. Slot type names are the game's own (Config_SlotType).</summary>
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
        public const string Undone = "undone";
        public const string NothingToUndo = "nothingToUndo";
        public const string NotSaved = "notSaved";
    }

    public static readonly IReadOnlyDictionary<string, Phrase> Notes = new Dictionary<string, Phrase>
    {
        [Keys.ClickToSelect] = new("Click a spot to select it, or add a new one.", "点击一个家具槽位将其选中，或添加新的家具槽位。"),
        [Keys.ClickToPlace] = new("Click the floor where the new spot goes.", "点击地面，选择新家具槽位的位置。"),
        [Keys.ClickToMove] = new("Click the floor where the spot goes.", "点击地面，选择家具槽位的新位置。"),
        [Keys.ClickTheFloor] = new("Click the floor, or Cancel.", "请点击地面，或点「取消」。"),
        [Keys.NotAFloor] = new("That is not a floor of your home. Click the floor inside.", "那里不是家中的地面，请点击屋内地面。"),
        [Keys.SelectFirst] = new("Select a spot first.", "请先选中一个家具槽位。"),
        [Keys.CannotEdit] = new("Doors, windows and defenses can't be changed.", "门、窗和塔防装置无法更改。"),
        [Keys.OnlySizes] = new("Only small, medium and large spots change size.", "只有小、中、大家具槽位可以更改尺寸。"),
        [Keys.Selected] = new("Selected. Move it with the arrows or Move to, or change its size.", "已选中。可用方向按钮或「移到」调整位置，或更改尺寸。"),
        [Keys.Added] = new("Spot added.", "已添加家具槽位。"),
        [Keys.Moved] = new("Spot moved.", "已移动家具槽位。"),
        [Keys.Turned] = new("Spot turned.", "已旋转家具槽位。"),
        [Keys.Resized] = new("Size changed.", "已更改尺寸。"),
        [Keys.Deleted] = new("Spot deleted.", "已删除家具槽位。"),
        [Keys.Reset] = new("Spot put back as the game has it.", "家具槽位已恢复为游戏原样。"),
        [Keys.NothingToReset] = new("This spot has no changes.", "这个家具槽位没有更改。"),
        [Keys.Undone] = new("Undone.", "已撤销。"),
        [Keys.NothingToUndo] = new("Nothing to undo.", "没有可撤销的操作。"),
        [Keys.NotSaved] = new("Could not save the layout file. See BepInEx/floor-plan.log.", "无法保存布局文件，详见 BepInEx/floor-plan.log。"),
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
    };

    public static readonly Phrase Title = new("Floor Plan", "户型规划");
    public static readonly Phrase OpenEditor = new("Edit spots", "编辑家具槽位");
    public static readonly Phrase CloseEditor = new("Done", "完成");
    public static readonly Phrase UnknownHome = new("This character's home is not known to Floor Plan.", "户型规划无法识别这个角色的家。");
    public static readonly Phrase AddNew = new("Add a spot", "添加家具槽位");
    public static readonly Phrase Selection = new("Selected spot", "选中的家具槽位");
    public static readonly Phrase NoneSelected = new("None selected", "未选中");
    public static readonly Phrase NewSpot = new("new", "新增");
    public static readonly Phrase ChangedSpot = new("changed", "已更改");
    public static readonly Phrase GameSpot = new("as the game has it", "游戏原样");
    public static readonly Phrase Where = new("{0}, room {1}", "{0}，房间 {1}");
    public static readonly Phrase Position = new("x {0}  y {1}  z {2}", "x {0}  y {1}  z {2}");
    public static readonly Phrase Turn = new("turned {0} deg", "旋转 {0} 度");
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
    public static readonly Phrase ResetSpot = new("Reset", "恢复");
    public static readonly Phrase Undo = new("Undo", "撤销");
    public static readonly Phrase Deselect = new("Deselect", "取消选中");
    public static readonly Phrase Summary = new("{0} new, {1} changed. Saved to {2}", "新增 {0} 个，更改 {1} 个。已保存到 {2}");
    public static readonly Phrase NotLive = new("Changes take effect in the game at once. Furniture moves with its spot; furniture that no longer fits its spot is taken out when you click Done.", "更改会立即在游戏中生效。家具随家具槽位移动；不再适合所在家具槽位的家具会在点「完成」时取出。");

    public static readonly string[] StepLabels = { "1 cm", "10 cm", "1 m" };

    /// <summary>What one press does at each step size, in grid squares (one square is 10 cm).</summary>
    public static readonly Phrase[] StepHints =
    {
        new("One press moves 1 cm (a tenth of a grid square) or turns 1 deg.", "每按一次移动 1 厘米（网格一格的十分之一），或旋转 1 度。"),
        new("One press moves 10 cm (one grid square) or turns 15 deg.", "每按一次移动 10 厘米（网格一格），或旋转 15 度。"),
        new("One press moves 1 m (ten grid squares) or turns 90 deg.", "每按一次移动 1 米（网格十格），或旋转 90 度。"),
    };

    public static readonly Phrase GapHint = new("Red floor between spots is too narrow to walk through (under {0} squares). Your character can't reach furniture behind it.", "家具槽位之间的红色区域太窄，无法通过（不足 {0} 格）。角色无法走到其后的家具。");

    public static readonly Phrase FreeTitle = new("Free placement", "自由摆放");
    public static readonly Phrase FreeNote = new("Click anywhere on the floor. Green fits, red does not. Turn it before you click.", "点击地面任意位置放置。绿色表示可以放下，红色表示不行。请在点击前调整朝向。");
    public static readonly Phrase FreeWith = new("In the way: {0}", "挡住的东西：{0}");
    public static readonly Phrase FreeGapNote = new("Red floor beside it is too narrow to walk through.", "旁边的红色区域太窄，无法通过。");
    public static readonly Phrase FreeBlockedSpot = new("Something placed freely is in the way of this spot.", "这个家具槽位被自由摆放的家具挡住了。");
    public static readonly Phrase FreeNoSpot = new("Could not place it there. See BepInEx/floor-plan.log.", "无法放在那里，详见 BepInEx/floor-plan.log。");

    /// <summary>Why a piece can't go where the player clicked, shown as the game's own pop text.</summary>
    public static readonly IReadOnlyDictionary<FreeProblem, Phrase> FreeProblems = new Dictionary<FreeProblem, Phrase>
    {
        [FreeProblem.Overlap] = new("That overlaps furniture already there.", "与已有的家具重叠。"),
        [FreeProblem.Door] = new("Keep the floor by a door clear.", "门前后的地面需要留空。"),
        [FreeProblem.Defense] = new("That overlaps a defense spot.", "与塔防装置的位置重叠。"),
        [FreeProblem.Unload] = new("Packages are put down there when they arrive.", "那里是包裹送达时放下的位置。"),
        [FreeProblem.CoversStand] = new("That covers where your character stands to use other furniture.", "会挡住角色使用其他家具时站的位置。"),
        [FreeProblem.StandTaken] = new("There is no room in front of it to stand and use it.", "前方没有空间可以站着使用它。"),
        [FreeProblem.OffFloor] = new("Part of it is off the floor.", "有一部分不在地面上。"),
        [FreeProblem.Wall] = new("It goes into a wall.", "会嵌入墙内。"),
        [FreeProblem.StandBlocked] = new("A wall is in front of it, so nobody could use it.", "前方是墙，无法使用。"),
        [FreeProblem.Outside] = new("That is outside the home.", "那里在家外面。"),
        [FreeProblem.Locked] = new("That part of the home is not open yet.", "家里的这部分还没有开放。"),
        [FreeProblem.Room] = new("That can't go in this room.", "这件家具不能放在这个房间。"),
        [FreeProblem.Blocked] = new("Something of the home is in the way.", "被房屋里原有的东西挡住了。"),
    };

    public static string FreeProblemText(FreeProblem problem, bool isChinese) => FreeProblems.TryGetValue(problem, out var phrase) ? phrase.Pick(isChinese) : "";

    public static string Note(string key, bool isChinese) => Notes.TryGetValue(key, out var phrase) ? phrase.Pick(isChinese) : "";

    public static string SlotType(int type, bool isChinese) => SlotTypeNames.TryGetValue(type, out var phrase) ? phrase.Pick(isChinese) : type.ToString(CultureInfo.InvariantCulture);
}
