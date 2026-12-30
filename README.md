<p align="center"><img src="docs/images/custom-ranch-builder-logo.png" alt="Custom Ranch Builder logo" width="560"></p>

# Custom Ranch Builder 2.4.0

![Custom Ranch Builder 2.4.0 with Starlight and Ranching Together](docs/images/custom-ranch-builder-2.4.0.jpg)

Build wherever you want in Slime Rancher 2. Place plots and scenery, make new worlds, add slimes and missions, then share your creations.

---

## Get started

Install Slime Rancher 2, MelonLoader 0.7.5 and [Starlight](https://github.com/ThatFinn/Starlight). Install [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) if you want multiplayer. Everyone in a multiplayer session should use matching mod versions. Put the compiled `CustomRanchBuilder.dll` in the game's `Mods` folder and remove older copies of Custom Ranch Builder.

Press **F5** in game to open the builder. Open **Scene** to browse the game's models by zone, group and type. Place scenery, choose plots and structures, or open **Worlds** to create a studio and place its portal. Press **M** to open the map. Approach an intercom and press **F** to read or submit a mission.

In Scene Tool, use **F** or **F6** for free camera, **1–4** for move, rotate, free and scale, **Ctrl+click** to add or remove objects from the selection, **Ctrl+U** for hue, saturation and lightness, and **Ctrl+Z / Ctrl+Y** for undo and redo. Hold the right mouse button to look around while editing.

On a controller, press **L3 + R3** to toggle the menu, **LB / RB** to switch tabs and **LT / RT** to change pages. From the home screen, **X** opens Worlds and **Y** opens the controller guide. These button names follow Xbox layout.

---

## WORLDS

Create a world with its own scenery, weather and missions, then connect it to your ranch with a portal.

1. Open **F5 → Worlds → + New world**. Give your Creation Studio a name and optional description. It starts with a **24 × 24** floor.
2. Choose **Create and place portal**, enter the world and build with Scene Tool, plots, structures, spawners and missions. Use **Return to ranch** to leave or **Remove portal** to change the entrance.
3. Inside your world, use the **Sky**, **Sea**, **Clouds**, **Sun** and **Moon** tabs to set their colors. The sun and moon also have size controls. Open **Weather** for rain, slime rain, thunder, wind and pollen settings.
4. When you are ready to share, choose **Export world DLL**. The world can be installed by another player and reached through its portal. Use **Export new version** after updating a published world.

The world keeps its own builds, map and missions. Its published content stays associated with its creator, while players can add their own builds. In multiplayer, the host manages shared world settings.

---

## EXPANSIONS

Turn a section of your ranch into a standalone expansion that other players can install.

1. Build the area you want to share, then open **F5 → Expansions → My maps → Capture map between two corners**.
2. Mark opposite corners around the build. You can mark them from free camera, including from the air. Press **Enter** to save the captured area.
3. Select the saved map and choose **Build DLL**. The mod writes the expansion DLL to the game's `Mods` folder. Share that DLL with another player.
4. The recipient puts the DLL in their own `Mods` folder. They can open **F5 → Expansions → Installed** to review and install it, or choose **Place somewhere else** to pick another location. **Refresh library** checks for newly added maps.

An expansion can include scenery and placed objects, and its area appears on the main map. Missions can refer to expansion locations. The package references the game's own models instead of bundling extracted game assets.

---

## SCENE TOOL

Browse native models by zone, group and type, then place and edit them in the world. Use free camera, move, rotate, scale, snap and duplicate. Select multiple objects with Ctrl+click or a drag rectangle. Ctrl+U adjusts hue, saturation and lightness while preserving the color differences in each selected object. The tool also supports material changes, water, lava, solid shapes, undo and redo.

---

## Plots, structures and gadgets

Place corrals, gardens, coops, silos, incinerators and ponds. Build structures and free shapes, save prefabs, paint surfaces and place gadgets. Plot upgrades and placed content are saved with the ranch.

---

## Spawners and custom slimes

Place creature spawners, Gordos and treasure pods. Edit custom slimes with appearance, diet, color bands, plorts and Slimepedia text. Treasure pods can contain items or blueprints and can be connected to missions.

---

## Missions and intercoms

Create dialogue and delivery stories with multiple phases. Requirements can include items, world or expansion discovery, earlier missions, time limits and a player count. Players interact through an intercom. Mission packs can be exported separately or included with a world.

---

## Maps and weather

Press M to view the current world. The custom chart draws terrain, rocks, vegetation, water, lava and placed objects with their own colors. It shows plots, remaining Gordos, treasure pods, intercoms and player markers. Cached chart sections are reused when the map reopens and refreshed when content changes.

---

## Multiplayer, interface and performance

Starlight supplies UI and shared data support. Ranching Together adds multiplayer support. The host owns the shared world and mission state. The menu has controller navigation and English, Spanish, Chinese, Russian, French and Portuguese translations. Loading work is spread across frames, and built scenery stays resident while walking to reduce repeated model loading.

---

## Building from source

The project targets .NET 6. Build with the game's MelonLoader generated interop assemblies and an official Starlight installation. Pass your own game directory to MSBuild.

```powershell
dotnet build CustomRanchBuilder.csproj -c Release -p:GameDir="C:\path\to\Slime Rancher 2"
```

The optional native scene index is generated locally from the game. Without it, scene models use the live scan and some loading paths are slower. The index and game assets are not distributed here.

---

## Project layout

- `src/` contains the mod source.
- `Catalog/Menu.tsv` contains menu translations, and `Catalog/Log.csv` contains translated log messages.
- `tests/` contains standalone checks for saves, maps, missions and other logic.

See [Features and controls](FEATURES.md) for the full menu guide. The Community Marketplace is currently disabled.

Custom Ranch Builder is fan-made and is not affiliated with Monomi Park. Credits to [Starlight](https://github.com/ThatFinn/Starlight), [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer), MelonLoader and everyone who shared feedback.
