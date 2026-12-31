# Changelog

## 0.8.5

- Other mods can now let you place their pieces anywhere with one click. Home Decor's new Decorations screen uses this. The piece stays at the mouse so you can place several, and a right click stops.
- Now in Spanish too. This is a machine translation. For Spanish you need Exiled's Toolkit 0.53.1 or later.
- Works with game version 1.3.26018.

## 0.8.3

- **Keys for turning and moving a piece while you place it**: Q and R turn it, and the arrow keys move it. They work right away, before you click to set it down. The panel lists the keys.
- One press now turns a piece 45 degrees or moves it 25 cm. The new `TurnStep` and `MoveStep` settings change that. The panel still has the 10 cm and 1 cm steps.
- The height keys are now `[` and `]`. Page Up and Page Down also move the camera if you use the Camera mod.
- If you already ran 0.8.0 to 0.8.2, your config keeps the old turn and height keys. Change `PlaceTurnLeft`, `PlaceTurnRight`, `PlaceDown` and `PlaceUp` to get the new ones.

## 0.8.2

- **Check floor** only looks at spots you added, moved or changed. Before, it also listed the home's default spots, dozens of them in some homes. A door or stairs that get cut off are still found.
- **Move and turn a piece before you place it**: when you place furniture without a spot, your first click now sets it down. The panel on the Layout screen then has buttons to move it by 1 cm, 10 cm or 1 m and turn it by 1, 15 or 90 degrees. Click the piece again, or click **Place here**, to place it. You don't have to open the spot editor.
- When you move a piece you placed without a spot, it starts where it stands, so you can shift it a little without lining it up again.
- Fixed: the spot that is made when you place furniture without one could stay behind after you moved the furniture, packed it up or called off the placing. It is now always removed, and leftover ones go away when you load your save.

## 0.8.1

- Has both changes from 0.7.3: the **Reset all** button, and the message for spots that Floor Plan can't change.

## 0.8.0

