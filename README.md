# Custom Ranch Builder 2.4.0

Build a ranch, create a world, and share what you make in Slime Rancher 2. Custom Ranch Builder brings plots, scenery, gadgets, creatures, missions, weather and a custom map into one in-game menu.

This source release contains the mod code and its tests. Game files, extracted assets, generated catalogs, saves and dependency binaries are excluded.

## Get started

Install Slime Rancher 2, MelonLoader 0.7.5 and [Starlight](https://github.com/ThatFinn/Starlight). Install [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) if you want multiplayer. Everyone in a multiplayer session should use matching mod versions. Put the compiled `CustomRanchBuilder.dll` in the game's `Mods` folder and remove older copies of Custom Ranch Builder.

Press **F5** in game to open the builder. Open **Scene** to browse the game's models by zone, group and type. Place scenery, choose plots and structures, or open **Worlds** to create a studio and place its portal. Press **M** to open the map. Approach an intercom and press **F** to read or submit a mission.

In Scene Tool, use **F** or **F6** for free camera, **1–4** for move, rotate, free and scale, **Ctrl+click** to add or remove objects from the selection, **Ctrl+U** for hue, saturation and lightness, and **Ctrl+Z / Ctrl+Y** for undo and redo. Hold the right mouse button to look around while editing.

On a controller, press **L3 + R3** to toggle the menu, **LB / RB** to switch tabs and **LT / RT** to change pages. From the home screen, **X** opens Worlds and **Y** opens the controller guide. These button names follow Xbox layout.

## Worlds

Create a studio, place a portal and build a separate world. Set its sky, sea, clouds, sun, moon and weather. Rain, slime rain, thunder, wind and pollen have their own controls. Publish a world as a DLL so another player can install it. The author remains attached to the published world while players can build on top of it.

## Expansions

Capture a built area between two corners and export it as an expansion DLL. Install another creator's expansion through the menu. Expansion scenery appears on the main map, and missions can refer to expansion locations. Exported content uses references to the game's own models.

## Scene Tool

Browse native models by zone, group and type, then place and edit them in the world. Use free camera, move, rotate, scale, snap and duplicate. Select multiple objects with Ctrl+click or a drag rectangle. Ctrl+U adjusts hue, saturation and lightness while preserving the color differences in each selected object. The tool also supports material changes, water, lava, solid shapes, undo and redo.

## Plots, structures and gadgets

Place corrals, gardens, coops, silos, incinerators and ponds. Build structures and free shapes, save prefabs, paint surfaces and place gadgets. Plot upgrades and placed content are saved with the ranch.

## Spawners and custom slimes

Place creature spawners, Gordos and treasure pods. Edit custom slimes with appearance, diet, color bands, plorts and Slimepedia text. Treasure pods can contain items or blueprints and can be connected to missions.

## Missions and intercoms

Create dialogue and delivery stories with multiple phases. Requirements can include items, world or expansion discovery, earlier missions, time limits and a player count. Players interact through an intercom. Mission packs can be exported separately or included with a world.

## Maps and weather

Press M to view the current world. The custom chart draws terrain, rocks, vegetation, water, lava and placed objects with their own colors. It shows plots, remaining Gordos, treasure pods, intercoms and player markers. Cached chart sections are reused when the map reopens and refreshed when content changes.

## Multiplayer, interface and performance

Starlight supplies UI and shared data support. Ranching Together adds multiplayer support. The host owns the shared world and mission state. The menu has controller navigation and English, Spanish, Chinese, Russian, French and Portuguese translations. Loading work is spread across frames, and built scenery stays resident while walking to reduce repeated model loading.

## Building from source

The project targets .NET 6. Build with the game's MelonLoader generated interop assemblies and an official Starlight installation. Pass your own game directory to MSBuild.

```powershell
dotnet build CustomRanchBuilder.csproj -c Release -p:GameDir="C:\path\to\Slime Rancher 2"
```

The private native scene index is generated from a local game installation and is intentionally absent here. Builds from this checkout use the live scene scan where available. Some fast loading paths require that local index. No game asset or proprietary dependency is included in the repository.

## Project layout

- `src/` contains the mod source.
- `Catalog/Menu.tsv` contains menu translations, and `Catalog/Log.csv` contains translated log messages.
- `tests/` contains standalone checks for saves, maps, missions and other logic.

See [Features and controls](FEATURES.md) for an English guide to each major section. The Community Marketplace files are development source and are excluded from this build. Their endpoint configuration is empty.

Custom Ranch Builder is fan-made and is not affiliated with Monomi Park. Credits to [Starlight](https://github.com/ThatFinn/Starlight), [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer), MelonLoader and everyone who shared feedback.
