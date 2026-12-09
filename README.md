![Downloads](https://img.shields.io/github/downloads/hankhulerygit/Hank-Mod-Pack/total?label=downloads&color=orange)
![Users who agreed to be counted](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fabacus.jasoncameron.dev%2Fget%2Fhank-mod-pack%2Fusers&query=%24.value&label=users%20(opt-in)&color=blue)
![Updates installed from the game (opt-in)](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fabacus.jasoncameron.dev%2Fget%2Fhank-mod-pack%2Fdownloads&query=%24.value&label=updates%20from%20the%20game%20(opt-in)&color=green)

## Counting

The pack asks once, in game, whether it may count you (R1 = accept, L1 = refuse). It is only used to know roughly how many people use it: one anonymous +1 on a public counter (also +1 when you install an update from the game menu), nothing personal. The two badges at the very top show these public totals on this page: *users (opt-in)* only counts the people who accepted. Nobody is named or identifiable; you only see the totals.

# Hank Mod Pack

![Hank Mod Pack overview](overview.png)

One mod (`HankModPack.dll`) for the game Jibbers, made of several features: the quick menu (hold D-pad down), free look, play cameras (POV / Follow cam / Drone), HUD themes, Input Visualizer, the replay editor (effects, lights, drones, cameras), Improved Spawn, trick banners, Fun overlays and custom objects (with the winch).

**Install:** Options > Mods > Install and update mods, then restart the game.
**Updates:** at launch the pack checks `update/HankModPack.dll` in this repository; `JibbersMods/Hank Mod Pack/update.json` sets `ask` (default), `auto` or `off`. On the game menu, a message shows what changed; Triangle (pad) or Alt Gr (keyboard) installs it.
**What changed:** [CHANGELOG.md](CHANGELOG.md). **Source code:** [src](src).

Problem? Send the file `jibbers_hotload.log`.

Original mod author: Hank / hankhulerygit. Code: GPL-3.0-only; the bundled NLayer decoder keeps its MIT license.