- **Drag spots**: in the spot editor, press on a spot and drag it where you want it. The furniture on it comes along, with an outline as big as the piece itself. Let go to drop it, or press Escape to put it back where it was. A short click still selects the spot. The new `DragToMove` setting turns dragging off.
- **Place it anywhere**: lamps, wall cabinets and decorations made for it no longer need a furniture spot. While you place or move one, an outline follows the mouse, and it goes on the wall, floor or ceiling you click. It lines up with what is around it. Page Up and Page Down change the height, `[` and `]` turn it, and `\` switches to the ceiling. The keys can be changed, and the new `PlaceAnywhere` setting turns this off.
- Wall spots you add, move or drag now go along the wall under the mouse, at any height. They line up with other wall spots and can't cover a window.
- Hold a nudge or turn key and it repeats. One hold is one step for **Undo**. `RepeatSpeed` sets how fast.
- One drag is one step for **Undo**.
- `CeilingHeight` sets how high ceiling pieces hang, and `StandDistance` how far from a wall your character stands to use what hangs on it.
- **Blocked paths**: the editor now checks where people can walk with the game's pathfinding, and counts the objects that are part of the home too. Floor you can walk to is lightly shaded. Floor that is cut off, and furniture nobody can walk up to, shows in red.
- **Check floor** uses the same check, and also finds doors and stairs you have cut off.
- **Redo**: a new button next to **Undo** brings back what you undid. It has a key too (`Redo`, unbound).
- While you add a spot or move one, the turn and nudge buttons and keys act on that spot. Before, they turned or moved the spot you had selected, and saved that change at once.
- When a spot can't go where you drop it, you keep holding it and the panel says why. Before, you had to press **Move to** again.
- A spot dropped on top of another one now gets a warning.
- The panel shows how high the selected spot sits, and whether it is on the floor, a wall or other furniture.
- **Put back**: a fixture you moved gets a button that sends it back to where it first stood. Each fixture has its own first place, so two of the same never share one. A piece someone is using is not moved until they are done with it.
- Lamps and wall lights get a Move button on the Layout screen. The new `MoveLights` setting turns this off. `MoveFixtures` now covers everything else.
- Two new settings, `SnapCatch` and `SnapHold`, set how close a dragged spot has to come before it lines up with something, and how far you have to pull it away again.
- The click and the box that shows where a spot will land use the same camera, so a spot lands where the box was. The box also follows when the camera moves.
- Clicks only land on the floor in view. Before, a click could go through to a hidden floor.
- The layout file is saved a second after your last change, and at once when you click **Done**, leave the Layout screen or quit. A write that fails is tried again.
- A layout file made by a newer version of Floor Plan is left alone and never written over. Before, it read as empty.
- Made for Survival Log 1.3.25706.

## 0.7.3

- **Reset all**: a new button in the editor that puts every spot in the home back to default, on every floor, and deletes the spots you added. It asks first, and **Undo** takes it back.
- When you click a spot that Floor Plan can't change, like one that Package Bank added, the editor says so. `floor-plan.log` gets the spot's name.

## 0.7.2

- Changing floors or placing furniture on the Layout screen no longer causes an error after you edit a new spot. The error left spots from the wrong floor on the screen.
- A new spot shows on the Layout screen right away. Before, you had to close the screen and open it again.
- Fixed a case where moving a default spot did nothing in the game, and the old spot stayed where it was.
- `floor-plan.log` now says why a default spot can't be moved.

## 0.7.1

- You can type a preset's name again.

## 0.7.0

- New look for the panel: flat, with icons on the buttons.
- The spot you selected has an X that deselects it.
- **Undo**, **Check floor** and **Snap** stay at the bottom of the panel while you scroll.
- Made for Survival Log 1.3.25706.

## 0.6.2

- Made for Survival Log 1.2.24806.
- The Korean, Japanese, Russian and French translations now come with this mod. Before, they came with Exiled's Toolkit. Get Exiled's Toolkit 0.47.0 or later with this version.

## 0.6.1

- `AnySpot` is on by default.
- `UninstallPrep` also sends lamps, sinks and other things that aren't made for any type of spot back to where they first stood. Before, they stayed on their new spot, and you couldn't move them once the mod was gone.
- With `UninstallPrep` on, `AnySpot` does nothing, so furniture on a spot you changed is packed up if it doesn't fit the default spot.

## 0.6.0

- **Furniture on any spot**: the new `AnySpot` setting lets you put furniture on a spot made for another size or room.
- **Move things that have no Move button**: the new `MoveFixtures` setting adds the button to junk piles, oil barrels, crates, lamps and more in your home. Off by default. Doors, windows, gates, stairs, ladders, basement entrances, the missile truck and the armored RVs stay where they are.
- Some furniture has a Move button, but no spot took it, like many lamps and sinks. You can now move it to any type of spot, in the rooms it's allowed in.
- Furniture that has no package goes back to where it first stood when you delete the spot it's on.
- `UninstallPrep` sends things you moved with `MoveFixtures` back to where they first stood.

## 0.5.9

- Your layout file is no longer lost when the mod can't read it, or can't read some of the spots in it. The mod keeps the old file under a new name before it saves a new one.
- The panel stays where you scrolled it. Before, it jumped back to the top on every change.
- Furniture that can't be packed up right now keeps everything that sits on it. Before, some of those things could already be packed up.
- If the things inside a storage piece can't be put on the floor, the piece stays where it is, so nothing in it is lost.
- After you delete a spot you got from a preset, its name isn't used again for a new spot. Another save could still have furniture on the old one.
- Deleting the spot you were moving or lining up ends that move.
- **Next problem** no longer stops at a spot you deleted after the check.
- Changing the step size while you place a spot no longer changes the message to "Spot selected".
- If the layout file can't be saved, your change still shows in the game, and the message still says it wasn't saved.

## 0.5.8

- Made for Survival Log 1.2.24510. Needs Exiled's Toolkit 0.39.0 or newer.
- The spot editor says "turned 1 degree" and "under 1 square" where it said "turned 1 degrees" and "under 1 squares".

## 0.5.7

- Made for Survival Log 1.2.24510. Needs Exiled's Toolkit 0.34.0 or newer.
- Cleaned up how the mod keeps its text, so it can be translated. Nothing you see changes.

## 0.5.6

- `AllFree` no longer opens spots in a part of your home you haven't built yet, like the yard and warehouse expansions in Survival Log 1.2. They open once that part is built.
- Clicking one of the new extra large spots now says the editor can't change it. Before, the message only named doors, windows and tower defense spots.
- Floor Plan now works in the Veteran's home, with its own layout file (`veteran.json`). Before, the panel said his home wasn't supported.
- With `AllFree` on, the spots in the Veteran's basement and playground stay locked until his story opens them.
- Made for Survival Log 1.2.24330.

## 0.5.5

- Turning `AllFree` on or off now shows on the Layout screen right away. Before, it showed only after you closed and opened the Layout screen.
- The game no longer shows the spot talents on the talent screen, so the panel and the settings stop sending you there. With `BuyInEditor` on, the Unlock button still learns them for Planning Points.
- A locked spot with no talent now says you can buy it with Survival Points on the Layout screen when it has a price there.

## 0.5.4

- Made for Survival Log 1.2.24311.
- `AllFree` now also opens the furniture spots you would otherwise buy with Survival Points.

## 0.5.3

- New setting `UninstallPrep` (off by default). Turn it on before you remove Floor Plan, then load and save each save you want to keep. Your homes go back to the default spots, and furniture that has no spot without the mod is packed up and taken out. The Uninstall steps in the readme walk you through it.
- A new spot never gets the name of a spot you deleted. Your layout is shared by every save of that home, so before this, furniture in another save could end up on the new spot.
- A piece that can't be packed up right now, for example because someone is using it, now keeps what sits on it too. Before, the things on it were taken out while the piece stayed.
- `AllFree` no longer opens spots on a basement or upstairs you haven't built yet.
- The Unlock button no longer offers a talent level you can't learn yet. When a spot needs a level two above yours, it asks for the level between first.
- A home can have up to 999 new spots. The editor tells you when it's full.
- Floor Plan now checks for a new map only when a game starts, a trip starts or you come home, instead of every second.
- Long file paths on the panel no longer break in the middle of a word when they don't have to.

## 0.5.2

- Clearer wording on the editor panel and in the settings.
- In Chinese, the Reset button now uses the same word as the game.
- Made for Survival Log 1.1.21671.

## 0.5.1

- Floor Plan no longer touches the spots Package Bank opens where house furniture stood. The editor doesn't show them, and a layout never moves them.

## 0.5.0

- **Presets**: save your spots as a named preset and load them again later. In the editor, open **Presets** under the Snap button. Pick a preset, then **Load** sets your spots to match it, and **Update** saves your current spots into it. Type a name and click **Save as new** to make a new one. Each home has its own presets, saved in `BepInEx\config\FloorPlan\presets`. Undo takes back a load.
- A preset spot that would sit on a locked spot is left out when you load it.

## 0.4.2

- Clearer wording in the settings and on the editor panel.

## 0.4.1

- Floor Plan now uses more shared code from Exiled's Toolkit. Nothing changes in play.

## 0.4.0

- **A tidier panel**: with nothing selected it shows Add a spot, Check floor and Undo. Select a spot and you get Move to, its sizes, and Delete or Reset. The nudge, turn, step, slide, add beside and line up buttons are under **Fine tune**, closed until you open it. Add a spot also opens and closes its list of types.
- **Locked spots**: select a locked spot and the panel says which Expansion talent unlocks it and what it costs.
- **Unlock from the editor**: with the new `BuyInEditor` setting on, a locked spot gets an Unlock button. It learns the talent for you. It costs the same Planning Points as on the talent screen and needs the same talents learned first. Off by default.
- **Every spot open for free**: the new `AllFree` setting opens every locked furniture spot without its talent. Off by default.
- You can no longer add, move, turn, resize or slide a spot into a locked spot.
- The editor panel no longer shows the "This floor" heading.

## 0.3.2

- The editor now shows every furniture spot in the home, including the ones you have not unlocked yet. Before this, a locked spot couldn't be seen, selected or moved, because the game hides its box on the Layout screen.

## 0.3.1

- Now uses Exiled's Toolkit for its shared parts, so it needs Exiled's Toolkit 0.19.0 or newer.

## 0.3.0

- **Slide until it touches**: the Left, Away, Near and Right buttons under the selected spot slide it until it goes flush against a wall, or until it stops 2 cm short of another spot.
- **Add beside**: Left and Right add a copy of the selected spot right next to it, 2 cm away and turned the same way. In front adds one in front of it with room to walk between. The new spot is selected, so press again to add the next one along.
- **Snap**: a spot you add or move with a click lines up as it goes down. Near a wall it turns its back to the wall and goes flush. It also lines its edges up with the spots near it, or goes 2 cm beside one. A box on the floor shows where it will land and blue lines show what it lined up with. The Snap button on the panel turns it off, or hold `PlaceFreely` while you click.
- **Line up with**: click it, then click another spot. The selected spot turns to face the same way as that spot and lines up with it. Side by side, their backs line up. When one stands in front of the other, their sides line up.
- **Check floor**: looks over the floor in view for spots that overlap, reach into a wall, stand in a doorway, can't be reached from the front, or have a gap beside them too narrow to walk through. It selects the first spot with a problem and says what is wrong. Next problem goes to the next one.
- The facing arrow on the selected spot pointed out of its back. It now points out of its front, the side your character uses it from.
- Two spots 2 cm apart no longer show red floor between them.
- New setting `Snap`, and new keys `SlideLeft`, `SlideRight`, `SlideAway`, `SlideNear` and `PlaceFreely`. The keys are unbound by default.

## 0.2.4

- With Cheat Menu installed, its Mod tests tab has a Dump floor button that saves each floor of your home to `BepInEx/floor-plan-dumps`, for planning spots.

## 0.2.3

- An arrow on the floor shows which way the selected spot faces, and turns with it.

## 0.2.2

- Red floor now also shows between two of the game's spots that are too close to walk between, so you see it before you move furniture there.

## 0.2.1

- The spot editor draws a grid on the floor around the selected spot. One square is one 10 cm step, so you can count how far a spot moves.
- Floor between a new or changed spot and its neighbor shows red when it is too narrow for your character to walk through (under 50 cm by default). Furniture behind a red gap can't be reached. Change the width with `MinWalkGap`, or turn the grid off with `ShowGrid`.
- The step buttons now read 1 cm, 10 cm and 1 m, with a line saying what one press does.

## 0.2.0

- New, moved and resized spots now work in the game. You can build on a new spot like any other. Furniture on a moved spot stands at its new place, and your character goes there to use it.
- Furniture moves with its spot as soon as the spot moves.
- When you click Done, furniture that no longer fits its spot (a spot made smaller, or a spot you deleted) is taken out. It goes into Package Bank if you have that mod, otherwise into the yard. If the yard is full it goes into the shopping bags, then your backpack, then onto the floor by the front door.
- When you load a game, furniture on a changed spot is moved to where the spot is now.
- A message says how much furniture moved and where taken-out furniture went.
- Package Bank 0.5.2 or newer is an optional dependency.

## 0.1.0

- First version: a spot editor on the game's Layout screen. Add new furniture spots, move the game's spots and change their size between small, medium and large.
- Wage Slave's, Student's and Warehouse Manager's homes each keep their own layout.
- Layouts are saved, but new and changed spots don't work in the game yet. That comes in a later version.
- Made for Survival Log 1.1.20151.
