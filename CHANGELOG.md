# Changelog

## 0.4.1

- Uses Exiled's Toolkit to hook the game. Nothing changes in play.

## 0.4.0

- **A tidier panel**: with nothing selected it shows Add a spot, Check floor and Undo. Select a spot and you get its card: Move to, its sizes, and Delete or Reset. The nudge, turn, step, slide, add beside and line up buttons are under **Fine tune**, closed until you open it. Add a spot opens its list of types the same way.
- **Locked spots**: select a locked spot and the panel says which Expansion talent opens it and what it costs.
- **Unlock from the editor**: with the new `BuyInEditor` setting on, a locked spot gets an Unlock button. It learns the talent for you, at its own Planning Points cost and with the same talents needed first as on the talent screen. Off by default.
- **Every spot open for free**: the new `AllFree` setting opens every locked furniture spot without its talent. Off by default.
- A spot can no longer be added, moved, turned, resized or slid into a locked spot.
- The editor panel no longer shows the "This floor" heading.

## 0.3.2

- The editor now shows every furniture spot in the home, including the ones you have not unlocked yet. The game hides a locked spot's box on the Layout screen, so before this it could not be seen, selected or moved.

## 0.3.1

- Now uses Exiled's Toolkit for its shared parts, so it needs Exiled's Toolkit 0.19.0 or newer.

## 0.3.0

- **Slide until it touches**: the Left, Away, Near and Right buttons under the selected spot slide it until it meets a wall, flush, or another spot, with a 2 cm gap left between the two.
- **Add beside**: Left and Right add a copy of the selected spot right next to it, 2 cm away and turned the same way. In front adds one in front of it with room to walk between. The new spot is selected, so press again to add the next one along.
- **Snap**: a spot you add or move with a click lines up as it goes down. Near a wall it turns its back to the wall and goes flush; it lines its edges up with the spots near it, or goes 2 cm beside one. A box shows where it will land and blue lines show what it lined up with. The Snap button on the panel turns it off, or hold `PlaceFreely` while you click.
- **Line up with**: click it, then click another spot. The selected spot takes that spot's turn and lines up with it: backs in line when they stand side by side, sides in line when one stands in front of the other.
- **Check floor**: looks over the floor in view for spots that overlap, reach into a wall, stand in a doorway, can't be walked up to from the front, or have a gap beside them too narrow to walk through. It selects the first one and names the problem; Next problem goes to the next.
- The facing arrow on the selected spot pointed out of its back. It now points out of its front, the side your character uses it from.
- Two spots 2 cm apart no longer show red floor between them.
- New setting `Snap` and new keys `SlideLeft`, `SlideRight`, `SlideAway`, `SlideNear` and `PlaceFreely`, all unbound by default.

## 0.2.4

- With Cheat Menu installed, its Mod tests tab has a Dump floor button that saves each floor of your home to `BepInEx/floor-plan-dumps`, for planning spots.

## 0.2.3

- An arrow on the floor shows which way the selected spot faces, and turns with it.

## 0.2.2

- Red floor now also shows between two of the game's spots that are too close to walk between, so you see it before you move furniture there.

## 0.2.1

- The spot editor draws a grid on the floor around the selected spot. One square is one 10 cm step, so you can count how far a spot moves.
- Floor between a new or changed spot and its neighbour shows red when it is too narrow for your character to walk through (under 50 cm by default). Furniture behind a red gap can't be reached. Change the width with `MinWalkGap`, or turn the grid off with `ShowGrid`.
- The step buttons now read 1 cm, 10 cm and 1 m, with a line saying what one press does.

## 0.2.0

- New, moved and resized spots now work in the game. Build on a new spot like any other; a moved spot is where furniture stands and where your character goes to use it.
- Furniture moves with its spot as soon as the spot moves.
- When you click Done, furniture that no longer fits its spot (a spot made smaller, or a spot you deleted) is taken out. It goes into Package Bank when that mod is installed, else to the yard. With the yard full it goes into the shopping bags, then your backpack, then onto the floor by the front door.
- Furniture that sits on a changed spot is put right when you load a game.
- A message says how much furniture moved and where taken-out furniture went.
- Package Bank 0.5.2 or newer is an optional dependency.

## 0.1.0

- First version: a spot editor on the game's Layout screen. Add new furniture spots, move the game's spots and change their size between small, medium and large.
- Wage Slave's, Student's and Warehouse Manager's homes each keep their own layout.
- Layouts are saved now; new and changed spots start working in the game in a later version.
- Made for Survival Log 1.1.20151.
