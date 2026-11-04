# Floor Plan settings

Settings live in `BepInEx\config\com.dev.survivallog.floorplan.cfg`, created the first time the game starts with the mod. Change them in game on the Mod Manager's Mods screen, where they take effect at once, or edit the file while the game is closed. Delete the file to get the defaults back.

## Editor

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Shows the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. `false` hides the panel. |
| `ShowGrid` | `true` | While a spot is selected in the spot editor, draws a grid on the floor around it. One square is one 10 cm step; every fifth line is stronger. |
| `MinWalkGap` | `0.5` | Floor between a new or changed spot and its neighbour shows red in the spot editor when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. `0` turns the red off. |

## Keys

| Setting | Default | What it does |
| --- | --- | --- |
| `NudgeLeft` | `None` | Moves the selected spot left, as the camera looks. |
| `NudgeRight` | `None` | Moves the selected spot right, as the camera looks. |
| `NudgeAway` | `None` | Moves the selected spot away from the camera. |
| `NudgeNear` | `None` | Moves the selected spot toward the camera. |
| `NudgeUp` | `None` | Moves the selected spot up. |
| `NudgeDown` | `None` | Moves the selected spot down. |
| `TurnLeft` | `None` | Turns the selected spot to the left. |
| `TurnRight` | `None` | Turns the selected spot to the right. |
| `Undo` | `None` | Undoes the last change in the spot editor. |

Each value is a Unity key name, for example `LeftArrow`, `PageUp`, `Z` or `Keypad4`. `None`, the default, leaves the key unbound: the panel has a button for every action. The keys work only while the spot editor is open on the Layout screen, and do nothing while you type in a text box. A nudge or turn moves by the step picked on the panel.

## Layout files

Each home's layout is saved to its own file in `BepInEx\config\FloorPlan`: `wage-slave.json`, `student.json` and `warehouse-manager.json`. The editor writes them every time you change something. You can edit one by hand while the game is closed. A spot with an `original` is one of the game's spots, changed; a spot without one is new. A file the mod cannot read is renamed with `.unreadable-` and the date in its name, and the home starts with an empty layout.
