# Floor Plan settings

Settings live in `BepInEx\config\com.dev.survivallog.floorplan.cfg`, created the first time the game starts with the mod. Change them in game on the Mod Manager's Mods screen, where they take effect at once, or edit the file while the game is closed. Delete the file to get the defaults back.

## Editor

| Setting | Default | What it does |
| --- | --- | --- |
| `Enabled` | `true` | Shows the Floor Plan panel on the right of the game's Layout screen. Its Edit spots button opens the spot editor. `false` hides the panel. |
| `ShowGrid` | `true` | While a spot is selected in the spot editor, draws a grid on the floor around it. One square is one 10 cm step; every fifth line is stronger. |
| `Snap` | `true` | A spot you add or move with a click lines up as it goes down: near a wall it turns its back to it and goes flush, and it lines up with the edges of walls and spots near it. A box shows where it will land. The panel's Snap button changes this too. `false` puts spots exactly where you click. |
| `MinWalkGap` | `0.5` | Floor between two spots shows red in the spot editor when the gap is narrower than this, in meters, because your character can't walk through it. 0.5 is five grid squares. `0` turns the red off. |

## Unlocks

| Setting | Default | What it does |
| --- | --- | --- |
| `AllFree` | `false` | Opens every locked furniture spot in your home for free, so you can build on the extra spots without learning their Expansion talents. Turn it off again and the spots lock as before; furniture already on them stays. |
| `BuyInEditor` | `false` | In the spot editor, a locked spot you select gets an Unlock button that learns its Expansion talent for you, at the talent's own Planning Points cost and with the same talents needed first as on the talent screen. |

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
| `SlideLeft` | `None` | Slides the selected spot left, as the camera looks, until it touches a wall or another spot. |
| `SlideRight` | `None` | Slides the selected spot right, as the camera looks, until it touches a wall or another spot. |
| `SlideAway` | `None` | Slides the selected spot away from the camera until it touches a wall or another spot. |
| `SlideNear` | `None` | Slides the selected spot toward the camera until it touches a wall or another spot. |
| `PlaceFreely` | `None` | Hold while you click to add or move a spot, and it goes exactly where you click, without snapping. |

Each value is a Unity key name, for example `LeftArrow`, `PageUp`, `Z` or `Keypad4`. `None`, the default, leaves the key unbound: the panel has a button for every action. The keys work only while the spot editor is open on the Layout screen, and do nothing while you type in a text box. A nudge or turn moves by the step picked on the panel.

## Layout files

Each home's layout is saved to its own file in `BepInEx\config\FloorPlan`: `wage-slave.json`, `student.json` and `warehouse-manager.json`. The editor writes them every time you change something. You can edit one by hand while the game is closed. A spot with an `original` is one of the game's spots, changed; a spot without one is new. A file the mod cannot read is renamed with `.unreadable-` and the date in its name, and the home starts with an empty layout.
