<p align="center"><img src="docs/images/custom-ranch-builder-logo.png" alt="Custom Ranch Builder" width="560"></p>

<h1 align="center">Custom Ranch Builder 2.4.0</h1>
<p align="center"><b>Slime Rancher 2</b> &nbsp; · &nbsp; <a href="https://github.com/ThatFinn/Starlight"><b>Starlight</b></a> × <a href="https://github.com/pyeight/SlimeRancher2Multiplayer"><b>Ranching Together</b></a></p>

<p align="center"><img alt="Version 2.4.0" src="https://img.shields.io/badge/Version-2.4.0-8264EF?style=for-the-badge"> <img alt="Starlight" src="https://img.shields.io/badge/Starlight-Prism-24BFC5?style=for-the-badge"> <img alt="Co-op" src="https://img.shields.io/badge/Ranching_Together-Co--op-EF69AD?style=for-the-badge"></p>

![Custom Ranch Builder 2.4.0 with Starlight and Ranching Together](docs/images/custom-ranch-builder-2.4.0.jpg)

Build a seaside ranch, turn a patch of the Rainbow Fields into a new trail, or put an entire island on the other side of a portal. Give the island its own weather, slimes and intercom stories. When friends come over, they can build with you or take a copy home as a DLL.

**[Install](#install) · [Worlds](#worlds) · [Expansions](#expansions) · [Scene Tool](#scene-tool) · [Ranch](#ranch-building) · [Creatures](#creatures) · [Missions](#missions) · [Map](#map) · [Co-op](#co-op) · [Controls](FEATURES.md#controls)**

<p align="center"><img src="docs/images/section-ribbon.svg" alt="Rainbow ribbon" width="100%"></p>

## Install

| Project | When to install it |
| --- | --- |
| **[Starlight ↗](https://github.com/ThatFinn/Starlight)** | Required for solo play and co-op. Use Starlight 5 with Prism. |
| **[Ranching Together ↗](https://github.com/pyeight/SlimeRancher2Multiplayer)** | Install on the host and every guest PC for co-op. |

1. Install MelonLoader 0.7.5 for Slime Rancher 2 and run the game once.
2. Follow the installation instructions for each project you need above.
3. With the game closed, put one copy of `CustomRanchBuilder.dll` in the game's `Mods` folder. Replace the old copy when updating.
4. Load your save and press **F5** or click **both sticks** on a controller. Open **Settings → Files → Backup** before replacing an existing build.

<!-- ![Builder home screen](docs/images/home.jpg) -->

| What would you like to make? | Start here |
| --- | --- |
| A separate island with its own sky and missions | **Worlds → + New world** |
| A playable addition to the existing ranch or a trail | **Expansions → + Capture area** |
| A reusable building you can place several times | **Prefabs → + Capture build** |
| A group of trees, a cliff or a bridge | **Scene → Scene Tool / Build and fly** |

---

## WORLDS

<p align="center"><img alt="WORLDS" src="https://img.shields.io/badge/WORLDS-24BFC5?style=for-the-badge"></p>

**F5 → Worlds → + New world** opens a Creation Studio. Name it, add an optional description and choose **Create and place portal**. Place the entrance at the ranch and walk through it. The studio starts with a 24 × 24 floor. Open **Scene** to build outward from there.

<!-- ![World library, local studios and active portal](docs/images/worlds.jpg) -->

New studios start closer to sea level and farther apart. Existing buildings stay at their saved coordinates.

### Edit a map

Choose **Edit map** beside a studio in **Worlds**. You can change its weather from the ranch. Choose **Select zones**, click at least three points around a landmark and press **Enter**. Give the area a name, pick a region icon and choose its color.

For an area players have to discover, turn on **Hide under clouds**. Pick an existing map node or use **+ Map node**. Fly to a spot players can reach and click the ground. The editor returns to the zone form so you can save it. **Esc** cancels placement. Players press **E** beside the node to uncover every zone linked to it.

When you export the world, the DLL includes the zone outlines, icons and map nodes. Each new save starts with the hidden zones covered, even if you uncovered them while testing.

### Set the atmosphere

In **Sky**, use **Day** and **Night** to set the two colors. The sky blends between them at sunrise and sunset. Reset **Night** to keep the same tint all day.

Open **Worlds** again from inside your studio. Choose a color swatch or mix the red, green and blue channels. Check the preview and select **Apply color**. **Reset** restores the selected setting.

| Tab | What you can change |
| --- | --- |
| **Sky** | Choose the sky color independently of the water. |
| **Sea** | Tint the ocean and the water on your world map. |
| **Clouds** | Set the cloud tint and the color around the edge of the map. |
| **Sun** and **Moon** | Give each its own color and set its size from 25% to 300%. |
| **Weather** | Choose an event and variant, change intensity and adjust rain, puddles or lightning. For slime rain, pick a regional, game or custom species. **Save** stores the settings, **Activate** starts the event and **Stop** ends it. |

<!-- ![World color controls and sun size](docs/images/world-environment.jpg) -->
<!-- ![Weather variants, intensity and slime rain](docs/images/weather.jpg) -->

Choose **Return to ranch** to leave. To revisit a studio, find it in **Worlds** and use **Place portal**. **Remove portal** takes down the connection and leaves the studio in your library.

### Share a world

1. Inside the studio, open **Worlds → Export world DLL**.
2. Enter the world name, description and creator. Open **Review credits**, check the terms and select **Accept and export DLL**.
3. Share the new DLL from `Mods`. The other player puts it in their own `Mods` folder alongside Custom Ranch Builder, launches the game and chooses **Worlds → Place portal** on your world.

Your studio stays editable. The published copy keeps its original creator, environment and missions. A player who builds on that copy can use **Export new version** to credit their additions.

<!-- ![World export and creator credits](docs/images/world-export.jpg) -->

---

## EXPANSIONS

<p align="center"><img alt="EXPANSIONS" src="https://img.shields.io/badge/EXPANSIONS-8264EF?style=for-the-badge"></p>

An expansion adds a build to an existing location. For example, you can send a friend your cliffside garden and let them choose where it fits on their ranch.

### Create an expansion DLL

1. Finish the build and open **F5 → Expansions → + Capture area**.
2. Left-click two opposite corners. Check the selection volume from above and from the side. Include the lowest floor and the tops of the tallest pieces. Press **Enter**.
3. Check the piece and spawner counts. Enter a title, author and description, then choose **Build DLL in Mods**.
4. Open **Mods folder** and share the DLL named after your expansion.

<!-- ![Two corners defining the expansion volume](docs/images/expansion-capture.jpg) -->
<!-- ![Expansion details and Build DLL in Mods](docs/images/expansion-export.jpg) -->

#<p align="center"><img src="docs/images/section-ribbon.svg" alt="Rainbow ribbon" width="100%"></p>

## Install a friend's expansion

Put the expansion DLL in `Mods`, start the game and open **F5 → Expansions → Refresh**. Find the expansion and choose **Open**.

- **Install** uses the original location. **Choose location** lets you position the build elsewhere.
- If the selection overlaps existing builds, **Keep and install** keeps them. **Remove and install** clears the listed pieces first. This can remove an entire stroke or polygon even if only part of it crosses the selection.
- **Installed** filters the library to expansions already in the save. **Save progress** captures your changes for a new copy. **Edit details** changes the title, author and description.

### Take just part of an expansion

Want the beach without the spawners? Open a standalone expansion and pick **Choose parts**. Select **Terrain**, **Scenery**, **Gameplay** or **All**. The grid faces north. Each number counts the pieces in that cell.

Pick one or more cells, then use **Original location** or **Choose location**. Confirm with **Add section** if asked. Open **M** to see the new terrain on your map. Sections leave existing builds in place. For missions and their rewards, install the full expansion.

**Ranch drones** can fly over or around a blocked stretch of an expansion. Leave room above the pickup and delivery points so they can climb and land.

<!-- ![Expansion library and installation review](docs/images/expansions.jpg) -->

---

## SCENE TOOL

<p align="center"><img alt="SCENE TOOL" src="https://img.shields.io/badge/SCENE_TOOL-EF69AD?style=for-the-badge"></p>

Open **F5 → Scene** and narrow the catalog by **Zone**, **Group** and **Type**. Search by name or pick a favorite. Choose **Scene Tool / Build and fly** for the compact editor. Its lower row lets you change zones and pick another model while you work.

Scene uses the game's translated model names when available. Models without a translation keep their catalog names.

<!-- ![Model catalog and zone filters](docs/images/scene-catalog.jpg) -->

| Action | Controls |
| --- | --- |
| Inspect the build | Toggle free camera with **F** or **F6**. Hold the right mouse button to look around and release it to use the cursor. |
| Select a group | Drag a rectangle with the left mouse button. **Ctrl + click** adds or removes individual pieces. |
| Transform it | **1** Move · **2** Rotate · **3** Free · **4** Scale. Choose **Snap** or **Continuous**. |
| Change the palette | **Ctrl + U** adjusts hue, saturation and lightness relative to each original color. You can shift a whole grove toward autumn colors and keep the differences between its trees. |
| Generate a palette | In **Ctrl + U**, choose **Random palette** to preview a coordinated set of colors. Roll again, compare with **View original**, then **Apply** to keep the set. |
| Correct a change | **Ctrl + Z** undoes it. **Ctrl + Y** redoes it. |

Use **Textures** for surface changes. Open **Shapes** to work with solids, water and lava. Duplicate a selection to repeat a section of fence or a row of trees.

<!-- ![Selection and transform handles](docs/images/scene-tool.jpg) -->
<!-- ![Hue, saturation and lightness preview](docs/images/color.jpg) -->

---

## RANCH BUILDING

<p align="center"><img alt="RANCH BUILDING" src="https://img.shields.io/badge/RANCH_BUILDING-E5A63F?style=for-the-badge"></p>

- **Plots** lets you buy and place corrals, gardens, coops, silos, incinerators and ponds. Open **My plots** to move or upgrade one.
- **Parts** groups building pieces by category. **Material & colour** opens the brush for finishing surfaces.
- **Free build** lets you draw floors and custom shapes. Use **Prefabs → + Capture build** to save a group of pieces under one name and place copies later.
- **Music** lets you choose a zone or an entire region and set a track for the morning, afternoon, night or the whole day.

<!-- ![Plots, parts and saved prefabs](docs/images/building.jpg) -->

## CREATURES

<p align="center"><img alt="CREATURES" src="https://img.shields.io/badge/CREATURES-62B96D?style=for-the-badge"></p>

**My slimes** lets you set color bands, appearance, diet, plorts and Slimepedia text. Use **Spawners** to place groups of slimes or animals. Add a Gordo to a path or hide a treasure pod with an item or blueprint. You can tie a pod to a mission so it appears when the player reaches that part of the story.

Open **Fashion Pods** in the slime editor to pair a hat with a face accessory. The two slots use the game's own items and icons. Radiant forms use a separate Prism palette for the Vacpack.

A single treasure pod can hold several rewards. Select items under **Contents**, set each quantity, then switch to **Blueprints** and pick the plans you want. The selections stay together when you change pages.

<!-- ![Custom slime editor and spawner groups](docs/images/creatures.jpg) -->

## MISSIONS

<p align="center"><img alt="MISSIONS" src="https://img.shields.io/badge/MISSIONS-8264EF?style=for-the-badge"></p>

Open **Worlds → Missions → Intercom** and place a terminal on level ground. Choose **+ Mission / phase**, pick a speaker and write the message. Ask for a delivery, send the player to a landmark or leave a letter to read.

Use **Phases · dialogue · co-op** to connect steps, set prerequisites, add a timer or require more players. Players approach the intercom and press **F** to read or turn in an order. Export the story with the world or use **DLL** in Missions to share the mission pack separately.

<!-- ![Intercom, dialogue and mission phases](docs/images/missions.jpg) -->

## MAP

<p align="center"><img alt="MAP" src="https://img.shields.io/badge/MAP-24BFC5?style=for-the-badge"></p>

Press **M** to see your builds. Expansions and loose scenery appear on the main map. A studio has its own chart with terrain, vegetation, water and lava. Look for plots, Gordos, treasure pods, intercoms and other players in the same world.


On a world map, hold the right mouse button and drag to pan. The chart follows the mesh of long rock formations and adds a colored edge where grass meets the cliff.

<!-- ![Custom world map and markers](docs/images/map.jpg) -->

## CO-OP

<p align="center"><img alt="CO-OP" src="https://img.shields.io/badge/CO-OP-EF69AD?style=for-the-badge"></p>

Use the same mod versions and world or expansion DLLs on each PC. The host places portals, manages plots and saves the ranch. Each player keeps their own camera and favorites. The host can lock guest editing in **Settings → Network**.

If a build looks out of date, a guest can choose **Request ranch snapshot** or the host can choose **Resend ranch**. [Starlight](https://github.com/ThatFinn/Starlight) handles shared save data and messages in [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer) sessions. Prism registers custom species and their products.

<!-- ![Ranching Together session and guest permissions](docs/images/network.jpg) -->

### Loading in 2.4.0

<p align="center"><img alt="Gameplay" src="https://img.shields.io/badge/Gameplay-Loading_modes-24BFC5?style=flat-square"></p>

Open **F5 → Settings → Gameplay → Loading mode**.

| Profile | Terrain | Objects | Extra wait limit |
| --- | ---: | ---: | ---: |
| **Low-end device** | 96 m | 48 m | 3 s |
| **Balanced** | 120 m | 72 m | 5 s |
| **Instant loading** | 156 m | 108 m | 8 s |

[Settings and controls](FEATURES.md)

---

## Building from source

Use the .NET 6 SDK, Starlight 5 and the interop assemblies generated by MelonLoader on your first launch.

```powershell
dotnet build CustomRanchBuilder.csproj -c Release -p:GameDir="C:\Games\Slime Rancher 2"
```

The output is `bin/Starlight/CustomRanchBuilder.dll`. A standard build discovers models in loaded scenes. If you already have a local scene index, pass its path with `-p:NativeSceneIndexPath="C:\CRB\native_scenes.tsv.gz"` to enable indexed lookups.

Custom Ranch Builder is a fan project for Slime Rancher 2 by Monomi Park. Thanks to the creators of [Starlight](https://github.com/ThatFinn/Starlight) and [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer).
