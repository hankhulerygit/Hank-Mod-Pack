# Hank Mod Pack changelog

## 1.9.82
- Adding a keyframe on the game's own timeline now also adds an effect keyframe at that frame (empty; it can be deleted afterwards).

## 1.9.81
- The small corner windows (the "L3 R3 guide" hint and the FX timeline hint) are bigger, and the FX hint is wider so nothing is cut.

## 1.9.80
- FX timeline pad focus: Square adds an effect keyframe at the playhead (empty, stays on the timeline: Cross opens it, Triangle deletes it) instead of opening the effects window.

## 1.9.79
- Effects window: in the Weather / Lights sub tab list, Square now adds the keyframe for the highlighted sub tab only (it used to add the whole tab). On the tab header nothing is added.
- FX timeline pad focus: the game's own replay buttons are now muted too, so Triangle deletes the selected effect without opening the game's camera settings (and Square no longer adds a game keyframe).

## 1.9.78
- Effects window: each sub tab of Weather (Time, Sun, Moon, Clouds, Snowfall, Fog, Powder) and of Lights (each lamp, Free Light, Drone Light) now has its own keyframe. Add keyframe (Square), Delete (Triangle), Copy / Paste / Duplicate and the KEY badge only touch the sub tab that is open, instead of switching everything on at once.

## 1.9.77
- FX timeline: one picture per effect, stacked above each keyframe (Weather on top, the last tab of the window next to the track): Weather = cloud and sun, its sub tabs have their own (clock, sun, moon, cloud, snowflake, fog, powder), Camera Shake = ripples, Follow cam = camera, POV = eye, Lights = the bulb (one colour per light), the other tabs a coloured circle. A tab without values shows nothing.
- With the pad on the FX timeline (L1 + R1): D-pad up / down goes up through the effects of the keyframe under the playhead (and back down to the track); Cross opens the effects window on that effect; Cross held + left / right moves only that effect (it joins the keyframe at the new frame or makes one), or the whole keyframe when you are on the track; Triangle deletes the selected effect (or the keyframe on the track).

## 1.9.76
- FX timeline: the light bulbs are bigger and hang above the bar (also for keyframes with only lights); the clickable area covers them.

## 1.9.75
- Guide: the lights step has one line per light and no longer mentions sway.

## 1.9.74
- Guide: the "add an effect keyframe" step shows L1 + R1 together.

## 1.9.73
- Guide: first step lets you choose English or Français (L1 / R1, Cross to continue); the choice is kept and also applies to the replay guide. The rest of the mods stays in English.
- Guide: the last step shows the real way to open it again (D-pad down held, Options, then Triangle).

## 1.9.72
- Guide: Quick Actions step updated (one command per button, no sets).

## 1.9.71
- Input visualizer: if it was on in the game it stays on when a replay opens.

## 1.9.70
- FX timeline moved above the game's whole replay window (above Exit Replay): the game's own keyframes are no longer hidden; bulbs hang above the round icons; the FX logo is next to the start of the track; the game's bar is no longer lifted.
- Opening an effect keyframe (Cross on the pad, or a click) opens the effects window on its Keyframes settings tab instead of Weather.

## 1.9.69
- FX timeline: when the pad is on it (L1 + R1), the mouse is over it or its effects window is open, the track gets an outline in the theme colour and the FX logo turns white.

## 1.9.68
- In-game guide much simpler: quick menu, Quick Actions, Player spawn (D-pad up only after a first respawn on the player), Settings.

## 1.9.67
- Binds and buttons: R3 is shown as "Look behind" (fixed, with the red cross) instead of "free".

## 1.9.66
- Guide: the Quick Actions step explains how to assign a command to a button.

## 1.9.65
- Guide: Quick Actions, Spawn menu and Settings each have their own step.

## 1.9.64
- Guide: shorter steps (both guides).

## 1.9.63
- The FX label is now always inside the game's panel, at the start of the FX track.

## 1.9.62
- The small hint windows of the replay (guide reminder, effects timeline) are much smaller.

