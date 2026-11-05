# Changelog

## 0.4.4

- The grid now stays put while you move across a room: it lines up with one wall of the room instead of jumping to whichever wall is nearer.
- Where a wall runs across a square, the square is cut at the wall, so the strip of floor beside a wall no longer shows red.
- A piece that would leave a strip narrower than one square by a wall now goes flush against the wall.

## 0.4.3

- Furniture the game put down with no spot of its own (a workbench, a paper box, a telescope) now shows red where it stands, so a piece can no longer be placed inside it.
- Things that hang on a wall or sit high up, like a torch, no longer block the floor under them.
- A piece that comes within half a square of furniture beside it now goes flush against it, as it does with a wall.
- When a piece is refused because the floor where someone stands to use it is taken, a red mark now shows that spot.

## 0.4.2

- The squares shown around a piece now always line up with the piece itself, so its edges sit on the grid lines.
- A square no longer shows red when furniture next to it reaches only a few centimeters into it.

## 0.4.1

- The grid shown around the mouse is one straight grid again, with no squares overlapping or out of line.
- Open floor no longer shows red just because one of the game's own spots nearby is still locked. Only floor in a part of the home that is not open yet is refused.

## 0.4.0

- The free placement grid now lines up with the nearest wall or railing, so pieces sit square to the room's walls. A piece that comes close to a wall goes flush against it.
- The whole grid around the mouse shows while you place a piece, and every square a piece can't go on shows red.
- The home's own walls, railings and built-in props now block a square, as well as furniture. Set `ShowBlockerNames` to see on the panel what is in the way.
- Outside now means off the home's own floor, so the floor at the edges of a room counts as inside.
- A piece that doesn't fit under the mouse moves one square over to where it fits, as long as it still covers the spot under the mouse. Turn that off with `Nudge`.
- New settings: `Nudge` and `ShowBlockerNames` under `[FreePlacement]`.

## 0.3.0

- Place packages and move furniture anywhere on open floor. While you place a package or move a piece that stands on the floor, click any open floor on the Layout screen and it goes there, lined up with the room's grid. One grid square is the size of a small spot.
- The piece shows under the mouse before you click: green where it fits, red where it does not, with an arrow for the way it will face. Floor too narrow to walk through beside it shows red.
- **Turn left** and **Turn right** on the panel turn the piece before you click. The `TurnLeft` and `TurnRight` keys do the same when you set them.
- A piece can't go on other furniture, in front of a door, where deliveries are put down, outside the home, in a part of the home that is not open yet, or in a room the game keeps it out of. A message says which.
- The game's own spots still work as before. A game spot that a freely placed piece stands in the way of can't be used until you move that piece.
- Furniture placed freely stays where you put it when you save and load the game.
- New settings: `Enabled`, `GridStep` and `DoorClearance` under `[FreePlacement]`.
- With Cheat Menu installed, its Mod tests tab has a **Dump floor in 5 seconds** button that saves every floor of the home with a screenshot to `BepInEx\floor-plan-dumps`, to help line up the grid.

## 0.2.3

- An arrow on the floor shows which way the selected spot faces, and turns with it.

## 0.2.2

- Red floor now also shows between two of the game's own spots that are too close to walk between, so you see it before you move furniture there.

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

- First version: a spot editor on the game's Layout screen. Add new furniture spots, move the game's own spots and change their size between small, medium and large.
- Wage Slave's, Student's and Warehouse Manager's homes each keep their own layout.
- Layouts are saved now; new and changed spots start working in the game in a later version.
- Made for Survival Log 1.1.20151.
