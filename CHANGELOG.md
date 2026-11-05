# Changelog

## 0.2.4

- With Cheat Menu installed, its Mod tests tab has a Dump floor button that saves each floor of your home to `BepInEx/floor-plan-dumps`, for planning spots.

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
