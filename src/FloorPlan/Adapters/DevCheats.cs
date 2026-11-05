using System.ComponentModel;

namespace FloorPlan.Adapters;

/// <summary>
/// Test buttons for Cheat Menu's Mod tests tab. Cheat Menu finds this class by its name, so neither mod needs the other.
/// Each method is one button: its DisplayName is the label and its Description the help, as "English\nChinese". What
/// it returns is shown in Cheat Menu's log.
/// </summary>
public static class DevCheats
{
    [DisplayName("Dump floor in 5 seconds\n5 秒后导出楼层")]
    [Description("Five seconds after you press it, saves every floor of this home to BepInEx/floor-plan-dumps with a screenshot: the spots, the colliders, the walkable floor, the grid and why each square refuses a piece. Close this menu first so the screenshot shows the home.\n按下 5 秒后，把这个家的每层楼保存到 BepInEx/floor-plan-dumps，并附一张截图：家具槽位、碰撞体、可行走地面、网格，以及每格为什么放不下。请先关闭本菜单，让截图拍到家里。")]
    public static string DumpFloor() => FloorDumper.Instance?.Arm() ?? "Floor Plan has not started";
}
