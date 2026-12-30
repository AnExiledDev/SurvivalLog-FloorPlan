# Floor Plan settings

Settings live in `BepInEx\config\com.dev.survivallog.floorplan.cfg`, created the first time the game starts with the mod. Change them in game on the Mod Manager's Mods screen, where they take effect right away, or edit the file while the game is closed. Delete the file to get the defaults back.

## Editor

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Shows the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. `false` hides the panel. |
| `ShowGrid` | `true` | While a spot is selected in the spot editor, draws a grid on the floor around it. Each square is one 10 cm step, and every fifth line is thicker. |
| `Snap` | `true` | A spot you add or move with a click lines up as it goes down: near a wall it turns its back to the wall and goes flush, and it lines up with the edges of walls and spots near it. A box on the floor shows where it will land. The panel's Snap button changes this too. `false` puts spots exactly where you click. |
| `MinWalkGap` | `0.5` | Floor between two spots shows red in the spot editor when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. `0` turns the red off. |
| `DragToMove` | `true` | In the spot editor, press on a spot and drag it to move it. It follows the mouse and goes down where you let go. A click without moving still selects it. `false` moves spots only with the Move button and a click. |
| `SnapCatch` | `0.12` | While you drag a spot, it lines up with a wall or another spot's edge once it comes this close, in meters. From 0 to 1. |
| `SnapHold` | `0.18` | While you drag a spot that lined up, it stays lined up until the mouse goes this far past the edge, in meters. Set it a bit higher than `SnapCatch`. From 0 to 1. |

## Unlocks

| Setting | Default | What it does |
| --- | --- | --- |
| `AllFree` | `false` | Opens every locked furniture spot in your home for free: the spots a talent opens and the spots the game sells for Survival Points. Spots in a part of your home that isn't built yet, like the yard, stay shut until it's built. Turn it off and the spots lock again. Furniture already on them stays. |
| `BuyInEditor` | `false` | In the spot editor, a locked spot you select gets an Unlock button that learns the talent that opens it. Since game version 1.2 these talents are no longer on the talent screen. The button costs the talent's Planning Points, and you have to learn the talents that come before it first. Spots the game sells for Survival Points are still bought on the Layout screen. |

## Moving

| Setting | Default | What it does |
| --- | --- | --- |
| `AnySpot` | `true` | Lets you put furniture on any spot in your home, even one made for another size or room. While you place or move a piece, every spot is shown. Big furniture on a small spot can stick into walls or block your way. Doors, windows and defenses still need their own spots, and so do the spots on top of other furniture. Turn it off and furniture stays where you put it, except on spots you changed in the spot editor: what doesn't fit those is packed up. |
| `MoveLights` | `true` | Gives lamps and wall lights a Move button on the Layout screen. Turn it off and the button goes away. What you moved stays where you put it. |
| `MoveFixtures` | `false` | Also gives every other fixture a Move button. Lamps have their own setting. Fixtures are things like junk piles, oil barrels and crates. Most of them aren't made for any type of spot, so they can go on any of them. Doors, windows, gates, stairs, ladders, basement entrances, the missile truck and the armored RVs stay where they are. Turn it off and the button goes away. What you moved stays where you put it. |

## Placing

| Setting | Default | What it does |
| --- | --- | --- |
| `PlaceAnywhere` | `true` | Lamps, wall cabinets and decorations made for it can go on any wall, floor or ceiling in your home, without a furniture spot. While you place or move one, an outline follows the mouse and a click sets it down. Click it again to place it. The normal spots still work. `false` uses only furniture spots. What you already placed stays. |
| `CeilingHeight` | `3` | How high above the floor a piece hangs when you place it on the ceiling, in meters, from 1.5 to 4. The height keys change it for one floor until you quit the game. |
| `StandDistance` | `0.6` | How far from the wall your character stands to use something you hung there, in meters, from 0.3 to 1.5. If that place is blocked, a spot farther out or to the side is used. |
| `MoveStep` | `0.25` | How far one press moves the piece you're placing, in meters, from 0.05 to 2. The panel also has two smaller steps, 1 cm and 10 cm. |
| `TurnStep` | `45` | How far one press turns the piece you're placing, in degrees, from 5 to 180. The smaller steps on the panel turn it 1 or 15 degrees. |

## Uninstall

