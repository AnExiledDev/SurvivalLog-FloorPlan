# Floor Plan

Add furniture spots to your home, and move or resize the ones the game gives you.

Every home in Survival Log comes with a fixed set of furniture spots: a few small, medium and large ones, wall spots, tabletop spots and a bed. Floor Plan adds a spot editor to the game's Layout screen, so you can place new spots exactly where you want them and move the game's spots by the centimeter.

Changes work in the game right away. You build on a new spot like any other, and when you move a spot, the furniture on it moves too.

## Features

- **Floor Plan panel**: while the game's Layout screen is open, a panel sits on the right of the screen. It names the home you are in and has an **Edit spots** button that opens the editor. **Done** closes it.
- **A layout for each home**: Wage Slave's, Student's, Warehouse Manager's and Veteran's homes and the lighthouse each have their own layout file, so a spot you add in one home never shows up in another. The cat has no furniture spots, so the panel doesn't show up there.
- **Add a spot**: pick a type (Small, Medium, Large, Wall-Hanging, Central, Tabletop or Bed), then click where the spot goes. It faces the same way as the nearest spot of its type. A wall spot goes on the wall you point at, at that height, and always faces the room. A tabletop spot starts at the height of the nearest one, since there is no floor under it to click.
- **Every spot is shown**: while the editor is open, every furniture spot in the home has a box, including the ones you haven't unlocked yet, which the game hides on the Layout screen. You can move and resize a locked spot like any other, but you still need to unlock it before you can build on it.
- **A panel that shows only what you can use**: with nothing selected it offers **Add a spot**, **Check floor** and **Undo**. When you select a spot you get **Move to**, its sizes, and **Delete** or **Reset**. The finer tools (nudge, turn, step, slide, add beside, line up, and the spot's exact position) are under **Fine tune**, which stays closed until you open it.
- **Select a spot**: click a spot's box in the world. The panel shows its type, whether it is new, changed or unchanged, and its floor and room.
- **Locked spots**: the panel says which talent opens a locked spot and what it costs. A spot no talent opens is either sold for Survival Points on the Layout screen or opens later with that part of your home. You can't add, move, turn, resize or slide a spot into a locked spot, so nothing ends up hidden under one.
- **Unlock from the editor** (`BuyInEditor`, off by default): a locked spot gets an **Unlock** button that learns the talent that opens it. Since game version 1.2 these talents are no longer on the talent screen. The button costs the talent's Planning Points, and you have to learn the talents that come before it first. Buying a spot with Survival Points doesn't learn its talent, so a talent that needs that one still can't be learned. The button is grayed out while you don't have enough points.
- **Every spot open for free** (`AllFree`, off by default): every locked furniture spot in your home opens without its talent or its Survival Points price, and the Layout screen shows it right away. Turn it off and they lock again. Furniture already on them stays. Spots in a part of your home that isn't built yet, like the yard, stay shut until it's built.
- **Furniture on any spot** (`AnySpot`, on by default): put furniture on a spot made for another size or room. Big furniture on a small spot can stick into walls or block your way. Doors, windows and defenses still need their own spots.
- **Move lamps and wall lights** (`MoveLights`, on by default): lamps and wall lights in your home get a Move button on the Layout screen.
- **Place it anywhere** (`PlaceAnywhere`, on by default): lamps, wall cabinets and decorations made for it don't need a furniture spot. While you place or move one, an outline as big as the piece follows the mouse over the walls, the floor and the ceiling, and a click sets it down. You can then move and turn it with the buttons on the panel, without opening the spot editor. Click the piece again, or click **Place here**, to place it. Click somewhere else to move it there. It lines up with the furniture, walls and windows around it, and two pieces side by side on a wall touch. It can't cover a window. A cabinet you store things in needs room to stand in front of it. The normal spots still work: click one and the piece goes there. Some pieces only go on a wall, or only on the floor. Other mods can add pieces that work this way. Small decorations from those mods can also go on top of furniture, like a table. The height keys lower them to a shelf underneath. If you move the furniture later, what stands on it stays where it was.
- **Move things that have no Move button** (`MoveFixtures`, off by default): junk piles, oil barrels, crates and every other fixture get a Move button on the Layout screen. Doors, windows, gates, stairs, ladders, basement entrances, the missile truck and the armored RVs stay where they are.
- **Put back**: select the spot of a fixture you moved, and **Put back** sends it back to where it first stood. Each fixture has its own first place, so two of the same never share one. It stays where it is while someone is using it, or while something else stands in its first place, and the panel says so.
- **Lamps and sinks move too**: some furniture has a Move button in the game, but no spot takes it. With Floor Plan it goes on any type of spot, in the rooms it's allowed in.
- **Only in your home**: Floor Plan changes nothing in shops or places you explore.
- **Drag a spot** (`DragToMove`, on by default): press on a spot's box and drag it. It keeps the place you grabbed it by under the mouse, and the furniture on it comes along, with an outline as big as the piece. Let go to drop it. Press Escape while you drag to put it back where it was, and nothing is saved. A short click without moving the mouse selects the spot as before. The whole drag is one step for **Undo**.
- **Move to**: click **Move to**, then click the floor where the selected spot should go.
- **Turn and nudge what you hold**: while you add a spot, move one or drag one, the turn and nudge buttons and keys act on that spot, not on the one you had selected.
- **When a spot can't go there**: you keep holding it and the panel says why, so you can try somewhere else. A spot dropped on top of another one goes down, with a warning.
- **Nudge and turn**: the arrow buttons move the selected spot left, right, away, near, up or down, as seen from the camera. It always moves along the walls of the house, whichever way the camera faces. **Turn left** and **Turn right** turn it.
- **Slide until it touches**: Left, Away, Near and Right slide the selected spot, as seen from the camera, until it meets a wall or another spot. Against a wall it goes flush. Next to another spot it stops 2 cm short, so the two never share an edge.
- **Add beside**: Left and Right add a copy of the selected spot right next to it, 2 cm away and turned the same way. **In front** adds one in front of it with room to walk between (`MinWalkGap`). The new spot is selected, so pressing again adds the next one along.
- **Snap**: a spot you add or move with a click lines up as it goes down. Near a wall it turns its back to the wall and goes flush. It also lines its edges up with walls and spots near it, or goes 2 cm beside a spot. While you place, a box on the floor shows where the spot will land and blue lines show what it lined up with. The **Snap** button turns this off (`Snap` in the config), or hold `PlaceFreely` to place one spot freely while snap stays on. A tabletop spot never turns its back to a wall or goes flush against one. A dragged spot lines up the same way. `SnapCatch` sets how close it has to come to something before it lines up, and `SnapHold` how far you pull it away before it lets go.
- **Line up with**: click it, then click another spot. The selected spot turns to face the same way as that spot and lines up with it. When they stand side by side their backs line up. When one stands in front of the other, their left or right sides line up, whichever is nearer.
- **Check floor**: looks over the floor in view for spots you added or changed that overlap, reach into a wall or can't be walked up to, and for doors and stairs that are cut off. It selects the first spot with a problem and says what is wrong. **Next problem** goes to the next one.
- **Blocked paths show as you edit**: a moment after each change, Floor Plan checks where people can walk with the game's pathfinding, on a hidden copy of the floor. It counts your furniture, the walls and the objects that are part of the home. Floor you can walk to is lightly shaded. Floor that is cut off, and furniture nobody can walk up to, shows in red.
- **Step**: pick how far one press goes. It moves 1 cm or turns 1 degree, 10 cm or 15 degrees, or 1 m or 90 degrees.
- **Grid, walk gaps and facing arrow**: around the selected spot the floor shows a grid of 10 cm squares, so you can count how far a spot moves. Floor between two spots shows red when it is too narrow for your character to walk through (`MinWalkGap`), and an arrow shows which way the selected spot faces.
- **Size**: a small, medium or large spot can be changed to either of the other two sizes.
- **Delete and Reset**: **Delete** removes a spot you added. On one of the game's spots the same button is **Reset**, which puts it back to its default place and size.
- **Reset all**: puts every spot in the home back to default, on every floor, and deletes the spots you added. It asks first, and **Undo** takes it back. It's near the bottom of the panel.
- **Undo and Redo**: **Undo** takes back the last change, up to 200 changes. **Redo** brings back what you undid.
- **Presets**: open **Presets** in the editor to keep layouts you like. Pick a preset, then **Load** sets your spots to match it, and **Update** saves your current spots into it. Type a name and click **Save as new** to make a new one from your current spots. Each home has its own presets, one file each in `BepInEx\config\FloorPlan\presets\<home>`. A preset spot that would sit on a locked spot is left out when you load it, and **Undo** takes back a load. To delete a preset, delete its file.
- **Saved as you go**: your changes go to `BepInEx\config\FloorPlan\<home>.json` a second after the last one, and at once when you click **Done**, leave the Layout screen or quit. The panel shows how many spots are new and how many are changed.
- **Works in the game**: a new spot is a real spot you can build on. A moved or resized spot works at its new place and size, including where your character stands to use the furniture.
- **Furniture moves with its spot**: when you move or turn a spot, the furniture on it moves right away.
- **Furniture with no spot is taken out when you click Done**: when you delete a spot you added, the furniture on it is packed up when you click **Done** or leave Layout. With `AnySpot` off, so is furniture that doesn't fit a spot you resized. It goes into [Package Bank](https://www.nexusmods.com/survivallog/mods/79) if you have that mod, otherwise into the yard. If the yard is full it goes into the shopping bags, then into your backpack until that is full, then onto the floor by the front door. A storage piece drops what it held where it stood, the same as when you pack one up in the game. A piece that can't be packed up right now, for example because someone is using it, stays where it is with everything on it, and the message says so.
- **Fixed when you load**: when you load a game, furniture on a changed spot is moved to where the spot is now. Every save of a home uses the same layout, so when you load a save, furniture on a spot you deleted since it was last played is packed up and taken out, the same as when you click **Done**.
- **Log file**: what the editor did is written to `BepInEx\floor-plan.log`.

Doors, windows, tower defense spots and extra large spots can't be selected, added, moved or resized.

The panel and its messages follow the game's language: English, Chinese, Korean, Japanese, Russian, French or Spanish. Korean, Japanese, Russian, French and Spanish are machine translations and need Exiled's Toolkit 0.47.0 or later (0.53.1 for Spanish). The game has no French pack, so to get French, pick it in the Toolkit's `Language` setting.

## Hotkeys

These keys work while you place a piece that can go anywhere. They work before and after you set it down.

| Setting | Default | What it does |
| --- | --- | --- |
| `PlaceTurnLeft`, `PlaceTurnRight` | Q, R | Turn the piece on the floor or ceiling. On a wall it always faces the room. |
| `PlaceLeft`, `PlaceRight`, `PlaceAway`, `PlaceNear` | Arrow keys | Move the piece, as seen from the camera. On a wall, up and down change its height. |
| `PlaceDown`, `PlaceUp` | `[`, `]` | Move the piece down or up on a wall. On the ceiling they change how high it hangs. |
| `PlaceOnCeiling` | `\` | Switch between the ceiling and the walls and floor. |

One press moves the piece 25 cm (`MoveStep`) or turns it 45 degrees (`TurnStep`). For smaller steps, pick 10 cm or 1 cm on the panel. If you set a `PlaceFreely` key, holding it gives you the 1 cm step. The keys are listed on the panel too.

Every editor action has a button on the panel, so the editor's keys are unbound by default. Set them in the config to nudge, turn and undo from the keyboard while the editor is open. Hold a nudge or turn key and it repeats (`RepeatSpeed`). A key does nothing while you type in a text box.

| Setting | What it does |
| --- | --- |
| `NudgeLeft`, `NudgeRight` | Move the selected spot left or right, as seen from the camera. |
| `NudgeAway`, `NudgeNear` | Move the selected spot away from the camera or toward it. |
| `NudgeUp`, `NudgeDown` | Move the selected spot up or down. |
| `TurnLeft`, `TurnRight` | Turn the selected spot. |
| `Undo` | Undo the last change. |
| `Redo` | Bring back the last change you undid. |
| `SlideLeft`, `SlideRight` | Slide the selected spot left or right, as seen from the camera, until it touches something. |
| `SlideAway`, `SlideNear` | Slide the selected spot away from the camera or toward it until it touches something. |
| `PlaceFreely` | Hold while you click to add or move a spot exactly where you click, without snapping. |

## Known issues and limits

- While you edit one of the game's spots, its original box stays where the game has it. The editor's box shows the new place.
- The editor works only on the Layout screen at home.
- Most walls at home are drawn low so you can see in. You can still place things up to 4 m high on them. The outline shows where the piece goes.
- The game's homes have no ceiling you can see, so `CeilingHeight` sets how high a ceiling piece hangs.
- Snap, Slide and Check floor only know the home's straight walls. They can't line up with a wall that is curved or at an angle to the house.
- When the walking check can't run, `floor-plan.log` says so and Check floor falls back to a rough grid of 10 cm squares, tested only from the front of each spot. A Central spot that you reach from the side can then show up as a problem even when it is fine.

## Requirements

- Survival Log 1.3.26018.
- The [BepInEx Pack for Survival Log](https://www.nexusmods.com/survivallog/mods/12), the BepInEx 6 (IL2CPP) build for the game.
- [Exiled's Toolkit](https://github.com/AnExiledDev/SurvivalLog-ExiledToolkit) 0.39.0 or newer. Floor Plan does not load without it.
- Optional: [Package Bank](https://www.nexusmods.com/survivallog/mods/79) 0.5.2 or newer, so furniture that gets packed up goes into the bank instead of the yard.
- Optional: [Mod Manager](https://www.nexusmods.com/survivallog/mods/73). With it, you can change every setting in game on its Mods screen and see what each one does, without opening the config file.

## Install

1. Install the [BepInEx Pack for Survival Log](https://www.nexusmods.com/survivallog/mods/12) (if no other mods were installed before, start the game once so BepInEx finishes setup, then quit).
2. Install Exiled's Toolkit. Download `ExiledToolkit-x.y.z.zip` from [its latest release](https://github.com/AnExiledDev/SurvivalLog-ExiledToolkit/releases/latest) or from [Nexus Mods](https://www.nexusmods.com/survivallog/mods/61), and extract it into the game folder (the folder with `SurvivalLog.exe`).
3. Download `FloorPlan-x.y.z.zip` from the [latest release](https://github.com/AnExiledDev/SurvivalLog-FloorPlan/releases/latest) or from [Nexus Mods](https://www.nexusmods.com/survivallog/mods/158).
4. Extract the zip into the game folder. It holds a `BepInEx` folder, so the DLL lands in the right place. When asked, merge the folders. The result should be:
   `C:\Program Files (x86)\Steam\steamapps\common\Survival Log\BepInEx\plugins\FloorPlan.dll`

## Uninstall

Furniture on a spot Floor Plan added has no spot without the mod, so take it out first:

1. Turn on `UninstallPrep` (Mod Manager's Mods screen, or `BepInEx\config\com.dev.survivallog.floorplan.cfg`).
2. Load your save. Your home goes back to the default spots. Furniture on a moved spot goes back with it, and furniture on a spot Floor Plan added, or on a spot it no longer fits, is packed up and taken out. Pieces you placed without a spot are packed up too. Lamps and things you moved with `MoveFixtures` go back to where they first stood, and so do sinks and other things that aren't made for any type of spot.
3. Save the game. Do the same for every save you want to keep playing.
4. Quit, and delete `FloorPlan.dll` from `BepInEx\plugins`. Your layouts stay in `BepInEx\config\FloorPlan`; delete that folder too if you don't want them.

## Feedback and bug reports

Found a bug or have an idea? Come say hi in the [unofficial modding Discord for Survival Log](https://discord.gg/pDrQtqbZgb). When reporting a bug, attach `BepInEx\LogOutput.log`.

To reach me directly, message `exiled.dev` on Discord. You can find me in the [unofficial modding Discord](https://discord.gg/pDrQtqbZgb) and the [official Survival Log Discord](https://discord.gg/MZGg4gQAUe). I'm also on X as [@AnExiledDev](https://x.com/AnExiledDev).
