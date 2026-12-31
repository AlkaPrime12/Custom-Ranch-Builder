# Controls and settings · 2.4.0

**Required** · [Starlight](https://github.com/ThatFinn/Starlight) &nbsp; **Co-op** · [Ranching Together](https://github.com/pyeight/SlimeRancher2Multiplayer)

[Worlds](README.md#worlds) · [Expansions](README.md#expansions) · [Scene Tool](README.md#scene-tool) · [Missions](README.md#missions) · [Co-op](README.md#co-op)

## Controls

| Keyboard and mouse | Action |
| --- | --- |
| **F5** | Open or close the builder |
| **M** | Open the map |
| **F** near an intercom | Read a message or submit an order |
| **F** or **F6** in Scene Tool | Toggle free camera |
| Hold right mouse button | Look around. Release to use the cursor. |
| Left-click or drag | Select an object or draw a selection rectangle |
| **Ctrl + click** | Add an object to the selection or remove it |
| **1** / **2** / **3** / **4** | Move / rotate / free / scale |
| **Ctrl + U** | Preview hue, saturation and lightness adjustments |
| **Ctrl + Z** / **Ctrl + Y** | Undo / redo |
| **Enter** in expansion capture | Confirm the volume after marking both corners |

### Controller

The home shortcuts use the physical positions shown below. Open **Settings → Controls → Controller guide** to check the detected controller.

| Action | Xbox | PlayStation |
| --- | --- | --- |
| Toggle the builder | Click both sticks | L3 + R3 |
| Change tabs | LB / RB | L1 / R1 |
| Change pages | LT / RT | L2 / R2 |
| Open Worlds from Home | X | Square |
| Open the guide from Home | Y | Triangle |

<!-- ![Controller guide and detected layout](docs/images/controller.jpg) -->

## Loading modes

Open **F5 → Settings → Gameplay**. Choose **Loading mode** to cycle through the three profiles. The figures below apply to standard-size models, measured horizontally from your arrival point. Large objects get extra reach so a floor can load even when its center is farther away.

| Profile | Nearby terrain | Nearby objects | Maximum extra wait requested by CRB |
| --- | ---: | ---: | ---: |
| Low-end device | 96 m | 48 m | 3 s |
| Balanced | 120 m | 72 m | 5 s |
| Instant loading | 156 m | 108 m | 8 s |

The timer starts when the game is ready to dismiss its loading screen. The game's own loading time is separate. Low-end device and Balanced release the screen when nearby builds are ready. Instant loading also gives the map time to finish within the same limit. A guest waiting for the host's first snapshot can enter gameplay before it arrives.

After entry, the next pass reaches 205 m for terrain and 144 m for scenery. The remaining scenery in the active world follows in batches. **Distance loading** limits when distant harvestable plants start up. Placed scenery stays in memory while you walk around that world. A portal destination or a nearby co-op player can take priority.

<!-- ![Loading profile and arrival distances](docs/images/loading.jpg) -->

## Settings

| Tab | What you can do |
| --- | --- |
| **General** | Choose a theme and language, show spawners and snap points, or change local caching and distance loading. |
| **Gameplay** | Pick a loading profile, change building costs, hide original plots, toggle edit prompts or open the building guide. |
| **Controls** | Rebind shortcuts and open the controller guide. |
| **Files** | Back up the ranch, export a build, rename saved copies or import a pack. Back up before replacing or clearing a build. |
| **Network** | Check who is connected, review model and spawner counts, request or resend the ranch and manage guest editing. |

The menu supports English, Spanish, Simplified Chinese, Russian, French and Portuguese.

## Moving a build to another save

| What to keep | Where to go |
| --- | --- |
| A studio with its own sky, weather and missions | [Worlds → Export world DLL](README.md#share-a-world) |
| A selected part of the existing map | [Expansions → + Capture area](README.md#create-an-expansion-dll) |
| The missions for a location | [Worlds → Missions → DLL](README.md#missions) |
| A backup of your ranch builds | **Settings → Files → Backup** |

Use **Merge** to bring a saved pack into the current build. **Replace** swaps the current build for the selected one. In co-op, the host handles these operations.

## Multiplayer troubleshooting

1. Compare versions and installed world and expansion DLLs on both computers.
2. Check **Settings → Network**. If editing is locked, the host can choose **Allow building**.
3. If objects are missing after joining, choose **Request ranch snapshot** on the guest. The host can also choose **Resend ranch**.
4. If two players change the same object at once, check the version accepted by the host before editing it again.

For a loading issue, enable **Diagnostic log** in General. Look for the `[WorldMap] Native loading` entry in the MelonLoader log. `CRB wait` measures the extra delay at the end of native loading. `pending` reports queued model work, and `chart` shows whether map preparation finished by then.
