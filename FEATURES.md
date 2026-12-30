# Features and controls

Custom Ranch Builder runs inside Slime Rancher 2. The menu opens with **F5**. Choose a section from the home screen, then return to the game to place or edit objects. The game supplies the models and textures at runtime.

## Building

**Scene Tool** offers native scenery models with zone, group and type filters. You can place models, move them, rotate them, change scale, adjust textures and colors, and save favorites. Free camera helps position objects away from the player. Multiple selection supports Ctrl+click and a drag rectangle. Ctrl+U opens hue, saturation and lightness controls for the selected objects. The edit panel also includes undo and redo.

**Plots and structures** let you place ranch plots and building pieces. Plots include corrals, gardens, coops, silos, incinerators and ponds. The menu also has prefabs, free building, paint and gadget tools. Expansions can be captured from a selected area and exported for another installation.

## Worlds and maps

**Worlds** creates a separate build area connected by portals. Configure sky, sea, clouds, sun, moon and weather for each world. Weather options include rain, slime rain, thunder, wind and pollen. The world can be exported as a DLL for others to install.

**Map** opens with **M**. Custom areas use a generated chart based on placed scenery. Terrain color, rock, vegetation, water and lava contribute to the chart. The map can show the player, other players in the same world, plots, Gordos, treasure pods and mission markers. Completed chart sections are cached so reopening the map can reuse them.

## Creatures and missions

**Spawners** place creatures in the world. They include Slime Rancher 2 creatures, custom slimes, Gordos and treasure pods. A custom slime can have its own colors, appearance, diet, plort and Slimepedia text.

**Missions** use intercoms. A mission can have dialogue, delivery requirements, location discoveries, multiple phases, prerequisites, a timer and a player count requirement. Walk up to an intercom and press **F** to interact. Missions can be packaged with a world or exported separately.

## Multiplayer

Starlight supplies the mod UI and shared data support. Ranching Together is optional for multiplayer. The host owns shared world state. Players in a session should install compatible versions of the game, Starlight, Ranching Together and Custom Ranch Builder.

## Controls

| Input | Action |
| --- | --- |
| F5 | Open or close the builder menu |
| M | Open the map |
| F near an intercom | Interact with a mission |
| F or F6 in Scene Tool | Toggle free camera |
| 1, 2, 3, 4 in Scene Tool | Move, rotate, free, scale |
| Ctrl+click | Add or remove an object from the selection |
| Ctrl+U | Hue, saturation and lightness |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Hold right mouse button | Look around while editing |
| L3 + R3 | Open or close the menu on a controller |
| LB / RB | Change menu tabs |
| LT / RT | Change pages |
| X / Y on the home screen | Open Worlds / controller guide |

## Building and data

`CustomRanchBuilder.csproj` compiles the mod from `src/`. The `tests/` folder contains separate checks and is excluded from the mod DLL. `Catalog/Menu.tsv` contains UI translations. The Community Marketplace source is included for development, but its network files are excluded from this build and its endpoint configuration is empty.

The native scene index, asset catalogs and any game content are generated from an individual's game installation and are excluded from this repository. The source builds without those private files. Features that require their fast lookup path will need a locally generated index.
