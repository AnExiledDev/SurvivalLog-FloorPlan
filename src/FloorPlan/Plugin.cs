using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using FloorPlan.Adapters;
using FloorPlan.Core;
using HarmonyLib;
using UnityEngine;

namespace FloorPlan;

[BepInPlugin(Guid, "Floor Plan", Version)]
[BepInDependency(OptionalLive.ToolkitGuid, OptionalLive.ToolkitVersion)]
[BepInDependency(OptionalBank.Guid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    private const string Guid = "com.dev.survivallog.floorplan";
    private const string Version = "0.4.2";

    public override void Load()
    {
        var enabled = Config.Bind("Editor", "Enabled", true,
            "Show the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. Set to false to hide the panel.\n" +
            "在游戏「布局」界面右侧显示户型规划面板，点「编辑家具槽位」打开家具槽位编辑器。设为 false 则隐藏面板。");
        var left = Key("NudgeLeft", "Moves the selected spot left, as the camera looks.", "将选中的家具槽位向左移动（以镜头方向为准）。");
        var right = Key("NudgeRight", "Moves the selected spot right, as the camera looks.", "将选中的家具槽位向右移动（以镜头方向为准）。");
        var away = Key("NudgeAway", "Moves the selected spot away from the camera.", "将选中的家具槽位向远离镜头的方向移动。");
        var near = Key("NudgeNear", "Moves the selected spot toward the camera.", "将选中的家具槽位向靠近镜头的方向移动。");
        var up = Key("NudgeUp", "Moves the selected spot up.", "将选中的家具槽位向上移动。");
        var down = Key("NudgeDown", "Moves the selected spot down.", "将选中的家具槽位向下移动。");
        var turnLeft = Key("TurnLeft", "Turns the selected spot to the left. With the editor closed, turns a piece you are placing freely.", "将选中的家具槽位向左旋转。关闭编辑器时，旋转正在自由摆放的家具。");
        var turnRight = Key("TurnRight", "Turns the selected spot to the right. With the editor closed, turns a piece you are placing freely.", "将选中的家具槽位向右旋转。关闭编辑器时，旋转正在自由摆放的家具。");
        var showGrid = Config.Bind("Editor", "ShowGrid", true,
            "While a spot is selected in the spot editor, draw a grid on the floor around it. One square is one 10 cm step; every fifth line is stronger.\n" +
            "在家具槽位编辑器中选中家具槽位时，在其周围的地面上显示网格。每格为一步 10 厘米，每五条线加粗一条。");
        var minGap = Config.Bind("Editor", "MinWalkGap", WalkGaps.DefaultMinGap,
            new ConfigDescription(
                "In the spot editor, floor between two spots shows red when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. Set to 0 to turn the red off.\n" +
                "在家具槽位编辑器中，两个家具槽位之间的间隙小于此值（米）时显示为红色，因为角色无法通过。0.5 即网格五格。设为 0 则关闭红色提示。",
                new AcceptableValueRange<double>(0.0, 3.0)));
        var undo = Key("Undo", "Undoes the last change in the spot editor.", "撤销家具槽位编辑器中的上一步更改。");
        var freeEnabled = Config.Bind("FreePlacement", "Enabled", true,
            "On the Layout screen, while you place a package or move a piece of furniture that stands on the floor, click any open floor to put it there. It snaps to the room's grid and only goes where it fits: green under the mouse where it fits, red where not. The game's own spots of that size still work as before. Set to false to place only on the game's spots.\n" +
            "在「布局」界面放置包裹或移动落地家具时，点击任意空地即可放在那里。家具会对齐房间网格，只能放在放得下的地方：鼠标下显示绿色表示可以放，红色表示不行。游戏原有的同尺寸家具槽位照常可用。设为 false 则只能放在游戏的家具槽位上。");
        var gridStep = Config.Bind("FreePlacement", "GridStep", FreeGrid.DefaultStep,
            new ConfigDescription(
                "The size of one grid square for free placement, in meters. 1 is the size of a small spot, so pieces line up with the game's own furniture; smaller squares let you place more finely.\n" +
                "自由摆放时一格网格的大小（米）。1 即一个小家具槽位的大小，家具会与游戏原有家具对齐；格子越小，摆放越精细。",
                new AcceptableValueRange<double>(FreeGrid.MinStep, FreeGrid.MaxStep)));
        var doorClearance = Config.Bind("FreePlacement", "DoorClearance", 1.0,
            new ConfigDescription(
                "How far in front of and behind a door, in meters, free placement keeps the floor clear, so doors stay usable.\n" +
                "自由摆放时在门的前后各保留多少米的空地，以免挡住门。",
                new AcceptableValueRange<double>(0.0, 2.0)));
        var nudge = Config.Bind("FreePlacement", "Nudge", true,
            "When a piece doesn't fit where the mouse is but fits one grid square over, it goes there instead, as long as it still covers the floor under the mouse. Set to false to place only exactly where the mouse is.\n" +
            "家具放不下鼠标所在位置、但挪一格就能放下时，会自动挪过去，只要仍盖住鼠标下的地面。设为 false 则只放在鼠标所在的位置。");
        var showBlockers = Config.Bind("FreePlacement", "ShowBlockerNames", false,
            "While placing freely, the panel names what is in the way when a piece doesn't fit, as the game calls it. Useful when something you can't see blocks a square.\n" +
            "自由摆放时，家具放不下的话，面板会显示挡住它的东西在游戏里的名字。看不见的东西挡住格子时很有用。");
        var log = new FloorPlanLog(Log, Path.Combine(Paths.BepInExRootPath, "floor-plan.log"));
        var harmony = new Harmony(Guid);
        var store = new LayoutStore(Path.Combine(Paths.ConfigPath, "FloorPlan"), log.Write);
        var game = new GameHome(log.Write);
        var layouts = new Dictionary<string, FloorLayout>();

        foreach (var home in Homes.All) layouts[home.Key] = store.Load(home);

        var free = new FreeSpots();
        var boxes = new BoxFootprints(log.Write);
        var live = new LiveSpots(layouts, free, game.PlayerSelectId, log.Write);
        var placer = new FreePlacer(game, live, free, boxes, log.Write);
        var session = new EditorSession(game, new WebPage(log.Write), store, new Ghosts(boxes, log.Write), layouts, live, new FurnitureFixer(live, log.Write), placer, log.Write);

        log.Write($"===== Floor Plan {Version} started");
        PageMessages.Apply(harmony, log.Write);
        ClickCatcher.Apply(harmony, log.Write);
        LoadHook.Apply(harmony, log.Write);
        FreeLoadHook.Apply(harmony, free, live.Apply, log.Write);

        OptionalLive.Watch(enabled, session.UseEnabled);
        OptionalLive.Watch(
            () => session.UseKeys(new EditorKeys(left.Value, right.Value, away.Value, near.Value, up.Value, down.Value, turnLeft.Value, turnRight.Value, undo.Value)),
            left, right, away, near, up, down, turnLeft, turnRight, undo);
        OptionalLive.Watch(() => session.UseWalk(new WalkSettings(showGrid.Value, minGap.Value)), showGrid, minGap);
        OptionalLive.Watch(
            () => placer.UseSettings(new FreeSettings(freeEnabled.Value, gridStep.Value, doorClearance.Value, nudge.Value, showBlockers.Value)),
            freeEnabled, gridStep, doorClearance, nudge, showBlockers);

        FloorDumper.Instance = new FloorDumper(placer, game, Path.Combine(Paths.BepInExRootPath, "floor-plan-dumps"), Version, log.Write);

        Ticker.Session = session;
        Ticker.Dumper = FloorDumper.Instance;
        Ticker.Log = log.Write;
        AddComponent<Ticker>();
    }

    private ConfigEntry<KeyCode> Key(string name, string english, string chinese) =>
        Config.Bind("Keys", name, Enum.Parse<KeyCode>(Hotkey.DefaultKey),
            english + " Works while the spot editor is open on the Layout screen. Unbound by default: the panel has a button for it. Ignored while typing.\n" +
            chinese + "仅在「布局」界面打开家具槽位编辑器时有效。默认不绑定：面板上有对应按钮。输入文字时不响应。");
}