## 1.9.61
- Guide: new step saying every button can be changed and what can be bound (commands, cameras, quick actions, mod options...). The settings steps are shortened: just open the camera settings, then one step per camera that asks to press R1 for the next camera tab (the window hides until you did it).
- Guide: it now runs every frame whatever the camera (it could stop answering while the camera settings were open).

## 1.9.60
- Replay: a small reminder at the bottom left (L3 + R3: guide).
- FX timeline with the pad: L1 + R1 together puts the pad on the FX timeline (hint at the bottom right): D-pad left / right scrub (hold L2: x10), L1 / R1 previous / next effect keyframe, Square adds an effect keyframe at the playhead and opens the effects window, Cross opens it on the keyframe under the playhead, Triangle deletes it, Circle or D-pad up leave. The Share / Back button is no longer used.

## 1.9.59
- FX timeline: now right under the game's bar; the game's bar is lifted a few pixels so the effect icons are no longer over the play buttons (put back when the replay closes).

## 1.9.58
- Guide: when a step asks for an action (open the quick menu, open the settings), Cross hides the window so you can do it, and the next step opens once it is done. The window is now on the right so it does not cover the quick menu.

## 1.9.57
- Guide: button pictures instead of button names, no more duplicated lines.

## 1.9.56
- Step by step guide: opens by itself the first time a game starts (single or multi) and explains the quick menu, its Settings (camera settings with POV / Follow cam / Drone, Binds, Theme) and the other tools. Cross / A = next, Circle / B = back, Start = quit.
- A second guide for the replay editor opens the first time a replay is opened: effect keyframes step by step, the effects window, lights (Free / Drone Light, sway), the FX timeline, deleting.
- Read it again: quick menu > Settings > Guide (Y); in a replay press L3 + R3 together (or H on the keyboard).

## 1.9.55
- A small outlined "FX" mention at the start of the FX timeline, in the colour of the chosen HUD theme (on the left of the timeline when there is room on screen, otherwise just inside its start).

## 1.9.54
- Fixed a load error introduced in 1.9.50 (the "Clear Effects Keyframes" click hook used an unsupported hook type and stopped the rest of the effects editor from loading: keyframe-panel rows, delete buttons...). It is now a proper detour, in its own try block.
- FX timeline navigation now goes through the game's own progress bar (clothes and everything follow, no stutter); if the bar does not move the replay it falls back to writing the clock. The bar's actions are logged ("progress bar action ...").
- Effects window keyboard shortcuts for every pad button: Up/Down, Left/Right, Enter (A), Backspace (B), Insert (X, add keyframe), Delete (Y, delete keyframe), comma (L3, duplicate), period (R3, duplicate all), PageUp/PageDown (L1/R1, tab or previous/next key), Shift (L2, bigger steps), Ctrl (hold A, move a keyframe), E (open the window / the FX timeline).
- The legends of the window show the keyboard keys when the keyboard or mouse was used last, and the pad buttons when the pad was.
- Moving effect keyframes is logged to help diagnose.

## 1.9.53
- Gamepad access to the FX timeline without any keyframe panel: press Back / Select (a reminder is shown in the replay). RT with the mouse over the timeline still works.

## 1.9.52
- Update message: the "ignore" line now shows the button pictures (Circle / B, Esc) instead of text.

## 1.9.51
- Effects window: hold D-pad up / down to keep scrolling through the rows without releasing.

## 1.9.50
- Effects window, Lights: "Drone Light" is now its own entry next to Map Lights, Head Lamp, Cam Lamp and Free Light (drone lights are no longer in the Free Light list; L1 / R1 change light inside each list).
- Light sway for every free light and drone light (also keyframable and saved in sets): Sway angle up to 180 deg, Sway speed up to 8 Hz, Sway position up to 30 m.
- Effects window: long lists scroll (12 rows at a time) so the text stays big.
- Replay menu: "Clear Effects Keyframes" button under "Clear Keyframes" (press twice, like the other delete-all).

