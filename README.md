# Floor Plan

Add furniture spots to your home, and move or resize the ones the game gives you.

Every home in Survival Log comes with a fixed set of furniture spots: a few small, medium and large ones, wall spots, tabletop spots and a bed. Floor Plan adds a spot editor to the game's Layout screen, so you can place new spots exactly where you want them and move the game's own spots by the centimeter.

**This first version is the editor.** It saves your layout, but new and changed spots do not appear in the game yet. A later version of Floor Plan makes them real spots you can build on.

## Features

- **Floor Plan panel**: while the game's Layout screen is open, a panel sits on the right of the screen, styled like Layout's own buttons. It names the home you are in and has an **Edit spots** button that opens the editor. **Done** closes it.
- **Three homes, three layouts**: Wage Slave's, Student's and Warehouse Manager's homes each have their own layout file, so a spot you add in one home never shows up in another.
- **Add a spot**: pick a type (Small, Medium, Large, Wall-Hanging, Central, Tabletop or Bed), then click the floor where the spot goes. It faces the same way as the nearest spot of its type. A wall or tabletop spot starts at the height of the nearest spot of its type, since there is no floor under it to click.
- **Select a spot**: click a spot's box in the world. The panel shows its type, its floor and room, where it is to the centimeter, and how far it is turned.
- **Move to**: click **Move to**, then click the floor where the selected spot should go.
- **Nudge and turn**: the arrow buttons move the selected spot left, right, away, near, up or down, as the camera looks, so it moves along the walls of the house whichever way the camera faces. **Turn left** and **Turn right** turn it.
- **Step**: three step sizes: 1 cm and 1 degree, 10 cm and 15 degrees, or 1 m and 90 degrees.
- **Size**: a small, medium or large spot can be changed to either of the other two sizes.
- **Delete and Reset**: **Delete** removes a spot you added. On one of the game's own spots the same button is **Reset**, which puts it back where the game has it.
- **Undo**: takes back the last change, up to 200 changes.
- **Saved as you go**: every change is saved at once to `BepInEx\config\FloorPlan\<home>.json`, and the panel shows how many spots are new and how many are changed.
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

## Known issues and limits

- New and changed spots are saved but do not work in the game yet. That comes in a later version.
- While you edit one of the game's own spots, its original box stays where the game has it. The editor's box shows the new place.
- The editor works only on the Layout screen at home.

## Requirements

- Survival Log 1.1.20151.
- BepInEx 6 for Survival Log.
- Exiled's Toolkit 0.12.0 or newer.

## Uninstall

Delete `FloorPlan.dll` from `BepInEx\plugins`. This version changes nothing in your save. The layout files in `BepInEx\config\FloorPlan` can be deleted too.
