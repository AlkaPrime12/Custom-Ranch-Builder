# Custom Ranch Builder 2.4.0

Build a ranch, create a world, and share what you make in Slime Rancher 2. Custom Ranch Builder brings plots, scenery, gadgets, creatures, missions, weather and a custom map into one in-game menu.

This source release contains the mod code and its tests. Game files, extracted assets, generated catalogs, saves and dependency binaries are excluded.

## Get started

Install Slime Rancher 2, MelonLoader 0.7.5 and [Starlight](https://github.com/ThatFinn/Starlight). Install [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) if you want multiplayer. Everyone in a multiplayer session should use matching mod versions. Put the compiled `CustomRanchBuilder.dll` in the game's `Mods` folder and remove older copies of Custom Ranch Builder.

Press **F5** in game to open the builder. Open **Scene** to browse the game's models by zone, group and type. Place scenery, choose plots and structures, or open **Worlds** to create a studio and place its portal. Press **M** to open the map. Approach an intercom and press **F** to read or submit a mission.

In Scene Tool, use **F** or **F6** for free camera, **1–4** for move, rotate, free and scale, **Ctrl+click** to add or remove objects from the selection, **Ctrl+U** for hue, saturation and lightness, and **Ctrl+Z / Ctrl+Y** for undo and redo. Hold the right mouse button to look around while editing.

On a controller, press **L3 + R3** to toggle the menu, **LB / RB** to switch tabs and **LT / RT** to change pages. From the home screen, **X** opens Worlds and **Y** opens the controller guide. These button names follow Xbox layout.

## What is in 2.4.0

- **Worlds and portals.** Create independent worlds, edit sky and weather, build scenery, and export worlds or expansion areas as mod DLLs.
- **Custom map.** Shows custom terrain and placed objects alongside world markers. It keeps a cached chart, updates edited areas, and draws expansion areas on the main map.
- **Scene Tool.** Browse native models, place and edit objects, select groups, adjust their colors, cut or combine shapes, and work with water and lava.
- **Plots and creatures.** Place working plots, spawners, Gordos, treasure pods and custom slimes.
- **Missions.** Create intercom stories with dialogue, deliveries, location discoveries, prerequisites and phases. Export them with a world or as a separate mission pack.
- **Multiplayer.** Uses Starlight for shared mod data and integrates with Ranching Together when it is installed. The host controls shared world and mission state.
- **Performance and interface.** Progressive loading, retained scenery while moving, cached map sections, quicker group selection, controller navigation and six menu languages.

## Building from source

The project targets .NET 6. Build with the game's MelonLoader generated interop assemblies and an official Starlight installation. Pass your own game directory to MSBuild.

```powershell
dotnet build CustomRanchBuilder.csproj -c Release -p:GameDir="C:\path\to\Slime Rancher 2"
```

The private native scene index is generated from a local game installation and is intentionally absent here. Builds from this checkout use the live scene scan where available. Some fast loading paths require that local index. No game asset or proprietary dependency is included in the repository.

## Project layout

- `src/` contains the mod source.
- `Catalog/Menu.tsv` contains original menu translations.
- `tests/` contains standalone checks for saves, maps, missions and other logic.

See [Features and controls](FEATURES.md) for an English guide to each major section. The Community Marketplace files are development source and are excluded from this build. Their endpoint configuration is empty.

Custom Ranch Builder is fan-made and is not affiliated with Monomi Park. Credits to [Starlight](https://github.com/ThatFinn/Starlight), [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer), MelonLoader and everyone who shared feedback.
