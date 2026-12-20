using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using ExiledToolkit;
using ExiledToolkit.Game;
using ExiledToolkit.Kit;
using ExiledToolkit.Web;
using FloorPlan.Adapters;
using FloorPlan.Core;
using HarmonyLib;
using UnityEngine;

namespace FloorPlan;

[BepInPlugin(Guid, "Floor Plan", Version)]
[BepInDependency("com.dev.survivallog.exiledtoolkit", ">=0.34.0")]
[BepInDependency(OptionalBank.Guid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    private const string Guid = "com.dev.survivallog.floorplan";
    private const string Version = "0.5.7";

    public override void Load()
    {
        var enabled = Config.Bind("Editor", "Enabled", true,
            "Show the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. Set to false to hide the panel.\n" +
            "在游戏「布局」界面右侧显示户型规划面板，点「编辑家具槽位」打开家具槽位编辑器。设为 false 则隐藏面板。");
        var left = Key("NudgeLeft", "Moves the selected spot left, as seen from the camera.", "将选中的家具槽位向左移动（以镜头方向为准）。");
        var right = Key("NudgeRight", "Moves the selected spot right, as seen from the camera.", "将选中的家具槽位向右移动（以镜头方向为准）。");
        var away = Key("NudgeAway", "Moves the selected spot away from the camera.", "将选中的家具槽位向远离镜头的方向移动。");
        var near = Key("NudgeNear", "Moves the selected spot toward the camera.", "将选中的家具槽位向靠近镜头的方向移动。");
        var up = Key("NudgeUp", "Moves the selected spot up.", "将选中的家具槽位向上移动。");
        var down = Key("NudgeDown", "Moves the selected spot down.", "将选中的家具槽位向下移动。");
        var turnLeft = Key("TurnLeft", "Turns the selected spot to the left.", "将选中的家具槽位向左旋转。");
        var turnRight = Key("TurnRight", "Turns the selected spot to the right.", "将选中的家具槽位向右旋转。");
        var showGrid = Config.Bind("Editor", "ShowGrid", true,
            "While a spot is selected in the spot editor, draw a grid on the floor around it. Each square is one 10 cm step, and every fifth line is thicker.\n" +
            "在家具槽位编辑器中选中家具槽位时，在其周围的地面上显示网格。每格为一步，即 10 厘米，每隔五条线有一条加粗。");
        var minGap = Config.Bind("Editor", "MinWalkGap", WalkGaps.DefaultMinGap,
            new ConfigDescription(
                "In the spot editor, floor between two spots shows red when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. Set to 0 to turn the red off.\n" +
                "在家具槽位编辑器中，两个家具槽位之间的间隙小于此值（米）时显示为红色，因为角色无法通过。0.5 即网格五格。设为 0 则关闭红色提示。",
                new AcceptableValueRange<double>(0.0, 3.0)));
        var undo = Key("Undo", "Undoes the last change in the spot editor.", "撤销家具槽位编辑器中的上一步更改。");
        var snap = Config.Bind("Editor", "Snap", true,
            "In the spot editor, a spot you add or move with a click lines up as it goes down: near a wall it turns its back to the wall and goes flush, and it lines up with the edges of walls and spots near it. A box on the floor shows where it will land. The panel's Snap button changes this too. Set to false to put spots exactly where you click.\n" +
            "在家具槽位编辑器中，点击添加或移动的家具槽位放下时会自动对齐：靠近墙壁时背靠墙壁并贴紧，并与附近墙壁和家具槽位的边缘对齐。会显示一个方框标出放置位置。面板上的「吸附」按钮也可切换此项。设为 false 则放在点击的确切位置。");
        var slideLeft = Key("SlideLeft", "Slides the selected spot left, as seen from the camera, until it touches a wall or another spot.", "将选中的家具槽位向左滑动（以镜头方向为准），直到贴紧墙壁或其他家具槽位。");
        var slideRight = Key("SlideRight", "Slides the selected spot right, as seen from the camera, until it touches a wall or another spot.", "将选中的家具槽位向右滑动（以镜头方向为准），直到贴紧墙壁或其他家具槽位。");
        var slideAway = Key("SlideAway", "Slides the selected spot away from the camera until it touches a wall or another spot.", "将选中的家具槽位向远离镜头的方向滑动，直到贴紧墙壁或其他家具槽位。");
        var slideNear = Key("SlideNear", "Slides the selected spot toward the camera until it touches a wall or another spot.", "将选中的家具槽位向靠近镜头的方向滑动，直到贴紧墙壁或其他家具槽位。");
        var placeFreely = Config.Bind("Keys", "PlaceFreely", Enum.Parse<KeyCode>(Hotkey.DefaultKey),
            "Hold this key while you click to add or move a spot, and the spot goes exactly where you click, without snapping. Works while the spot editor is open on the Layout screen. Unbound by default: the panel's Snap button turns snapping off. Ignored while typing.\n" +
            "添加或移动家具槽位时按住此键再点击，家具槽位会放在点击的确切位置，不自动对齐。仅在「布局」界面打开家具槽位编辑器时有效。默认不绑定：面板上的「吸附」按钮可关闭对齐。输入文字时不响应。");
        var allFree = Config.Bind("Unlocks", "AllFree", false,
            "Opens every locked furniture spot in your home for free: the spots a talent opens and the spots the game sells for Survival Points. Spots in a part of your home that isn't built yet, like the yard, stay shut until it's built. Turn it off and the spots lock again. Furniture already on them stays.\n" +
            "免费开放家中所有未解锁的家具槽位，包括由天赋解锁的槽位和游戏用生存点出售的槽位。院子等还没建好的区域里的槽位，要等建好后才开放。再次关闭后这些槽位恢复锁定，已放在上面的家具保留。");
        var buyInEditor = Config.Bind("Unlocks", "BuyInEditor", false,
            "In the spot editor, a locked spot you select gets an Unlock button that learns the talent that opens it. Since game version 1.2 these talents are no longer on the talent screen. The button costs the talent's Planning Points, and you have to learn the talents that come before it first. Spots the game sells for Survival Points are still bought on the Layout screen.\n" +
            "在家具槽位编辑器中选中未解锁的家具槽位时显示「解锁」按钮，直接为你学会解锁它的天赋。从游戏 1.2 版起，天赋界面上已经没有这些天赋。按钮花费该天赋的信念点，也需要先学会它的前置天赋。游戏用生存点出售的家具槽位仍在「布局」界面购买。");
        var uninstallPrep = Config.Bind("Uninstall", "UninstallPrep", false,
            "Turn this on before you remove Floor Plan, then load your save. Your homes go back to the default furniture spots. Furniture on a moved spot goes back with it, and furniture on a spot Floor Plan added, or on a spot it no longer fits, is packed up and taken out, the same as when you delete a spot. The spot editor is hidden while this is on. Then save the game. Do this for every save you want to keep playing, then quit and remove FloorPlan.dll. Turning this off again brings your layouts back, but the furniture stays where it went. floor-plan.log lists what was moved.\n" +
            "移除户型规划模组之前请先打开此项，然后读取存档。家里会恢复成游戏原本的家具槽位。被移动过的家具槽位上的家具会跟着回到原位；放在户型规划新增的家具槽位上、或已放不下的家具，会像删除家具槽位时一样被打包拿走。此项打开期间家具槽位编辑器会隐藏。然后存档。每个还要继续玩的存档都要这样做一次，之后退出游戏，再删除 FloorPlan.dll。再关掉此项会恢复你的布局，但家具不会搬回来。移动了哪些家具写在 floor-plan.log 里。");
        var log = new ModLog(Log, "floor-plan.log");
        var hooks = new PatchKit(new Harmony(Guid), log.Write);
        var store = new LayoutStore(Path.Combine(Paths.ConfigPath, "FloorPlan"), log.Write);
        var presets = new PresetStore(Path.Combine(Paths.ConfigPath, "FloorPlan", "presets"), log.Write);
        var game = new GameHome(log.Write);
        var layouts = new Dictionary<string, FloorLayout>();

        foreach (var home in Homes.All) layouts[home.Key] = store.Load(home);

        var live = new LiveSpots(layouts, game.PlayerSelectId, log.Write);
        var page = new WebPage(typeof(Plugin).Assembly, "FloorPlan.page.js", "window.__slfloorplan", PageCommand.Prefix + "noscript", log.Write);
        var session = new EditorSession(game, page, PageInbox.Listen(PageCommand.Prefix), store, presets, new Ghosts(log.Write), layouts, live, new FurnitureFixer(live, log.Write, log.WriteError), new SpotLocks(game.PlayerSelectId, log.Write), log.Write);

        log.Write($"===== Floor Plan {Version} started");
        ClickCatcher.Apply(hooks);
        LoadHook.Apply(hooks);
        StartHook.Apply(hooks);
        UnlockPatches.Apply(hooks);

        LiveSettings.Watch(enabled, session.UseEnabled);
        LiveSettings.Watch(buyInEditor, session.UseBuying);
        LiveSettings.Watch(uninstallPrep, session.UseUninstallPrep);
        LiveSettings.Watch(allFree, isAllFree =>
        {
            UnlockPatches.UseAllFree(isAllFree);
            session.LocksChanged();
        });
        LiveSettings.Watch(
            () => session.UseKeys(new EditorKeys(left.Value, right.Value, away.Value, near.Value, up.Value, down.Value, turnLeft.Value, turnRight.Value, undo.Value, slideLeft.Value, slideRight.Value, slideAway.Value, slideNear.Value, placeFreely.Value)),
            left, right, away, near, up, down, turnLeft, turnRight, undo, slideLeft, slideRight, slideAway, slideNear, placeFreely);
        session.SaveSnap = value => snap.Value = value;
        LiveSettings.Watch(snap, session.UseSnap);
        LiveSettings.Watch(() => session.UseWalk(new WalkSettings(showGrid.Value, minGap.Value)), showGrid, minGap);

        FloorDumper.Instance = new FloorDumper(game, Path.Combine(Paths.BepInExRootPath, "floor-plan-dumps"), Version, log.Write);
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