| Setting | Default | What it does |
| --- | --- | --- |
| `UninstallPrep` | `false` | Turn this on before you remove Floor Plan, then load your save. Your homes go back to the default furniture spots. Furniture on a moved spot goes back with it, and furniture on a spot Floor Plan added, or on a spot it no longer fits, is packed up and taken out, the same as when you delete a spot. Things you moved with `MoveFixtures` go back to where they first stood, and so do lamps, sinks and other things that aren't made for any type of spot. The spot editor is hidden and `AnySpot` is off while this is on. Then save the game. Do this for every save you want to keep playing, then quit and remove FloorPlan.dll. Turning this off again brings your layouts back, but the furniture stays where it went. floor-plan.log lists what was moved. |

## Keys

| Setting | Default | What it does |
| --- | --- | --- |
| `NudgeLeft` | `None` | Moves the selected spot left, as seen from the camera. |
| `NudgeRight` | `None` | Moves the selected spot right, as seen from the camera. |
| `NudgeAway` | `None` | Moves the selected spot away from the camera. |
| `NudgeNear` | `None` | Moves the selected spot toward the camera. |
| `NudgeUp` | `None` | Moves the selected spot up. |
| `NudgeDown` | `None` | Moves the selected spot down. |
| `TurnLeft` | `None` | Turns the selected spot to the left. |
| `TurnRight` | `None` | Turns the selected spot to the right. |
| `Undo` | `None` | Undoes the last change in the spot editor. |
| `Redo` | `None` | Redoes the last change you undid in the spot editor. |
| `SlideLeft` | `None` | Slides the selected spot left, as seen from the camera, until it touches a wall or another spot. |
| `SlideRight` | `None` | Slides the selected spot right, as seen from the camera, until it touches a wall or another spot. |
| `SlideAway` | `None` | Slides the selected spot away from the camera until it touches a wall or another spot. |
| `SlideNear` | `None` | Slides the selected spot toward the camera until it touches a wall or another spot. |
| `PlaceFreely` | `None` | Hold this key while you click to add or move a spot, and the spot goes exactly where you click, without snapping. |
| `RepeatSpeed` | `8` | How many times a second a move, turn or height key acts while you hold it, up to 30. `0` acts once per press. The `TurnStep` turn is always once per press. |
| `PlaceLeft` | `LeftArrow` | Moves the piece you're placing left, as seen from the camera. |
| `PlaceRight` | `RightArrow` | Moves the piece you're placing right, as seen from the camera. |
| `PlaceAway` | `UpArrow` | Moves the piece you're placing away from the camera. On a wall it goes up. |
| `PlaceNear` | `DownArrow` | Moves the piece you're placing toward the camera. On a wall it goes down. |
| `PlaceUp` | `RightBracket` | Moves the piece you're placing up. |
| `PlaceDown` | `LeftBracket` | Moves the piece you're placing down. |
| `PlaceTurnLeft` | `Q` | Turns the piece you're placing to the left. |
| `PlaceTurnRight` | `R` | Turns the piece you're placing to the right. |
| `PlaceOnCeiling` | `Backslash` | Switches the piece you're placing between the ceiling and the walls and floor. |

Each value is a Unity key name, for example `LeftArrow`, `PageUp`, `Z` or `Keypad4`. `None` leaves the key unbound. The editor's keys are unbound by default because the panel has a button for every action, and they work only while the spot editor is open on the Layout screen. The keys from `PlaceLeft` to `PlaceOnCeiling` work while you place a piece that can go anywhere. No key does anything while you type in a text box. A nudge or turn moves by the step picked on the panel. While you add, move or drag a spot, the nudge and turn keys act on that spot. Escape lets go of a spot you are dragging and puts it back.

## Layout files

Each home's layout is saved to its own file in `BepInEx\config\FloorPlan`: `wage-slave.json`, `student.json`, `warehouse-manager.json` and `veteran.json`. The editor writes them a second after your last change, and at once when you click Done, leave the Layout screen or quit. A file made by a newer version of Floor Plan is left alone and never written over. You can edit one by hand while the game is closed. A spot with an `original` field is one of the game's spots that you changed. A spot without one is new. If the mod can't read a file, that home starts with an empty layout. If it can't read one spot, it leaves that spot out. Either way your file stays as it is until you change something in the editor. The mod then renames it, with `.unreadable-` and the date added to the name, and writes a new one.