## 1.9.49
- FX timeline mouse: positions are now converted to real screen pixels (the canvas mode is detected), and every click is logged ("TLFX: click at ...") to help diagnose.
- The effects window opens with RT again from a game keyframe panel (R3 no longer opens it); without a game keyframe, RT opens it only with the mouse over the FX timeline.
- Effects window: two new tabs, "Delete keyframe" and "Delete ALL keyframes", with clickable rows.

## 1.9.48
- The "new version is available" message now says "Circle / B or Esc to ignore" under the install buttons (those keys already dismissed it).

## 1.9.47
- Effects window without a game keyframe: RT opens it again, but only while the mouse cursor is over the FX timeline (R3 still opens it from a game keyframe panel).

## 1.9.46
- The effects window in the replay now opens with R3 instead of RT (RT is the game's replay FOV).

## 1.9.45
- Effect keyframes can be moved: hold the mouse on one on the FX timeline and drag it; with the gamepad (effects window opened with RT, tab list) hold A / Cross and press D-pad left / right. Releasing A without moving still opens the tab as before.

## 1.9.44
- FX timeline navigation without any game keyframe: click or drag on the FX timeline (mouse) to move the playhead; click a keyframe icon to go to it and open the effects window. Gamepad: press RT with the mouse over the FX timeline (no keyframe panel open) to open the effects window; in its tab list, D-pad left / right scrub the playhead (hold to speed up, L2 faster), LB / RB jump to the previous / next effect keyframe, X adds a keyframe at the playhead, B closes.

## 1.9.43
- The "updated to ..." window shown after an update now uses smaller text so the whole what's-new list fits, and stays on screen until you press B / Circle / Esc; it also closes by itself when a menu opens or a game starts.

## 1.9.42
- Improved Spawn: respawning with D-pad up while a player is chosen puts you at their position with the game's own spawn speed and angle (their speed and angle are no longer copied). New setting "D-pad up respawn: the game's normal speed" (on by default); any other respawn still copies their motion as before.

## 1.9.41
- Removed all the multiplayer features: the Group (relay, Ctrl+G panel, pad window, invitations, quick-menu Group button and join shortcut, game player list roster) and the sharing of free lights with other players (Steam party). The rear-view button (R3) is back to looking behind. Free lights, drone lights and saved light sets are unchanged and local.

## 1.9.40
- Group: a permanent free relay for everybody (Render): the relay runs WebSocket-only when hosted on a web platform, and the mod waits up to 70 s for the first connection (the free host wakes up in 30-60 s). Anyone with the mod just makes a group. README: step-by-step setup.

## 1.9.39
- Gamepad, Free Light list: on the "Saved set" row, L1 / R1 change the saved set (elsewhere in the list they change the light).
- Relay host: `hank-host.js` uses ssh (localhost.run, nothing to install, no account) when cloudflared is not found.

## 1.9.38
- Free lights: saved sets, per map. "Save the lights as a new set" (or under a name in the mouse menu), then load a set later (replacing the current lights, or adding to them), overwrite or delete it. Everything is saved: position, aim, colour, intensity, lens, shadows, drone settings and model. Sets are in JibbersMods\Hank Mod Pack\Light Sets.json. A loaded set stays in the game (Leave in game) and becomes keyframes in a replay.

## 1.9.37
- Drone light: its settings are effect keyframes. Change a setting at the playhead and a keyframe is made there; the drone blends from one setting to the next through the replay (move it closer, change the angle, start an orbit...). "Place a drone light" button (a light that follows the rider from the start). In the game, the drone is moved by the game camera's update, so it flies with the rider while you play.

## 1.9.36
- Drone light reworked: the same settings as the Drone camera (distance, altitude, angle around the rider, aim height, reactivity, lead-ahead, orbit, hover drift, bank into turns, shake) plus a drone model: none, a simple drone built from shapes (spinning rotors, banks and leans), or a drone from the game when one without scripts is found in the scene (otherwise the simple one). Model size setting. The light aims at the rider by default.

## 1.9.35
- Free Light: "Follow the rider (drone)". The light flies with the rider, in the game and in the replay, at an offset (right / up / forward of his travel direction) with a reactivity (inertia) and a hover. It stays in the game (Leave in game is switched on) and can be combined with "Aim at the rider". New light settings: right/left, height, forward/back, reactivity, hover.

## 1.9.34
- Gamepad, Free Light list: L1 / R1 change the selected free light (instead of changing tab while that list is open).

## 1.9.33
- Free light "Aim at the rider": it now aims at the rider of the replay (the one the replay camera follows), not the game's live rider, and follows its movement from frame to frame.

## 1.9.32
- Replay: the game's keyframe window is kept at the left edge of the screen instead of opening above the keyframe (it no longer hides the centre of the picture).
- Lights tabs: every light's on / off switches come first in its list, before the sliders.

## 1.9.31
- Follow cam / POV in the replay: choosing a preset (Side left, Front...) now also writes its camera values into the effect keyframes that hold them, so the angle really changes when there are several keyframes (before, the keyframes' own values hid the preset).
- Replay menu, under the game's own "Delete keyframe": "Delete effects keyframe" (at the playhead) and "Delete ALL effects keyframes" (press twice).

## 1.9.30
- Group: no address to paste. `hank-host.js` / `start-host.bat` (relay/) start the relay and a free Cloudflare tunnel (no domain) and publish its address in update/relay.json; the mod finds it by itself when no address is set (or "auto" in group.json). An address pasted by hand still wins.

## 1.9.29
- Group relay: IPs are never stored or logged (only a random in-memory hash to count connections). New WebSocket door (port 7778) so the relay can sit behind a Cloudflare Tunnel: players paste `wss://relay.yourdomain` and no IP reaches the relay. The mod accepts `wss://` / `ws://` addresses. README: step-by-step tunnel setup.

## 1.9.28
- Follow cam (replay and play): new realism options: Shake speed, Shake position %, Shake aim %, Shake tilt (horizon sway) and Slow drift (the operator slowly loses and corrects the framing). All keyframable in the replay.

## 1.9.27
- Cam Lamp: Hand sway up to 30 deg with a Sway speed; the lamp can be moved forward / back (Forward offset) and its aim shifted (Aim left / right, up / down). 10 lenses (beam patterns: flashlight rings, hot spot, rings, window panes, blinds, star, foliage, barn doors...) chosen independently of the light, for the Cam Lamp and the free lights.
- FX timeline: a keyframe with only lights shows just the bulb(s), no round icon.
- Free Light: place a light ahead of the camera at a distance, move a light along the camera's axes, duplicate it. No camera keyframes needed.

## 1.9.26
- Group: the players of the game's server (the game's own player list) are listed to invite; the ones who run the mod and are on the relay can be invited. Your name on the relay is the name the game gives you.

## 1.9.25
- Quick menu: new "Group" action (R3 by default; while it is on R3 the quick menu no longer looks behind with that button) that opens a Group window made for the controller (D-pad + A / B, the code is typed with the D-pad).
- Invites: in a group you can invite the players connected to the relay. They get a note and join with D-pad down + A (button in Settings > Binds: "Group invite: join") or Ctrl+J. The connection to the relay now stays open (option "Stay connected").

## 1.9.24
- New: Group panel (Ctrl+G), a group made through the game without Steam: a small relay server (relay/hank-relay.js) carries the messages; players share a 6-character code. The free lights use it. Other mods can use HankGroup.Channel.

## 1.9.23
- Free lights left in the game are shared with your party (players with the mod): they see them with the settings you gave them. Option "Show the free lights other players leave in the game".

## 1.9.22
- Free Light: "Leave in game" keeps the light where it is when you leave the replay, so it stays lit while you play.

## 1.9.21
- Free Light: edit a placed light (position X/Y/Z, rotation, tilt) and "Aim at the rider" to follow the rider automatically.

## 1.9.20
- Cam Lamp: with Aim distance at 0 the lamp now measures what is at the centre of the screen (ray from the camera) and points exactly at it, whatever the offset.

## 1.9.19
- FX timeline: the light icon is now a real light bulb picture, recoloured for each light.

## 1.9.18
- FX timeline: lights show as small bulbs under the round keyframe icon, one colour per light (Cam Lamp yellow, Head Lamp cyan, Map Lights orange, Free Light green).

## 1.9.17
- Free Light moved into the Lights tab. Free lights are now kept in an effect keyframe (shown on the FX timeline, saved with the clip and the presets). New button "Delete the game keyframe here".

## 1.9.16
- New tab "Free Light": place lights in the world at the camera; they stay put when you change frame or move through the slow motion. Several lights, each with lens type, shadows, intensity, range, beam, softness and colour.

## 1.9.15
- Cam Lamp: natural movement like the follow cam. New "Follow lag" (the beam trails behind camera turns) and "Hand sway" (slight hand-held drift), both keyframable.

## 1.9.14
- Cam Lamp: always aims at the centre of the screen, wherever it sits (new "Aim distance" setting, 0 = automatic).

## 1.9.13

### Fixed
- Cam Lamp shadows: the lamp sat exactly on the camera, and a light at the camera hides its own shadows. It now has "Side offset" and "Height offset" settings (keyframable; the lens presets set them), so the shadows of objects and the rider show.
- Map Lights ON / OFF did nothing on maps whose lights are not custom objects (street lamps, mesh spots): every non-sun light of the scene except the mod's own lamp now counts as a map light.
- A shadow setting the game does not have (Light.shadowBias) no longer interrupts the others.

## 1.9.12

### Changed
- Cam Lamp: "Range" now really lights farther: the game uses physical light falloff, so the intensity follows the range (relative to the 80 m reference lamp). The log shows the intensity actually sent.
- Cam Lamp: Shadows (Off / Hard / Soft, on by default) so the lamp casts shadows from objects and the rider; the log says whether the game's URP settings allow shadows from extra lights.
- Cam Lamp: lenses / lamp types now include Car headlight, Stage spot, Flood, Bulb and Lantern (all-around point lights) with their colours.
- New: "Game lights" ON / OFF for Map Lights and Head Lamp.

### Fixed
- Changing the game's lights stuttered: lights are now written only when a value changes, Map Lights keep their own range, and a lamp missing from the scene is searched for every 8 s instead of every 1.5 s.

## 1.9.11

### Changed
- Cam Lamp (Lights tab): the lamp the mod makes is now a real spotlight with its own keyframable settings: Intensity (0-500), Range (5-3000 m), Beam width (3-170 deg) and Edge softness, plus a "Lamp type" row with presets (Work lamp, Flashlight, Spotlight, Helicopter searchlight, Long-range spot). Settings follow the keyframes every frame. The old F3 Intensity / Range rows of the Cam Lamp are hidden (the game has no lamp of its own there).

## 1.9.10

### Fixed
- Cam Lamp in the replay works again: it was sometimes matched to another light of the scene (the sun or a spot light with a similar colour) instead of making its own lamp. The cam lamp now always uses the mod's lamp, and the sun is never taken as a lamp.

## 1.9.9

### Fixed
- The Cam Lamp made by the mod is now removed (and the lamp switch set back to off) when you leave the replay; it stayed on before.

## 1.9.8

### Fixed
- Lights tab: the Intensity and Range options of Map Lights, Head Lamp and Cam Lamp now act on the game's lights in the replay (each light = what it had x chosen value / value the game had), and go back when the keyframes end. The log shows "TLFX: <lamp>: intensity ..., range ... applied" (or "Cam Lamp (made by the mod)").

## 1.9.7

### Fixed
- Keyframe presets: when the game gives no readable map name, the map is recognised by the size and position of its terrains and named "Map-xxxxxx" (rename presets as you like). Each map now keeps its own presets. The log line "TLFX: map name" shows every source that was tried.

## 1.9.6

### Fixed
- Saved keyframes no longer load on other maps: the map is now read from the map file the game loaded (it was always "Unknown map", so every preset went into the same folder). It is looked up again every few seconds. Presets saved before this stay in the Unknown_map folder and show only when the map cannot be read.

### Changed
- A preset's default name is now "<map name> <date and time>".
- New "Rename keyframes" drop-down in the keyframe panel: type the new name, then click the preset.

## 1.9.5

### Fixed
- Loading keyframes: the replay's missing game keyframes are now added through the game's own add-keyframe call (checked after each one, and it stops at the first surprise), so all of them come back, not only the first one. See the log lines starting "TLFX: the replay now has".
- Effects window (R2): Up on the first tab goes to the last one (Keyframes settings), and Down on the last goes to the first.

## 1.9.4

### Changed
- The update message on the game menu now resizes to its text, so every window font fits (wide fonts wrap onto more lines and the panel grows).
- overview.png: new Replay Camera card and updated cards (fonts, weather and lights, updates).

## 1.9.3

### Added
- Window fonts: all the Mod Tool fonts (35, inside the DLL) and Windows' Arial Black, Impact, Georgia, Courier New, Trebuchet MS and Verdana (read from the Windows Fonts folder), 48 in all.

### Changed
- Themes window: L2 / R2 change the font (before: D-pad left / right).

## 1.9.2

### Fixed
- Window fonts: the text font is now made through whichever CreateFontAsset the game has (from the font file path, or from a Unity font), choosing the values by the parameters' names; the game's signatures and each failure are written to the log.

## 1.9.1

### Changed
- Window fonts now come with the mod (inside HankModPack.dll) and are made when the mod starts, one per frame, so they no longer depend on what the game has loaded. Three fonts of the Mod Tool added for testing: Bangers, Orbitron and Press Start 2P (ten in all).

## 1.9.0

### Added
- Window font: the pack's windows (quick menu, effects window, HUD, messages) can use one of seven fonts that are inside the game: Lacquer, Roboto, Roboto Bold, Liberation Sans, Inconsolata, Geologica and Perfect DOS (or the game default). Pick it in the Themes window (D-pad down + the Themes button; D-pad left / right change the font) or in Options > Mods > HUD > Window font. A font the game has not loaded falls back to the default and is noted in the log.

## 1.8.6

### Fixed
- Replay editor / Follow cam / POV disappearing after opening another replay: the game can throw a native error in its camera update while a replay loads, which made the game bypass the pack's camera hook until restart. The error is now absorbed and the hook stays active.

## 1.8.5

### Changed
- Effects window (R2): the keyframe presets tab is now called **Keyframes settings** and is the last tab.

## 1.8.4

### Fixed
- Follow cam and POV: every number (orbit, reactivity, lead-ahead, pull back, shake, smoothing, stabilizer, speed FOV boost, eye offsets, look limits, shoulder and head settings...) is now an effect keyframe value and blends between keyframes. Before, only a few (angle, distance, height, aim, tilt, focus, horizon, shift, pitch, FOV) did.
- Effects window (R2): the Follow cam / POV sliders now show and edit the keyframe value at the playhead instead of the global setting that keyframes override.

## 1.8.3

### Fixed
- Follow cam / POV no longer lock the game speed in the replay: an empty (0) keyframe time scale is ignored, and the keyed time scale is only written when it changes, so the game speed controls keep working.

## 1.8.2

### Fixed
- Loading keyframes crashed the game: the mod no longer creates game keyframes itself. A preset is applied to the game keyframes the replay already has (add them first, then load).
- Save / Load / Delete keyframes are now the last rows of the keyframe panel.

## 1.8.1

### Fixed
- Effects window legend: "hold: more" now shows L2 (the key that gives bigger steps) instead of R2.

## 1.8.0

### Added
- Effects window (R2): a **Keyframes** section with Save (what to save, save now), Load and Delete, so presets no longer need the big keyframe panel.

### Fixed
- Loading saved keyframes now gives the replay all the game keyframes of the preset (it used to apply them only to the keyframes the replay already had, usually just the first one).

## 1.7.12

### Fixed
- Replay editor, Lights: Map Lights colour keeps working when the map's lights are looked up again (their original colour is remembered instead of the tinted one being taken as the original).

## 1.7.11

### Changed
- Save keyframes writes the frames it stores (FX and game, with the clip length) to the log, to track down saves that only keep the first keyframe.

## 1.7.10

### Fixed
- Replay editor: the Cam Lamp's intensity and range have a visible effect (x2 and x20 of the F3 values, the lamp that worked before).

## 1.7.9

### Fixed
- Replay editor: the Cam Lamp switch works again. The game keeps no Cam Lamp light in the scene, so the lamp is made on the replay camera with the F3 menu's Cam Lamp colour, intensity and range (and follows the Lights keyframes).

## 1.7.8

### Fixed
- Replay editor, Lights: the colour of the lamps now changes. Map Lights tints every light of the map (each keeps its own shade), Head Lamp and Cam Lamp are found by the colour the F3 menu shows for them.

## 1.7.7

### Fixed
- Replay editor: the F3 options (Sun size, Moon light, Clouds, Snowfall, Fog, Powder, the three lamps' colour, intensity and range) are now effect keyframes: they blend between keyframes while the replay plays and go back to the game's values when it ends. Before, they only changed live and stayed on the last value.
- Weather and Lights have the add / delete keyframe buttons and show their dot on the FX timeline.

## 1.7.6

### Changed
- Effects window: Weather and Lights list their sub-tabs; click one (or A) to open its options, Back / B returns to the list. No more left / right arrows to switch.
- The F3 options sit with their sub-tab: Sun size with Sun direction and height, Moon light intensity with Moon phase, Time speed with Time of day.

## 1.7.5

### Changed
- Replay editor: the F3 menu options (Weather and Lights tabs) are ready as soon as a replay starts: the mod opens the F3 menu invisibly, reads it and closes it, so F3 no longer has to be pressed.

## 1.7.4

### Changed
- Replay editor: Sun, Moon, Clouds, Snowfall, Fog and Powder are sub-tabs of **Weather**; Map Lights, Head Lamp and Cam Lamp are sub-tabs of **Lights**. In the keyframe panel they are sections inside the tab; in the effects window a first row (Section / Lamp) switches between them with left / right.

## 1.7.3

### Changed
- Replay editor: every category of the F3 menu has its own tab in the keyframe panel and in the effects window: Sun, Moon, Clouds, Snowfall, Fog, Powder, Map Lights, Head Lamp and Cam Lamp. The Weather tab keeps the time of day, the sun and moon keyframes and the time speed.
- Update message: Circle / B / Esc closes it at once.

## 1.7.2

### Fixed
- The Triangle / Y or Alt Gr update key only works on the game menu: as soon as a rider is in the world (the game is being played) it does nothing and the message goes away.

## 1.7.1

### Fixed
- The F3 options read once stay available in the Weather and Lights tabs for the whole session (they were dropped when a replay started). A line asks to open F3 once when nothing was read yet.
- The mod windows use the game's font again (the 1.6.8 font change is removed).

## 1.7.0

### Added
- Replay editor, **Lights** tab: red / green / blue for the game's three lamps (Map Lights, Head Lamp, Cam Lamp), their Intensity and Range from the F3 menu, and the Cam Lamp switch (the game's own lamp, nothing is created).
- Replay editor, **Weather** tab: the F3 menu's Sun size and speed, Moon light, Clouds, Snowfall, Fog and Powder options, next to the time of day.

## 1.6.9

### Fixed
- The F3 menu options are read as soon as the menu is opened, even outside a replay (so they are ready, and listed in the log, before the replay editor starts).

## 1.6.8

### Fixed
- The effects window (and the other mod windows) keep the same font: it is picked once from the game's menus instead of changing at each redraw.

## 1.6.7

### Fixed
- Replay editor: the F3 menu is now found among all the game's menus (by its rows), so its lights and weather options reach the Lights / Weather tabs.

## 1.6.6

### Changed
- Replay editor: the cam lamp is now the game's own lamp (no extra light is created); its colour, intensity, range and angle are set in the Lights tab and put back when it is switched off.
- The F3 menu is now found by its title, so its lights and weather options show in the Lights / Weather tabs.

## 1.6.5

### Added
- Replay editor: new **Lights** tab (keyframe panel and the R2 effects window): CamLight on/off, colour (red / green / blue), intensity, range and angle, plus the lights of the game's F3 menu.
- Replay editor: the **Time of day** tab is now **Weather** and also holds the other weather options of the F3 menu.

## 1.6.4

### Fixed
- Works again with the new Jibbers Playtest build (Steam 26688799): the pack is built against the updated modloader bindings, so it shows in game again.

## 1.6.3

### Changed
- Quick Actions: the D-pad rows show the picture of the direction (up, down, left, right) instead of text.

## 1.6.2

### Added
- **Updates from GitHub**: at launch the pack checks `update/HankModPack.dll` of its own repository. On the game menu a message shows the details
  (`update/whatsnew.txt`); **Triangle** or **Alt Gr** installs the new version (used from the next launch). `update.json` in `JibbersMods/Hank Mod Pack`:
  `ask` (default), `auto` (installs by itself) or `off`. Nothing is shown when up to date; a failed update says why.
  Installing removes older copies of the pack and the standalone DLLs of the mods it replaces. The message shows the install keys as button pictures (Triangle / Y, Alt Gr);
  when the pack is up to date a small green message says so with its version, and an update announces the version it installed.
- **Quick Actions starting pattern** (once, only when empty): Cross = detach both skis, Square = Save map, Triangle = FPS menu, Circle = `/login bob`,
  L1 = Add Ghost, R1 = Ghost Menu. The other buttons are free.
- **Input Visualizer** (mod `PadOverlay`): replaces the game's F1 display with a drawn PS4 / Xbox One controller (keyboard and mouse without a pad),
  in White, Black or any HUD theme, with size, position and opacity. Toggle from the quick menu (L1); replay editor tab; shows the replayed rider's inputs.

### Changed
- **Quick Actions** is one list with every pad button (press = run, hold = change, empty = choose); the three sets are gone.
- **Files**: everything the pack writes is in `JibbersMods/Hank Mod Pack` (quick menu keys and actions, favorites, camera presets, POV rig).
  Loose files from earlier versions are moved at launch; the old `*.done` markers are folded into `state.txt` and deleted.
- Quick menu default layout: Triangle = Cameras, L1 = Input visualizer, L2 = Themes, L3 = Detach both skis, Options = Settings / Binds / Themes.
  Applied once to existing configurations; your later choices are kept.
- Options > Mods lists only the settings that cannot be changed elsewhere.
- Settings files moved to `JibbersMods/Hank Mod Pack/Settings/<mod name>.json`; the old `JibbersMods/<id>.settings.json` files are imported and deleted.
- The pack has eleven mods (the info entry plus ten features).

### Fixed
- On-foot camera: the right stick no longer keeps moving the camera after a respawn; **R3 alone** looks behind; the camera no longer ends farther
  after each replay exit (quick-menu buttons no longer zoom it).
- Input Visualizer: no longer turns itself back on after leaving the replay editor, the pause menu or a replay; it follows the game's display only on F1.
- HUD and Input Visualizer wait for the loading screen to end.
- POV camera: the rider's head is hidden for every player (re-scanned while the camera is on).

### Removed
- The three Quick Actions sets and their Settings entry.

### Known limitations
- The on-foot camera, replay input following, loading-screen timing, head hiding and GitHub updates are built from the game's own objects and are not
  verified in game on every setup. Send the `Controller overlay:` / `updates:` lines of `jibbers_hotload.log` if one does not work.
- The Input Visualizer has no quick-menu window yet (Show / Theme / Size / Position from the quick menu).
