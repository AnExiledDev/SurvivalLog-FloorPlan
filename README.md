# Floor Plan

Add furniture spots to your home, and move or resize the ones the game gives you.

Every home in Survival Log comes with a fixed set of furniture spots: a few small, medium and large ones, wall spots, tabletop spots and a bed. Floor Plan adds a spot editor to the game's Layout screen, so you can place new spots exactly where you want them and move the game's own spots by the centimeter.

Changes work in the game at once: build on a new spot like any of the game's own, and furniture on a spot you move moves with it.

## Features

- **Floor Plan panel**: while the game's Layout screen is open, a panel sits on the right of the screen, styled like Layout's own buttons. It names the home you are in and has an **Edit spots** button that opens the editor. **Done** closes it.
- **Three homes, three layouts**: Wage Slave's, Student's and Warehouse Manager's homes each have their own layout file, so a spot you add in one home never shows up in another.
- **Add a spot**: pick a type (Small, Medium, Large, Wall-Hanging, Central, Tabletop or Bed), then click the floor where the spot goes. It faces the same way as the nearest spot of its type. A wall or tabletop spot starts at the height of the nearest spot of its type, since there is no floor under it to click.
- **Every spot shows**: while the editor is open, every furniture spot of the home has a box, including the ones you have not unlocked yet, which the game hides on the Layout screen. A locked spot can be moved and resized like any other; it still needs unlocking before you can build on it.
- **A panel that shows only what applies**: with nothing selected it offers **Add a spot**, **Check floor** and **Undo**. A selected spot gets its card: **Move to**, its sizes, and **Delete** or **Reset**. Everything finer (nudge, turn, step, slide, add beside, line up, and where the spot is to the centimeter) is under **Fine tune**, closed until you open it.
- **Select a spot**: click a spot's box in the world. The panel shows its type, whether it is new or changed, and its floor and room.
- **Locked spots**: the panel says which Expansion talent opens a locked spot and what it costs. No spot can be added, moved, turned, resized or slid into a locked spot, so nothing ends up hidden under one.
- **Unlock from the editor** (`BuyInEditor`, off by default): a locked spot gets an **Unlock** button that learns its Expansion talent for you, at the talent's own Planning Points cost and with the same talents needed first as on the talent screen. The button is greyed while you are short of points.
- **Every spot open for free** (`AllFree`, off by default): every locked furniture spot in your home opens without its talent. Turn it off and they lock again; furniture already on them stays.
- **Move to**: click **Move to**, then click the floor where the selected spot should go.
- **Nudge and turn**: the arrow buttons move the selected spot left, right, away, near, up or down, as the camera looks, so it moves along the walls of the house whichever way the camera faces. **Turn left** and **Turn right** turn it.
- **Slide until it touches**: Left, Away, Near and Right slide the selected spot, as the camera looks, until it meets a wall or another spot. Against a wall it goes flush; next to another spot it stops 2 cm short, so the two never share an edge.
- **Add beside**: Left and Right add a copy of the selected spot right next to it, 2 cm away and turned the same way. **In front** adds one in front of it with room to walk between (`MinWalkGap`). The new spot is selected, so pressing again adds the next one along.
- **Snap**: a spot you add or move with a click lines up as it goes down. Near a wall it turns its back to the wall and goes flush, and it lines its edges up with walls and spots near it, or goes 2 cm beside a spot. While you place, a box on the floor shows where the spot will land and blue lines show what it lined up with. The **Snap** button turns it off (`Snap` in the config); hold `PlaceFreely` to place one spot freely while snap stays on. A tabletop spot never turns to a wall.
- **Line up with**: click it, then click another spot. The selected spot takes that spot's turn and lines up with it: backs in line when they stand side by side, left or right sides in line (whichever is nearer) when one stands in front of the other. **Cancel** stops without changing anything.
- **Check floor**: looks over the floor in view for spots that overlap, reach into a wall, stand in a doorway, can't be walked up to from the front, or have a gap beside them too narrow to walk through. It selects the first spot with a problem and says what is wrong; **Next problem** goes to the next one.
- **Step**: three step sizes: 1 cm and 1 degree, 10 cm and 15 degrees, or 1 m and 90 degrees.
- **Grid, walk gaps and facing arrow**: around the selected spot the floor shows a grid of 10 cm squares, one square per normal step. Floor between two spots shows red when it is too narrow for your character to walk through (`MinWalkGap`), and an arrow shows which way the selected spot faces.
- **Size**: a small, medium or large spot can be changed to either of the other two sizes.
- **Delete and Reset**: **Delete** removes a spot you added. On one of the game's own spots the same button is **Reset**, which puts it back where the game has it.
- **Undo**: takes back the last change, up to 200 changes.
- **Saved as you go**: every change is saved at once to `BepInEx\config\FloorPlan\<home>.json`, and the panel shows how many spots are new and how many are changed.
- **Live in the game**: a new spot is a real spot you can build on, and a moved or resized spot works where and as you put it, including where your character stands to use the furniture.
- **Furniture moves with its spot**: furniture on a spot you move or turn moves with it as soon as you change it.
- **Furniture that no longer fits is taken out on Done**: when a spot gets smaller or a spot you added is deleted, the furniture on it is packed up when you click **Done**. It goes into [Package Bank](https://www.nexusmods.com/survivallog/mods/79) when that mod is installed, else to the yard. When the yard is full it goes into the shopping bags, then your backpack until it is full, then onto the floor by the front door. What a storage piece held is dropped where it stood, as when the game packs one up. A piece the game will not take down right now (someone is using it) stays, and the message says so.
- **Put right on load**: when you load a game, furniture on a changed spot is moved to where the spot now is.
- **Log file**: what the editor did is written to `BepInEx\floor-plan.log`.

Doors, windows and tower defense spots cannot be selected, added, moved or resized.

The panel and its messages follow the game's language: English or Simplified Chinese.

## Hotkeys

Every editor action has a button on the panel, so every key is unbound by default. Set them in the config to nudge, turn and undo from the keyboard while the editor is open. A key does nothing while you type in a text box.

| Setting | What it does |
| --- | --- |
| `NudgeLeft`, `NudgeRight` | Move the selected spot left or right, as the camera looks. |
| `NudgeAway`, `NudgeNear` | Move the selected spot away from the camera or toward it. |
| `NudgeUp`, `NudgeDown` | Move the selected spot up or down. |
| `TurnLeft`, `TurnRight` | Turn the selected spot. |
| `Undo` | Undo the last change. |
| `SlideLeft`, `SlideRight` | Slide the selected spot left or right, as the camera looks, until it touches something. |
| `SlideAway`, `SlideNear` | Slide the selected spot away from the camera or toward it until it touches something. |
| `PlaceFreely` | Hold while you click to add or move a spot exactly where you click, without snapping. |

## Known issues and limits

- While you edit one of the game's own spots, its original box stays where the game has it. The editor's box shows the new place.
- The editor works only on the Layout screen at home.
- Snap, Slide and Check floor know the home's straight walls, read from the game when the editor opens a floor. A wall that is curved or not square to the house is not lined up with.
- Check floor's walk test is a quick one on 10 cm squares. It looks at a spot from its front only, so a central spot reachable only from a side can be named when it is fine.

## Requirements

- Survival Log 1.1.20719.
- BepInEx 6 for Survival Log.
- Exiled's Toolkit 0.19.0 or newer. Floor Plan does not load without it.
- Optional: [Package Bank](https://www.nexusmods.com/survivallog/mods/79) 0.5.2 or newer, so furniture that no longer fits its spot goes into the bank instead of the yard.

## Uninstall

Furniture on a spot Floor Plan added has no spot without the mod, so take it out first:

1. Open the Layout screen in each home you changed, click **Edit spots**, delete every spot you added and **Reset** every game spot you changed.
2. Click **Done**. The furniture on deleted spots is taken out as described above.
3. Save, quit, and delete `FloorPlan.dll` from `BepInEx\plugins`. The layout files in `BepInEx\config\FloorPlan` can be deleted too.
