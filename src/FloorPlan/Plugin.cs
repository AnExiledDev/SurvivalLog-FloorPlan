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
using FloorPlan.Api;
using FloorPlan.Core;
using HarmonyLib;
using UnityEngine;

namespace FloorPlan;

[BepInPlugin(Guid, "Floor Plan", Version)]
[BepInDependency("com.dev.survivallog.exiledtoolkit", ">=0.39.0")]
[BepInDependency(OptionalBank.Guid, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    private const string Guid = "com.dev.survivallog.floorplan";
    private const string Version = "0.9.2";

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
        var anySpot = Config.Bind("Moving", "AnySpot", true,
            "Lets you put furniture on any spot in your home, even one made for another size or room. While you place or move a piece, every spot is shown. Big furniture on a small spot can stick into walls or block your way. Doors, windows and defenses still need their own spots, and so do the spots on top of other furniture. Turn it off and furniture stays where you put it, except on spots you changed in the spot editor: what doesn't fit those is packed up.\n" +
            "家具可以放到家中任意家具槽位上，包括为其他尺寸或房间准备的槽位。放置或移动家具时会显示所有槽位。大型家具放在小型槽位上可能会穿墙或挡路。门、窗和防御设施仍需放在各自的槽位上，其他家具上面的槽位也仍有限制。关闭后家具留在原处，但在家具槽位编辑器中改动过的槽位除外：放不下的家具会被打包拿走。");
        var moveFixtures = Config.Bind("Moving", "MoveFixtures", false,
            "Also gives every other fixture a Move button. Lamps have their own setting. Fixtures are things like junk piles, oil barrels and crates. Most of them aren't made for any type of spot, so they can go on any of them. Doors, windows, gates, stairs, ladders, basement entrances, the missile truck and the armored RVs stay where they are. Turn it off and the button goes away. What you moved stays where you put it.\n" +
            "同时为其他所有固定物件加上「移动」按钮，灯具有单独的设置。固定物件包括杂物堆、油桶和板条箱等。它们大多没有对应的槽位类型，因此可以放到任意类型的槽位上。门、窗、大门、楼梯、梯子、地下室入口、导弹车和装甲房车不能移动。关闭后按钮消失，已移动的物件留在原处。");
        var moveLights = Config.Bind("Moving", "MoveLights", true,
            "Gives lamps and wall lights a Move button and lets you place them on any wall, floor or ceiling.\n" +
            "为灯具和壁灯加上「移动」按钮，可以把它们放到任意墙面、地面或天花板上。");
        var dragToMove = Config.Bind("Editor", "DragToMove", true,
            "In the spot editor, press on a spot and drag it to move it. It follows the mouse and goes down where you let go. A click without moving still selects it. Set to false to move spots only with the Move button and a click.\n" +
            "在家具槽位编辑器中，按住家具槽位拖动即可移动，它会跟着鼠标走，松开时放下。不移动鼠标的单击仍然是选中。设为 false 则只能用「移动」按钮再点击来移动。");
        var snapCatch = Config.Bind("Editor", "SnapCatch", SnapSettings.Default.Catch,
            new ConfigDescription(
                "While you drag a spot, it lines up with a wall or another spot's edge once it comes this close, in meters.\n" +
                "拖动家具槽位时，离墙壁或其他家具槽位的边缘不到这个距离（米）就会自动对齐。",
                new AcceptableValueRange<double>(0.0, 1.0)));
        var snapHold = Config.Bind("Editor", "SnapHold", SnapSettings.Default.Hold,
            new ConfigDescription(
                "While you drag a spot that lined up, it stays lined up until the mouse goes this far past the edge, in meters. Set it a bit higher than SnapCatch.\n" +
                "拖动已对齐的家具槽位时，鼠标离开边缘超过这个距离（米）才会脱离对齐。建议比 SnapCatch 稍大。",
                new AcceptableValueRange<double>(0.0, 1.0)));
        var redo = Key("Redo", "Redoes the last change you undid in the spot editor.", "重做家具槽位编辑器中刚撤销的更改。");
        var uninstallPrep = Config.Bind("Uninstall", "UninstallPrep", false,
            "Turn this on before you remove Floor Plan, then load your save. Your homes go back to the default furniture spots. Furniture on a moved spot goes back with it, and furniture on a spot Floor Plan added, or on a spot it no longer fits, is packed up and taken out, the same as when you delete a spot. Things you moved with MoveFixtures go back to where they first stood, and so do lamps, sinks and other things that aren't made for any type of spot. The spot editor is hidden and AnySpot is off while this is on. Then save the game. Do this for every save you want to keep playing, then quit and remove FloorPlan.dll. Turning this off again brings your layouts back, but the furniture stays where it went. floor-plan.log lists what was moved.\n" +
            "移除户型规划模组之前请先打开此项，然后读取存档。家里会恢复成游戏原本的家具槽位。被移动过的家具槽位上的家具会跟着回到原位；放在户型规划新增的家具槽位上、或已放不下的家具，会像删除家具槽位时一样被打包拿走。用 MoveFixtures 移动过的物件会回到最初的位置，没有对应槽位类型的灯具、水槽等也一样。此项打开期间家具槽位编辑器会隐藏，AnySpot 也不起作用。然后存档。每个还要继续玩的存档都要这样做一次，之后退出游戏，再删除 FloorPlan.dll。再关掉此项会恢复你的布局，但家具不会搬回来。移动了哪些家具写在 floor-plan.log 里。");
        var keyRepeat = Config.Bind("Keys", "RepeatSpeed", 8.0,
            new ConfigDescription(
                "How many times a second a move, turn or height key acts while you hold it. Set to 0 to act once per press. The TurnStep turn is always once per press.\n" +
                "按住移动、旋转或高度键时，每秒重复的次数。设为 0 则每按一次只动一步。按 TurnStep 旋转时始终每按一次只转一步。",
                new AcceptableValueRange<double>(0.0, 30.0)));
        var placeAnywhere = Config.Bind("Placing", "PlaceAnywhere", true,
            "Lamps, wall cabinets and decorations made for it can go on any wall, floor or ceiling in your home, without a furniture spot. While you place or move one, an outline follows the mouse and a click sets it down. Click it again to place it. The normal spots still work. Set to false to use only furniture spots. What you already placed stays.\n" +
            "灯具、吊柜以及支持此功能的装饰可以放在家中任意墙面、地面或天花板上，不需要家具槽位。放置或移动时，轮廓会跟着鼠标走，点击放下，再点一次即可放置。普通槽位照常可用。设为 false 则只能使用家具槽位，已放好的保持不动。");
        var ceilingHeight = Config.Bind("Placing", "CeilingHeight", 3.0,
            new ConfigDescription(
                "How high above the floor a piece hangs when you place it on the ceiling, in meters. The height keys change it for one floor until you quit the game.\n" +
                "把家具放到天花板上时离地面的高度（米）。高度键可以单独调整某一层，退出游戏后恢复。",
                new AcceptableValueRange<double>(1.5, 4.0)));
        var standDistance = Config.Bind("Placing", "StandDistance", StandPoint.FirstOut,
            new ConfigDescription(
                "How far from the wall your character stands to use something you hung there, in meters. If that place is blocked, a spot farther out or to the side is used.\n" +
                "使用挂在墙上的家具时，角色站在离墙多远的位置（米）。如果那里被挡住，就站得更远一点或靠旁边一点。",
                new AcceptableValueRange<double>(0.3, 1.5)));
        var moveStep = Config.Bind("Placing", "MoveStep", BigStep.Default.Move,
            new ConfigDescription(
                "How far one press moves the piece you're placing, in meters. The panel also has two smaller steps, 1 cm and 10 cm.\n" +
                "每按一次，正在放置的家具移动多远（米）。面板上还有 1 厘米和 10 厘米两种更小的步长。",
                new AcceptableValueRange<double>(0.05, 2.0)));
        var turnStep = Config.Bind("Placing", "TurnStep", BigStep.Default.Turn,
            new ConfigDescription(
                "How far one press turns the piece you're placing, in degrees. The smaller steps on the panel turn it 1 or 15 degrees.\n" +
                "每按一次，正在放置的家具旋转多少度。面板上较小的步长旋转 1 度或 15 度。",
                new AcceptableValueRange<double>(5.0, 180.0)));
        var placeLeft = PlacingKey("PlaceLeft", KeyCode.LeftArrow, "Moves the piece you're placing left, as seen from the camera.", "将正在放置的家具向左移动（以镜头方向为准）。");
        var placeRight = PlacingKey("PlaceRight", KeyCode.RightArrow, "Moves the piece you're placing right, as seen from the camera.", "将正在放置的家具向右移动（以镜头方向为准）。");
        var placeAway = PlacingKey("PlaceAway", KeyCode.UpArrow, "Moves the piece you're placing away from the camera. On a wall it goes up.", "将正在放置的家具向远离镜头的方向移动。在墙上则向上移动。");
        var placeNear = PlacingKey("PlaceNear", KeyCode.DownArrow, "Moves the piece you're placing toward the camera. On a wall it goes down.", "将正在放置的家具向靠近镜头的方向移动。在墙上则向下移动。");
        var placeUp = PlacingKey("PlaceUp", KeyCode.RightBracket, "Moves the piece you're placing up.", "将正在放置的家具向上移动。");
        var placeDown = PlacingKey("PlaceDown", KeyCode.LeftBracket, "Moves the piece you're placing down.", "将正在放置的家具向下移动。");
        var placeTurnLeft = PlacingKey("PlaceTurnLeft", KeyCode.Q, "Turns the piece you're placing to the left.", "将正在放置的家具向左旋转。");
        var placeTurnRight = PlacingKey("PlaceTurnRight", KeyCode.R, "Turns the piece you're placing to the right.", "将正在放置的家具向右旋转。");
        var placeCeiling = PlacingKey("PlaceOnCeiling", KeyCode.Backslash, "Switches the piece you're placing between the ceiling and the walls and floor.", "让正在放置的家具在天花板与墙面、地面之间切换。");
        var log = new ModLog(Log, "floor-plan.log");
        var hooks = new PatchKit(new Harmony(Guid), log.Write);
        var store = new LayoutStore(Path.Combine(Paths.ConfigPath, "FloorPlan"), log.Write);
        var presets = new PresetStore(Path.Combine(Paths.ConfigPath, "FloorPlan", "presets"), log.Write);
        var game = new GameHome(log.Write);
        var layouts = new Dictionary<string, FloorLayout>();

        foreach (var home in Homes.All) layouts[home.Key] = store.Load(home);

        var live = new LiveSpots(layouts, game.HomeId, log.Write);
        var fixer = new FurnitureFixer(live, log.Write, log.WriteError, removeSpot: live.RemoveFree);
        var bounds = new PieceBounds(log.Write);
        var paths = new PathSession(live, bounds, log.Write);
        var page = new WebPage(typeof(Plugin).Assembly, "FloorPlan.page.js", "window.__slfloorplan", PageCommand.Prefix + "noscript", log.Write);
        var session = new EditorSession(game, page, PageInbox.Listen(PageCommand.Prefix), store, presets, new Ghosts(log.Write), layouts, live, fixer, new SpotLocks(game.PlayerSelectId, log.Write), bounds, paths, log.Write);

        var placing = new PlacingSession(game, live, bounds, new Ghosts(log.Write), session.IsSnapping, session.IsPlacingFreely, log.Write);

        session.UsePlacing(placing);
        live.Adopted = session.SaveSoon;
        FloorPlanApi.Session = placing;

        log.Write($"===== Floor Plan {Version} started");
        ClickCatcher.Apply(hooks);
        LoadHook.Apply(hooks);
        StartHook.Apply(hooks);
        UnlockPatches.Apply(hooks);
        UnlockPatches.Shown = session.LayoutShown;
        MovePatches.Apply(hooks);
        FreeLoadHook.Apply(hooks, live.UseSaved);
        PendingPlace.Apply(hooks);
        FurnitureFixer.Apply(hooks);
        PieceFinder.Start(log.Write);

        // Watched before the session below, so uninstall prep checks the furniture by the game's rules.
        LiveSettings.Watch(() => MovePatches.Use(anySpot.Value && !uninstallPrep.Value, moveLights.Value, moveFixtures.Value), anySpot, moveLights, moveFixtures, uninstallPrep);
        LiveSettings.Watch(enabled, session.UseEnabled);
        LiveSettings.Watch(buyInEditor, session.UseBuying);
        LiveSettings.Watch(uninstallPrep, session.UseUninstallPrep);
        LiveSettings.Watch(allFree, isAllFree =>
        {
            UnlockPatches.UseAllFree(isAllFree);
            session.LocksChanged();
        });
        LiveSettings.Watch(
            () => session.UseKeys(new EditorKeys(left.Value, right.Value, away.Value, near.Value, up.Value, down.Value, turnLeft.Value, turnRight.Value, undo.Value, slideLeft.Value, slideRight.Value, slideAway.Value, slideNear.Value, placeFreely.Value, redo.Value)),
            left, right, away, near, up, down, turnLeft, turnRight, undo, slideLeft, slideRight, slideAway, slideNear, placeFreely, redo);
        LiveSettings.Watch(dragToMove, session.UseDrag);
        LiveSettings.Watch(
            () =>
            {
                var snapping = new SnapSettings(snapCatch.Value, snapHold.Value);

                session.UseSnapping(snapping);
                placing.UseSnapping(snapping);
            },
            snapCatch, snapHold);
        LiveSettings.Watch(keyRepeat, perSecond =>
        {
            session.UseRepeat(perSecond);
            placing.UseRepeat(perSecond);
        });
        LiveSettings.Watch(() => placing.UseEnabled(placeAnywhere.Value && !uninstallPrep.Value), placeAnywhere, uninstallPrep);
        LiveSettings.Watch(ceilingHeight, placing.UseCeiling);
        LiveSettings.Watch(standDistance, meters => live.StandDistance = meters);
        LiveSettings.Watch(
            () => placing.UseKeys(new PlacingKeys(placeLeft.Value, placeRight.Value, placeAway.Value, placeNear.Value, placeUp.Value, placeDown.Value, placeTurnLeft.Value, placeTurnRight.Value, placeCeiling.Value)),
            placeLeft, placeRight, placeAway, placeNear, placeUp, placeDown, placeTurnLeft, placeTurnRight, placeCeiling);
        LiveSettings.Watch(() => placing.UseBigStep(new BigStep(moveStep.Value, turnStep.Value)), moveStep, turnStep);
        session.SaveSnap = value => snap.Value = value;
        LiveSettings.Watch(snap, session.UseSnap);
        LiveSettings.Watch(() => session.UseWalk(new WalkSettings(showGrid.Value, minGap.Value)), showGrid, minGap);

        FloorDumper.Instance = new FloorDumper(game, Path.Combine(Paths.BepInExRootPath, "floor-plan-dumps"), Version, log.Write);
        Ticker.Session = session;
        Ticker.Placing = placing;
        Ticker.Fixer = fixer;
        Ticker.Dumper = FloorDumper.Instance;
        Ticker.Log = log.Write;
        AddComponent<Ticker>();
    }

    private ConfigEntry<KeyCode> PlacingKey(string name, KeyCode key, string english, string chinese) =>
        Config.Bind("Keys", name, key,
            english + " Works while you place something that can go anywhere. Ignored while typing.\n" +
            chinese + "仅在放置可以放在任意位置的家具时有效。输入文字时不响应。");

    private ConfigEntry<KeyCode> Key(string name, string english, string chinese) =>
        Config.Bind("Keys", name, Enum.Parse<KeyCode>(Hotkey.DefaultKey),
            english + " Works while the spot editor is open on the Layout screen. Unbound by default: the panel has a button for it. Ignored while typing.\n" +
            chinese + "仅在「布局」界面打开家具槽位编辑器时有效。默认不绑定：面板上有对应按钮。输入文字时不响应。");
}
