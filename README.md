# Floor Plan

Add furniture spots to your home, and move or resize the ones the game gives you.

Every home in Survival Log comes with a fixed set of furniture spots: a few small, medium and large ones, wall spots, tabletop spots and a bed. Floor Plan adds a spot editor to the game's Layout screen, so you can place new spots exactly where you want them and move the game's own spots by the centimeter.

Changes work in the game at once: build on a new spot like any of the game's own, and furniture on a spot you move moves with it.

You can also skip spots altogether: place a package or move a piece of furniture onto any open floor, lined up with a grid, wherever it fits.

## Free placement

- **Anywhere on open floor**: while you place a package or move a piece that stands on the floor (small, medium, large, central or bed), click any open floor on the Layout screen and the piece goes there. The spot editor must be closed.
- **Lined up with the walls**: the piece snaps to a grid that lines up with the room's walls and stays put as you move across the room, one square the size of a small spot (`GridStep`). Where a wall cuts a square, only the floor beside it shows. A piece that would leave less than a square by a wall, or comes close to furniture beside it, goes flush against it.
- **See it before you click**: the piece is drawn under the mouse, green where it fits and red where it does not, with an arrow for the way it will face. The grid around the mouse shows too, every square a piece can't go on in red. Floor beside it that is too narrow to walk through shows red.
- **Turn it first**: **Turn left** and **Turn right** on the panel turn the piece a quarter turn. A piece you move starts the way it faces now; a new package starts the way you turned the last one.
- **Only where it fits**: a piece can't go on other furniture, in front of a door (`DoorClearance`), where deliveries are put down, outside the home, in a part of the home that is not open yet, or in a room the game keeps it out of. The home's own walls, railings and built-in props block it too, and so does furniture the game put down with no spot of its own. It also needs room in front to stand and use it (a red mark shows that spot when it is taken), and can't block where you stand to use other furniture. A message says what is in the way, and `ShowBlockerNames` adds the name the game gives it.
- **Moves over to fit**: a piece that doesn't fit under the mouse moves one square over to where it fits, as long as it still covers the spot under the mouse. Turn that off with `Nudge`.
- **The game's spots still work**: click one of the game's own spots of the right size and the game places the piece as it always does. A game spot that a freely placed piece stands in the way of can't be used until you move that piece.
- **The game does the rest**: your character walks over and builds or moves the piece as with any spot, and the game's own checks still apply.
- **Saved with your game**: furniture placed freely stays where you put it when you save and load.
- Turn free placement off with `Enabled` under `[FreePlacement]`. Furniture already placed freely stays where it is.

## Features

- **Floor Plan panel**: while the game's Layout screen is open, a panel sits on the right of the screen, styled like Layout's own buttons. It names the home you are in and has an **Edit spots** button that opens the editor. **Done** closes it.
- **Three homes, three layouts**: Wage Slave's, Student's and Warehouse Manager's homes each have their own layout file, so a spot you add in one home never shows up in another.
- **Add a spot**: pick a type (Small, Medium, Large, Wall-Hanging, Central, Tabletop or Bed), then click the floor where the spot goes. It faces the same way as the nearest spot of its type. A wall or tabletop spot starts at the height of the nearest spot of its type, since there is no floor under it to click.
- **Select a spot**: click a spot's box in the world. The panel shows its type, its floor and room, where it is to the centimeter, and how far it is turned.
- **Move to**: click **Move to**, then click the floor where the selected spot should go.
- **Nudge and turn**: the arrow buttons move the selected spot left, right, away, near, up or down, as the camera looks, so it moves along the walls of the house whichever way the camera faces. **Turn left** and **Turn right** turn it.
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
- **Test button**: with Cheat Menu installed, its Mod tests tab has **Dump floor in 5 seconds**, which saves every floor of the home with a screenshot to `BepInEx\floor-plan-dumps`: the spots, what stands on the floor, the grid and why each square refuses a piece. It is there to help line up the grid.

Doors, windows and tower defense spots cannot be selected, added, moved or resized.

The panel and its messages follow the game's language: English or Simplified Chinese.

## Hotkeys

Every editor action has a button on the panel, so every key is unbound by default. Set them in the config to nudge, turn and undo from the keyboard while the editor is open. A key does nothing while you type in a text box.

| Setting | What it does |
| --- | --- |
| `NudgeLeft`, `NudgeRight` | Move the selected spot left or right, as the camera looks. |
| `NudgeAway`, `NudgeNear` | Move the selected spot away from the camera or toward it. |
| `NudgeUp`, `NudgeDown` | Move the selected spot up or down. |
| `TurnLeft`, `TurnRight` | Turn the selected spot. With the editor closed, turn a piece you are placing freely. |
| `Undo` | Undo the last change. |

## Known issues and limits

- While you edit one of the game's own spots, its original box stays where the game has it. The editor's box shows the new place.
- The editor works only on the Layout screen at home.
- Pieces placed freely don't show in the spot editor, and the editor can't move them. Move them with the game's own move instead.
- Free placement only places furniture that stands on the floor. Wall-hanging and tabletop furniture still go on spots.
## Requirements

- Survival Log 1.1.20151.
- BepInEx 6 for Survival Log.
- Exiled's Toolkit 0.12.0 or newer.
- Optional: [Package Bank](https://www.nexusmods.com/survivallog/mods/79) 0.5.2 or newer, so furniture that no longer fits its spot goes into the bank instead of the yard.

## Uninstall

Furniture on a spot Floor Plan added, or placed freely, has no spot without the mod, so take it out first:

1. Move every piece you placed freely onto one of the game's own spots.
2. Open the Layout screen in each home you changed, click **Edit spots**, delete every spot you added and **Reset** every game spot you changed.
3. Click **Done**. The furniture on deleted spots is taken out as described above.
4. Save, quit, and delete `FloorPlan.dll` from `BepInEx\plugins`. The layout files in `BepInEx\config\FloorPlan` can be deleted too.
