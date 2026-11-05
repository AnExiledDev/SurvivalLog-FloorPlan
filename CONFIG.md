# Floor Plan settings

Settings live in `BepInEx\config\com.dev.survivallog.floorplan.cfg`, created the first time the game starts with the mod. Change them in game on the Mod Manager's Mods screen, where they take effect at once, or edit the file while the game is closed. Delete the file to get the defaults back.

## Editor

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Shows the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. `false` hides the panel. |
| `ShowGrid` | `true` | While a spot is selected in the spot editor, draws a grid on the floor around it. One square is one 10 cm step; every fifth line is stronger. |
| `MinWalkGap` | `0.5` | Floor between two spots shows red in the spot editor when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. `0` turns the red off. |

## FreePlacement

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | On the Layout screen, while you place a package or move a piece that stands on the floor, click any open floor to put it there. It snaps to the room's grid and only goes where it fits. The game's own spots still work. `false` places only on the game's spots; furniture already placed freely stays. |
| `GridStep` | `1` | The size of one free placement grid square, in meters, from `0.1` to `1`. `1` is the size of a small spot, so pieces line up with the game's own furniture; smaller squares let you place more finely. |
| `DoorClearance` | `1` | How far in front of and behind a door, in meters, free placement keeps the floor clear, from `0` to `2`. |
| `Nudge` | `true` | When a piece doesn't fit where the mouse is but fits one grid square over, it goes there instead, as long as it still covers the floor under the mouse. `false` places only exactly where the mouse is. |
| `ShowBlockerNames` | `false` | While placing freely, the panel names what is in the way when a piece doesn't fit, as the game calls it. Useful when something you can't see blocks a square. |

## Keys

| Setting | Default | What it does |
| --- | --- | --- |
| `NudgeLeft` | `None` | Moves the selected spot left, as the camera looks. |
| `NudgeRight` | `None` | Moves the selected spot right, as the camera looks. |
| `NudgeAway` | `None` | Moves the selected spot away from the camera. |
| `NudgeNear` | `None` | Moves the selected spot toward the camera. |
| `NudgeUp` | `None` | Moves the selected spot up. |
| `NudgeDown` | `None` | Moves the selected spot down. |
| `TurnLeft` | `None` | Turns the selected spot to the left. With the editor closed, turns a piece you are placing freely. |
| `TurnRight` | `None` | Turns the selected spot to the right. With the editor closed, turns a piece you are placing freely. |
| `Undo` | `None` | Undoes the last change in the spot editor. |

Each value is a Unity key name, for example `LeftArrow`, `PageUp`, `Z` or `Keypad4`. `None`, the default, leaves the key unbound: the panel has a button for every action. The keys work only while the spot editor is open on the Layout screen (the turn keys also while you place a piece freely), and do nothing while you type in a text box. A nudge or turn moves by the step picked on the panel.

## Layout files

Each home's layout is saved to its own file in `BepInEx\config\FloorPlan`: `wage-slave.json`, `student.json` and `warehouse-manager.json`. The editor writes them every time you change something. You can edit one by hand while the game is closed. A spot with an `original` is one of the game's spots, changed; a spot without one is new. A file the mod cannot read is renamed with `.unreadable-` and the date in its name, and the home starts with an empty layout.
