![Downloads](https://img.shields.io/github/downloads/hankhulerygit/Hank-Mod-Pack/total?label=downloads&color=orange)
![Users who agreed to be counted](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fabacus.jasoncameron.dev%2Fget%2Fhank-mod-pack%2Fusers&query=%24.value&label=users%20(opt-in)&color=blue)
![Updates installed from the game (opt-in)](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fabacus.jasoncameron.dev%2Fget%2Fhank-mod-pack%2Fdownloads&query=%24.value&label=updates%20from%20the%20game%20(opt-in)&color=green)

## Counting

The pack asks once, in game, whether it may count you (R1 = accept, L1 = refuse). It is only used to know roughly how many people use it: one anonymous +1 on a public counter (also +1 when you install an update from the game menu), nothing personal. The two badges at the very top show these public totals on this page: *users (opt-in)* only counts the people who accepted. Nobody is named or identifiable; you only see the totals.

# Hank Mod Pack

![Hank Mod Pack overview](overview.png)

One mod (`HankModPack.dll`) for the game Jibbers, made of several features: the quick menu (hold D-pad down), free look, play cameras
(POV / Follow cam / Drone), HUD themes, Input Visualizer, the replay editor (effects, lights, drones, cameras), Improved Spawn,
trick banners, Fun overlays and custom objects (with the winch).

Project and updates: https://github.com/hankhulerygit/Hank-Mod-Pack - install from Options > Mods > Install and update mods, then restart.
At launch the pack checks `update/HankModPack.dll` in that repository; `JibbersMods/Hank Mod Pack/update.json` sets `ask` (default), `auto` or `off`.
What changed: [CHANGELOG.md](CHANGELOG.md).

**Every folder of the source has its own README.md, and the folders the mod writes in the game (`JibbersMods/Hank Mod Pack`) have a README.txt.** This file explains the root.

## Files at the root

| File | What it is for |
|---|---|
| `HankModPack.cs` | the mods of the pack (each has its entry in Options > Mods) and the loading of their settings |
| `HankModPack.csproj` | the project: version, embedded files (fonts, drone, assets) |
| `ModUpdater.cs` | the self-updater (GitHub) and the "update available" message |
| `PackFiles.cs` | where the pack keeps its files (`JibbersMods/Hank Mod Pack`) and its one-time steps (`state.txt`) |
| `PackReadmes.cs` | writes a README.txt in each folder of `JibbersMods/Hank Mod Pack` |
| `PlayCameras.cs` | the three play cameras (POV, Follow cam, Drone) and their settings |
| `CameraCallbacks.cs`, `CameraOwnership.cs` | one camera hook shared by the features; who may drive the camera |
| `LoadGate.cs` | "the game is really playable" (HUD and overlays wait for it) |
| `HankFonts.cs` | the font of the windows and of the HUD (fonts carried by the DLL) |
| `Toast.cs` | short messages at the top of the screen |
| `UiVisibility.cs`, `ObjectRoots.cs`, `StateOverrides.cs`, `BackgroundActions.cs`, `CleanupActions.cs` | helpers: hide/restore UI, keep game objects alive, restore overridden values, ordered cleanup |
| `Hank_Object_Importer.html` | the importer tool (embedded in the DLL, written as `Hank Object Importer.html` at the root of `JibbersMods/Hank Mod Pack`): converts a 3D model (FBX, OBJ+MTL, GLB, GLTF, DAE, STL, PLY, ZIP or folder) to `.obj` and renames its textures for Custom Objects (`Name_base.png` ...); unzip its ZIP into `Custom Objects` |
| `CHANGELOG.md` | the list of changes of each version |
| `overview.png` | the picture above |

## Folders

| Folder | Content |
|---|---|
| `CustomObjects/` | your 3D objects for the object dropper and the winch |
| `Fonts/` | the fonts carried by the DLL |
| `Guide/` | the small "D-pad down: quick menu" reminder shown while playing |
| `Hud/` | the HUD themes, the drone model and the starter lamps |
| `ImprovedReplayEditor/` | the replay editor: effects timeline, lights, drones, replay cameras |
| `ImprovedSpawn/` | the spawn menu and spectator camera |
| `Input/` | reading and blocking the game's controls (Rewired) |
| `LookAround/` | free look, the quick menu and its windows |
| `Overlay/` | trick banners, Fun overlays, GIF / video / sound playback |
| `PadOverlay/` | the Input Visualizer (drawn controller) |
| `QuickMenu/` | the quick menu panel, buttons and mouse pointer |

Original mod author: Hank / hankhulerygit. Code: GPL-3.0-only; the bundled NLayer decoder keeps its MIT license.
