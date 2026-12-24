# Hank Mod Pack changelog

## 2.3

- POV: hair, beard, eyes, eyebrows and lashes are hidden with the head. They are not attached to the head bone in the game, so players with some hairstyles or beards still saw them. The log lists what is hidden and what is still shown around the head.
- Update message: a version number in two parts ("2.3") is shown big like the others, and no longer twice.
- Built-in objects: their textures are high quality .jpg instead of .png. The .png an earlier version installed are replaced once at the start of the game (about 35 MB freed on the disk); a texture the player changed is kept. Custom objects can use .png, .jpg or .jpeg textures.
- Clean-up of the whole pack: about 500 lines that did nothing any more are gone, the code builds without a single warning, and the DLL is 42 MB instead of 89 MB.
- Possible cause of the random crashes without a message: many game objects kept by the mod (arm and body bones, lights, models, materials, menus) could be freed by the game while the mod still used them; they are now held until they are really destroyed (Pin, ObjectRoots.cs).
- Winch in the replay: a loop let go of the rope and searched the whole rider about 100 times a second for as long as the replay was open (also with two winches in the map); it runs once. The search for cloth, which the game does not have, is removed.
- FX timeline: with many keyframes, its content was worked out again every frame (several ms and 1.8 MB of garbage per frame with 31 keyframes); it is now kept until a keyframe changes. Keyframe values are read without garbage.
- Winch: the simulation of an unused strap stops once it lies still. Colliders, hidden overlays, the hint window and the search for the console no longer do their work again every frame.
- Favourite commands were never saved to their file (they came back to the default list at each start): fixed.
- Replay progress bar: a missing game method is now noticed instead of being called. The Date stamp switch, which no longer did anything, is removed from the menus.
- Update from the game menu: download bar with the file size; "close" shown with the button pictures; updates installed from the game are counted (opt-in).
- README: the download / users counters are the very first lines, above the counting explanation.
- Custom Objects folder: the hidden marker files (.installed_objects.txt, .removed_rusty_car.txt, .removed_starter_lamps.txt) are gone: their information moved into the pack's state.txt and the old files are deleted at the next launch (nothing is reinstalled).
- Winch in the replay: the handle appears in the hand only where the rider really held the rope (the first moments of a grab are no longer recorded and the position match is tighter), so it is not "already held" at the start of the clip.
- Object edit window: wider, with a thin line and some room between the groups of rows (actions / attach / model / winch or light / delete), and slightly smaller row text so fewer labels get squeezed.
- Object controls window: the buttons are drawn as the controller's pictures (sticks, R1 / L1, L2, D-pad, Cross) instead of letters. Windows can now write button pictures inside any value ({L2}, {LS}, {DPAD}...).
- Windows: the title ("QUICK MENU", "OBJECT CONTROLS"...) is bigger and sits lower, no longer cut at the top edge. The tiny "In hand: ..." line of the object controls is removed.
- Answering the counting question no longer closes the update message (the answer is shown in the yellow panel itself); the update message stays until a menu opens or Circle is pressed (it used to disappear after 25 s); Circle closes the counting question and the update message together.

## 2.2
Public release 2.2: it includes everything listed below (the entries below are the development history).

## 2.5.8
- "Menu size %" (Quick menu settings) goes down to 15 % (was 30 %) and now also sizes the replay effects window, so every window of the mod can be made smaller (or bigger).

## 2.5.7
- Custom objects: an object that carries others now lists them ("Objects attached to this one"). New "Attach objects to this one": aim at an object (it glows), Cross / click attaches it (as many as you want), Triangle detaches it, Circle leaves.

- The "Builder Mode" command (/login bob) is removed from the quick menu, from the list of commands to choose from, from the starting shortcuts, and from the favorites and shortcut sets already saved.

## 2.5.6
- Custom objects: while you browse the object list ("Choose another object"), the object shown in your hand is highlighted in the game.

## 2.5.5
- Custom objects: the edit window and the object list show as many rows as fit on the screen above the game's HUD (they were limited to 10 / 9), so long lists need less scrolling.

## 2.5.4
- Drone mode has a third choice: "Static, watches the rider". The drone stays where it is, and its camera view, model and light turn to follow the player. Cycle: Static / Static, watches the rider / Follows the rider.

## 2.5.3
- Quick menu and the other panels: the lettering is bigger (rows 35 -> 46, values, small rows, title) to match the game's writing. Long texts still shrink to fit their box.

## 2.5.2
- The window font is Lacquer by default, to go with the Jibbers theme (a font already chosen is kept).

## 2.5.1
- Custom objects, "Choose another object" list: D-pad left / right changes folder (the list showed only the Winch folder, so only the tow rope could be picked), up / down changes object. The folder name is shown in the list.

## 2.5.0
- The "Do you like the Hank Mod Pack?" message (R2 / L2 likes) is gone, with the likes / dislikes badges and the README text about them. Only the opt-in user count remains.

## 2.4.9
- Counting question: L1 / LB (refuse) on the left, R1 / RB (accept) on the right; the yellow panel has a black outline.

## 2.4.8
- Custom objects: the menu always opens on the Winch folder, with the winch first (it opened on Tools, which only has the drone).
- A placed / static drone starts with the Hank skin instead of the simple drone.

## 2.4.7
- The small "quick menu" reminder is built again every time it is missing or the theme changed (it could stay absent after one failed build, e.g. with the Jibbers theme), and falls back to the default dark panel if a theme cannot dress it. A failure is logged ("quick menu: build failed with the theme ...").

## 2.4.6
- The small "quick menu" reminder stays hidden while any window is open (themes, custom objects, mods, binds, shortcuts, layouts) and comes back when the last one is closed.

## 2.4.5
- "Jibbers (old)" theme: colours taken from a screenshot of the old game (translucent dark grey panel, sage-green accent, amber dots).
- The HUD theme is "Jibbers" (the current game look) by default (a theme already chosen is kept).

## 2.4.4
- Quick menu and the other windows: the row texts are bold and a little bigger, like the game's own writing.

## 2.4.3
- The counting question opens as soon as the game starts, together with the update message, as a yellow panel at the bottom centre of the screen (its own panel: it no longer replaces the update message). No more mention of likes in its text; "Circle to close" is drawn with the button icons.

## 2.4.2
- README: the counting explanation and the download / users / likes badges are now at the very top.

## 2.4.1
- The counting question is back in the menu at launch (R1 / RB accept, L1 / LB refuse), with the button names drawn on the icons again (they were empty boxes). It replaces the Discord feedback message.

## 2.4.0
- Custom objects: the winch now has its own "Winch" folder (the built-in winch is first in it; the Tools folder keeps only the drone).
- Any model put in a folder named "Winch" (next to the other category folders) is placed as a winch: the tow rope is attached to it. In its edit window, "Rope point" sideways / height / forward move where the rope leaves the model (an orange ball shows it), and "Rope point: where I look" puts it where the camera aims. The point is saved in layouts and copied by Duplicate.
- Custom objects: new "Hue shift (deg)" row turns the colours of the model around the colour wheel (Triangle resets to 0). Saved in layouts and copied by Duplicate.

## 2.3.16
- FX timeline: effect keyframes can be placed on every frame. A keyframe is now "under the playhead" only on its exact frame (it used to be within ~0.2 % of the clip, about 100 frames on a long one, so Square edited the nearby keyframe instead of creating one).

## 2.3.15
- Replay effects window: Triangle on "Keyframes settings" / "Delete keyframe" / "Delete ALL keyframes" deletes the effects keyframe at the playhead (it did nothing there).

## 2.3.14
- Replay effects and object windows: a click lands on the right row again (the windows moved up above the HUD were hit-tested as if they were centred).
- Esc goes back one level in the replay effects window (like Backspace).

## 2.3.13
- Replay: the F3 menu (Weather / Lights options) is opened automatically more reliably: a missing recorder no longer stops the search for it, and if nothing was read the mod tries again (up to 4 times).

## 2.3.12
- The mouse wheel only scrolls a mod window (replay effects, object windows) while the cursor is over it, so scrolling the game's own menu no longer scrolls the mod's.

## 2.3.11
- The "Jibbers" and "Jibbers (old)" HUD themes (and their "no background" twins) can be kept: they were missing from the setting's list, so the choice jumped back to another theme.

## 2.3.10
- The "quick menu" reminder moves to the left edge of the screen, vertically centred (it overlapped the HUD at the bottom).

## 2.3.9
- The counting question, the likes / dislikes and the GitHub counters are removed. A small message at the bottom of the screen, a few seconds after the launch, invites you to give feedback on the mod's Discord.

## 2.3.8
- The counting question and the README say that the totals (users who accepted, likes, dislikes) are shown publicly on the GitHub page.

## 2.3.7
- FX timeline drag: the pause between two seeks now follows what a seek costs (at least 3x its duration), and the log gets a line "drag on the FX timeline: N seeks, X ms each" to measure it.

## 2.3.6
- Placed drone (object dropper) is visible: its model is built and shown while the objects menu is open. New row "Drone mode": Static or Follows the rider.
- Replay: "Place a static drone light" puts the drone 6 m ahead of the camera (the camera used to be inside the model).
- Mouse wheel scrolls the rows of the object windows (list, edit, layouts) and of the replay effects window.
- The counting question shows the R1 / L1 button pictures instead of text.

## 2.3.5
- The "can I count you?" question is asked in the game's menu, a few seconds after the launch (R1 accept / L1 refuse), instead of 45 seconds into a map.

## 2.3.4
- The "quick menu" reminder at the bottom left is twice as big and readable.

## 2.3.3
- Winch: in a replay, the rope is no longer shown held at the start of the clip when you grabbed it later on.
- Replay editor, Drone tab: "Place a drone light" and "Place a static drone light" are the first rows. Placing a static drone no longer brings back a second drone that flies with the rider (the game drone's own keyed settings were restored as a drone light).
- Custom objects: the object list, the edit window and the layouts window work with the mouse like the replay editor's (click a row; left / right part of a row = less / more, held it repeats).
- Replay shortcuts window: the text fits again (split into more rows).

## 2.3.2
- The game's own trick display is left alone by default: the mod's trick banners are now OFF until you switch them on.
- Quick actions: "Mod trick banners" switches the banners on / off (off = the game's display), "Banner sound" switches their sound on / off. Both are real settings, so they are kept between sessions.

## 2.3.1
- FX timeline: clicking a keyframe opens the effects window on that keyframe's own tab (Drone, Lights...) instead of the list of all categories.

## 2.3.0
- The drone can be placed from the object dropper (Custom objects > Tools > Drone): move, turn and place it like any object, and set it from its edit window with the same rows as the replay editor's static drone (model, texture, light, shadows, blink, sway...). While the objects menu is open the drone stays perfectly still (no sway, no aiming at the rider, no spinning rotors); back in the game it behaves as set. It is not saved in layouts and cannot be attached to another object.

## 2.2.3
- Object edit window: "Edit/move this object" is the first row.

## 2.2.2
- R2 while you move an object (or hold a new one) puts it down where it is and opens its edit window, like selecting an object by aiming at it.

## 2.2 (last fixes)
- Object edit window: hold D-pad up / down to go through the rows; L2 makes it faster (as it already does for the values).

## 2.2.0
- Attach an object to another: in an object's edit window, "Attach to (list)" picks the parent from the placed objects (press to attach), "Attach to (click it in the game)" lets you fly around and click the object (it glows) it should be attached to, and "Detach" frees it. Once attached, moving, turning or resizing the parent carries the other object along (lights included); moving the attached object by itself changes its place on the parent. Saved layouts remember the attachments. The winch cannot be attached.

## 2.1.2
- Custom objects are listed by the folder they are in (Custom Objects\\<folder>\\<object>): LB / RB changes folder in the object dropper. The built-in objects are sorted into Light (Worklight, Lantern, Glowstick, Portable Light, Flood Light), Wood (benches, palette), Props (telephone booth, dumpster, boat, Dodge Challenger) and Rails (Flatrail); the winch is in Tools. Objects you add outside a folder are in "Other". Objects already installed are moved into their folder (nothing else is touched), so make your own folders (Light, Props, Wood...) and drop your objects in them.
- Side windows (object lists, edit windows...) are scaled down when needed so every row stays visible, and they stay above the HUD at the bottom (left and right).

## 2.1.1
- Custom objects: a light can now be moved much further from its object (sideways / forward up to 50 m, height from -50 to 100 m, in 0.1 m steps).

## 2.1.0
- Optional, asked once in game: R1 lets the pack count you (one anonymous +1, only to know roughly how many people use it), L1 refuses and it never asks again. Then R2 = like, L2 = dislike. Downloads, users, likes and dislikes are shown as badges on the GitHub page.
- New themes: "Jibbers" (the game's orange sticker look since the Steam release) and "Jibbers (old)" (the look before the release).
- The "quick menu" pill is in the bottom left corner of the screen and uses the chosen theme; the HUD's spawnpoint window sits just above it.
- Replay: the hint of the effects timeline no longer runs out of its window (two lines).
- Replay: dragging an effect keyframe or the FX timeline is smooth (the game is asked to seek at most about every 90 ms, and once more when you let go).
- Quick action "Mute banner sound": silences the banner overlays' sound (the animation stays); set its button in Settings > Buttons.
- Input Visualizer: more detail in the log (why it is or is not shown).

## 2.0.2
Works with Steam build 27195833 of Jibbers (the game's update re-shuffled its internal names, which stopped the pack: banners, replay editor effects and the HUD hooks threw errors). Rebuilt against the updated modloader.

## 2.0.1
Works with the Steam release of Jibbers (app 4314170): the pack is built against the updated modloader bindings, and the game classes it reaches by name (colliders, rails, replay bar, pad overlay) are remapped. The Winch no longer follows the clothes (not possible with the game's cloth). Join Spawn's placement call follows the game's new signature.

## 2.0.0
Hank Mod Pack 2.0: Object Dropper (objects already included, layouts per map, blocked online), colliders (Object / Rail / Box, created once then saved with the layout), Tow rope (Winch), Lights (Free Light, Drone Light, saved sets, lights that stay lit), Drone (the game's drone, Drone view), camera list, Hank Object Importer, mod folder with a README in every folder. Same code as 1.9.282.

## 1.9.282
- Custom objects, winch: when the scene changes (map, menu), everything kept from the old scene is now forgotten (collision copies and rail template, highlight, rider bones, cloth, physics model, winch models and materials), so nothing points to an object that no longer exists. The log of a game that lagged on the first map and crashed when opening the object dropper on the second one showed nothing before the crash, so this is a precaution for the most likely cause.

## 1.9.281
- Winch: "press again to let go" is shown only while the rope is held and goes away the moment it is let go, whatever the way (button, respawn, scene change, removed object).
- Winch: Edit window > Model: HIDDEN now hides only the generator; the rope and the handle stay.
- overview.png: Quick Actions card updated (one list, no more sets), the Hank Object Importer card with its screenshot, a real FX timeline picture, real renders of the light objects and of the drone with its skins, the quick menu panels with the current buttons (Cross = Cameras, Triangle = Custom objects), the real FX icons in the replay editor window.

## 1.9.280
- Winch: the "press again to let go" hint goes away at once when you let go of the rope or press the button, and stays away until you leave the handle.
- Winch, sleeves: the log shows the cloth's lists hold the colliders' local shapes (fixed values), not bone positions, so writing the arm positions there was wrong: it is off (the clothes are not touched).
- Object dropper: the pack's images and notes no longer name the built-in objects.
- overview.png: rebuilt for 2.0 (Object Dropper, Colliders, Tow rope, Lights, Drone, Importer and mod folder).

## 1.9.279
- Winch, sleeves: from the log, the cloth reads 58 body transforms, all called "Geom" (the collision shapes of the body parts, plus the cloth colliders), so the arm entries were not found by name. They are now found by their parent bone (arm, forearm, hand, shoulder) and written again each frame after the arms are posed, in both the position / rotation lists and the cloth's (transform, position, rotation) list. The log shows which entries are arms.

## 1.9.278
- Input Visualizer: it no longer opens, closes and opens again by itself. It follows the game's own input display only when you press F1; at launch and after a scene change the game's display state is ignored.
- Quick menu: L1 is now the Input visualizer on / off (once, for everyone) instead of the direct Follow cam, which has no button by default (the camera list still has it).
- Winch: the "L1 R1 to grab" hint goes away when the scene changes (menu, map) and when a replay starts or ends, instead of staying on screen.

## 1.9.277
- Hank Object Importer: with several objects loaded, each object tab has a × to remove just that one (the others stay), no need for "Clear all".

## 1.9.276
- Winch, sleeves: the game's cloth sim (ClothManager) reads the poses of the body transforms that its physics step copied, so the arms posed by hand were not in them. After the arms are posed each frame, the arm entries of those lists are written again with where the bones really are (only when they are in the same coordinates). The log lists what the cloth reads ("clothes: the cloth reads ...", "clothes: body ...").

## 1.9.275
- Winch: the game's cloth system is no longer frozen while holding the handle (the clothes are in world space: they stayed behind while the rider moved). Back to the 1.9.272 behaviour.

## 1.9.274
- Update details window (after an update): when it is too long for the screen it scrolls with the right stick (up / down arrows too) instead of shrinking. It is closed with Circle only: opening the quick menu, pausing or starting a game no longer closes it, so players have time to read.

## 1.9.273
- Update window: under "a new version is available" (and "updated") the number of the update is on its own line, much bigger and in green.
- Winch: the game's cloth system is frozen while you hold the handle (the clothes stay on the arms) and runs again when you let go.

## 1.9.272
- Winch: after letting go of the handle the game's accelerate pose no longer plays by itself. It is given back by the next fresh L1 / R1 press away from the handle (not by a timer).
- Winch hint while holding: the L1 and R1 pictures sit together, then the text.
- Clothes (log of 1.9.270): the game has its own cloth system (ClothManager, cloth colliders), not Unity Cloth; the sleeves are not fixed yet.

## 1.9.271
- Quick menu, Camera list: D-pad up now works (it was missing from the button table, so only down moved). Holding it goes back to the game's camera.

## 1.9.270
- Winch grab hint: shorter text and a wider window, the text no longer goes past the window.
- Winch, clothes: the game has no Unity Cloth component (the log said "UnityEngine.Cloth not found"), so there was nothing to switch off. The log now lists the skinned meshes of the rider (with their parent and root bone) and the clothing-like objects, to find what drives the clothes.

## 1.9.269
- Quick menu, Camera list: holding D-pad up for a moment goes back to the game's camera (a short press still goes to the previous camera).

## 1.9.268
- The glow of the selectable placed object is hidden while the object is edited and goes away when the placer is closed (it no longer stays in the game).
- Quick menu, Camera list: it stays open when you change camera (no need to open it again for each one).

## 1.9.267
- Update clean-up (once, for everyone): removes what earlier versions left behind: loose copies already moved into "Hank Mod Pack", old folders (timeline_fx, Ire, rick_backflip, loose Overlay Files / Fun Overlay) once the pack folder holds the new one, temp and backup files (.tmp .bak .old .new .part), the old README.md and empty sub-folders. Your objects, layouts, presets and settings are never touched. Each removal is in the log ("cleanup: removed ...").

## 1.9.266
- Rail collider: the copy of the hidden game rail was tiny (the seed was placed at 5 % size and the copy kept it), so the rider went through. The seed is now full size and the copy is reset to full size.
- Quick menu, Camera list: D-pad up / down choose the camera (left / right too); D-pad down can be let go once the list is open. The hints at the bottom show the button pictures.
- Quick Actions page: the hints at the bottom show the button pictures too.
- Custom objects: the aimed placed object now glows even while an object is in hand (the placer always has one).
- The log names the name plate that makes the multiplayer block trigger.

## 1.9.265
- Multiplayer: custom objects are blocked when other players are in the session (they crash the game online). The Quick Menu row is red ("Custom objects (blocked online)") and does nothing; an open placer closes if players join.

## 1.9.264
- Custom objects: the placed object you can select (the one aimed at, with nothing in hand) is wrapped in a soft pulsing blue box.

## 1.9.263
- Effects timeline hint: it now says that L1 / R1 go to the previous / next keyframe.

## 1.9.262
- Effects keyframe window: R2 now works like L2 (bigger steps) while the window is open, and pressing it again no longer re-opens / resets the window.

## 1.9.261
- The hidden rail the mod asks for (to copy for rail colliders) is now placed 200 m under the map instead of 400 m in the sky.

## 1.9.260
- Replay: removed the extra "Clear Effects Keyframes" buttons that were copied into the game's menu (they piled up). The "Delete ALL effects keyframes" row stays in the effects keyframe panel.
- "Delete effects keyframe" now deletes the nearest effects keyframe when the playhead is not exactly on it.

## 1.9.259
- Replay, Drone tab: the game drone now has its own options (model, texture, distance, altitude, angle, aim height, reactivity, lead-ahead, orbit, hover, bank, shake, size), keyed on the timeline like the drone lights. In the replay it no longer follows the Camera editor's Drone settings.

## 1.9.258
- Winch: the let-go handle stays at the generator for a moment (2 s by default) before going back out; the time is a setting in the winch menu ("Stay at the generator (s)") and is saved with the winch.

## 1.9.257
- Winch: when the handle is let go it keeps going to the generator (reeled in), and only once it has arrived does it go back out to its place.

## 1.9.256
- Rail collider: when no game rail can be found to copy, the mod asks the game's object placer for one (far away, high in the air, tiny, model hidden) and rebuilds the rails with it; it also looks at every loaded object named like a rail.
- The game drone no longer appears in the replay unless the Drone view films from it or its light is on.
- FX timeline: icons shrink to the room between close keyframes and a tall stack of effects is squeezed, so they no longer hide each other.

## 1.9.255
- Rail copy: the model of the game rail it is copied from is hidden (only its scripts and colliders are kept).

## 1.9.254
- Rail copy: only game rails that really hold a cylinder or a capsule are used as a model (the rail kept in memory had none); candidates and their geoms are written to the log; the search is not repeated at every move.

## 1.9.253
- Rail collider: the rail is now a copy of a real game rail (placed in the map, or kept in memory), resized and moved to the collider box, so it has exactly the game's scripts and colliders (magnetism). If no game rail can be found, the mod builds its own as before (the log says which).
- Removed the periodic scan of the game's geoms (diagnostic) that ran all session.

## 1.9.252
- Collision: a hidden model keeps its collider (hide the object and put a collider anywhere on the map).
- Each collider box can be turned: Box turn (yaw), Box tilt (pitch), Box roll in the Collision tab (tilt a rail as you like); saved with the object.

## 1.9.251
- The Flatrail no longer starts with a rail collider: no object has a collider of its own, it is chosen in the collision window on any object (an old Flatrail.json is cleared).

## 1.9.250
- Rail diagnostics: the game-rail watcher and the probe use real time (the game clock stops in free look, so they never fired); if no game rail is in the map, one is copied from memory next to the custom rail.

## 1.9.249
- Rail experiment: when a game rail is placed in the map, a copy of it appears 6 m beside it (to see whether the rider magnetizes on a copy). Temporary diagnostic.

## 1.9.248
- Custom rail: Unity's colliders are synchronized with their transform after the object is built or moved (Physics.SyncTransforms), so the game's queries (magnet, landing) see the rail where it really is.

## 1.9.247
- Custom rail: the parent object carrying the game's "bo" script is now placed at the middle of the rail with its Z axis along the rail, like the game's own rails (it used to stay at the world origin, which is probably why the rider was not magnetized).

## 1.9.246
- Rail diagnostics: collider properties read one by one (the previous read failed), full MjGeom dump of game rails and of the custom rail in the log.

## 1.9.245
- Rail diagnostics fixed: the game-rail watcher kept running only until the first probe; it now runs all session and logs the Unity collider settings (direction, radius, height, trigger, material) of game rails and of the custom rail.

## 1.9.244
- Rail diagnostics: the watcher no longer picks up the custom rail itself; game rails placed in the map are logged with their Unity colliders (direction, radius, trigger...) and ours is logged at build time, to compare them.

## 1.9.243
- Custom rail: the parent object is now named like the game's own rail ("rail_long2(Clone)") and placed under the "PlacedObjects" root, in case the game recognizes rails by name/hierarchy for magnetism.
- Any game rail placed in the map is automatically written to the log (scripts, colliders, geoms) so it can be compared with the custom rail.

## 1.9.242
- Rail: the collider parent now carries the game's "dj" script (its custom parameters list) next to "bo", like the game's own rails, for the magnetism.

## 1.9.241
- Rail: the capsule was standing upright instead of lying along the bar (the game's capsule runs along its own Y axis, not Z): this is why the rider went through the first half of the rail and hit a pole in the middle. It now lies along the bar.

## 1.9.240
- Rail: like the game's rails, a long flat box is now only a capsule along its top bar (no solid box around it any more: it was the invisible wall the rider hit in the middle).

## 1.9.239
- Fix: the invisible obstacle in the middle of the colliders. The game's "bmw" script adds its own capsule collider (0.5 m wide, 2 m tall) to every collider object; it is now shrunk to nothing (seen in your log: two capsule colliders on one object).

## 1.9.238
- Rail: only the long bar(s) are solid / magnetic; the short boxes found from the shape (feet, cross plates) are left out, so the rider no longer hits something in the middle of a slide.

## 1.9.237
- Hank Object Importer: new "Reduce the 3D model" bar. A slider lowers the number of triangles (meshoptimizer: shape, normals and UV mapping kept), with a live 3D preview, the triangle count before / after, a Wireframe switch and a "Show the original" switch to judge the quality. The download uses the reduced model; a "Textures" choice shrinks the PNG images of the download (4096 / 2048 / 1536 / 1024 / 512 px).

## 1.9.236
- Flatrail textures reduced (4096 px -> 1024 / 1536 px, 20 MB -> 1.5 MB for the normal map); the DLL is about 40 MB lighter; the old files in Custom Objects are replaced automatically.
- Fancy bench lightened (98 000 -> 30 000 triangles, 28 MB -> 3 MB, same textures): loading it stalled the game for long enough to make it disable Free Look for performance when you went through the object list. The old file in Custom Objects is replaced automatically.

## 1.9.235
- Rail: the collider object is now built switched off and switched on once the game's "bo" script has its settings (canMagnetize...) and the colliders are in place, so the script starts with them (before, it started with its default settings, which is probably why the rail did not magnetize).

## 1.9.234
- Winch: the cloth simulations are kept off for as long as the arms are posed (the game could switch them back on), and the log now lists the rider's cloth and skinned meshes ("clothes: ...") to find which clothes do not follow the arms.

## 1.9.233
- Winch grab message: bigger, at the bottom centre of the screen again.

## 1.9.232
- Fix: quickly swapping the object in hand (Object dropper) rebuilt the game's physics at every swap (0.1 s each) and made the game disable Free Look for performance; the physics is now rebuilt only when an object that had colliders is removed.

## 1.9.231
- Rail: the boxes stay solid again (the rider no longer goes through), and each long, flat box also gets a capsule along its top edge, like the game's own rails, for the magnetism.

## 1.9.230
- Fix: a drone keyframe no longer also counts as a Stylize keyframe (its drone-view key was classed under Stylize by default); it belongs to the Drone / Lights keyframes.

## 1.9.229
- Rail collision is now a capsule along the long side of the box (like the game's rail_long2: capsule physics shape + CapsuleCollider + the game's bo script), so the rider can magnetize on it.
- A model larger than 20 m now comes in at 15 m (you can still resize it bigger afterwards).
- The "Log the game's colliders" button is gone from the Collision tab.

## 1.9.228
- The winch is placed at half its size (Size 0.50x) by default.

## 1.9.227
- Drone view is now written in the keyframe (Cam/DroneOn) when you choose it in the Drone tab: its icon shows on the effects timeline and the view follows the keyframes like Follow cam / POV. The row is just called "Drone view".

## 1.9.226
- New object in the object dropper: Flatrail (a flat rail, its collision is a rail; the model is 700 m long so it comes in at the 20 m limit).

## 1.9.225
- A custom object larger than 20 m is scaled down so that its largest side is 20 m (before: 1.5 m); smaller ones keep their size.

## 1.9.224
- Moving or resizing a collision box no longer stutters: the colliders are moved in place instead of being rebuilt every frame, and the game's physics is rebuilt once, when the gesture is over. The see-through boxes no longer re-colour every frame.
- Rails, boxes and objects now sit under a parent carrying the game's own "bo" script (copied from rail_long2, flat_box, snowcannon: canMagnetize, canStabilize, canRotate, intendedUpMethod…), so the rider magnetizes on a rail like on the game's.
- Custom objects keep the size of their model; only a model larger than 20 m is brought down (to 1.5 m, or to the "size" of its .json).

## 1.9.223
- Camera list: D-pad left / right never reached the list (the menu did not read the D-pad sideways, only L1 / R1 worked): fixed. L1 / R1 no longer choose a camera. The list stays open after D-pad down is let go; each camera is shown at once as you move (preview), Cross keeps it and goes back to the game, Triangle opens its settings, Circle leaves and puts back the camera that was in use before.

## 1.9.222
- Winch message: near the handle it says to press to grab (L1 left hand, R1 right hand, both = two hands); once the handle is held it says to press again to let go.

## 1.9.221
- Fix: the game crashed when the object dropper opened on a new map. The winch's collision box was read through an engine call that returns a structure (unsafe); it is now computed from the model's own text.

## 1.9.220
- Winch, replay (and in game): the clothes did not follow the posed arm (a cloth simulation does not follow bones moved by hand). The rider's cloth simulation is now switched off while the handle is held or the arms are posed, so the clothes follow the arm, and switched back on afterwards (the log says "clothes: N cloth simulation(s) off ..."). The clothes are stiffer while the handle is held.

## 1.9.219
- Winch: the grab hand follows the button: L1 = left hand, R1 = right hand, both = two hands. Every button seen during the short moment after the first press counts (a quick tap used to be missed, so the default hand stayed); the log says "grab: L1 .., R1 .. -> hand mode ..".
- Winch: the handle is drawn at the palm of the hand, read after the arm pose (it trailed behind the hand, at the wrist).
- Winch: the generator (the body of the winch) has a solid collision box now.
- Winch: the "grab the tow handle" message is a window in the chosen HUD theme and font (next to the spawnpoint window) with the L1 / R1 pictures, shown while the handle is within reach.

## 1.9.218
- Quick menu, camera list: no button picks a camera any more. D-pad left / right or L1 / R1 move through POV, Follow cam, Drone and Game camera (the camera changes as you move), Triangle opens the settings of the chosen camera, Cross goes back into the game with it, Circle goes back to the main list. The "Camera list: ..." button settings are removed (the direct camera buttons of the main list stay).
- Replay, effects timeline: scrubbing with left / right moves the playhead every game frame by the time that went by (it moved every other frame with uneven steps before).
- The drone keyframe shows its icon on the effects timeline again (a drone is now also recognised by its model and its view, not only by "follow").

## 1.9.217
- Rusty Car is removed from the objects built into the mod (13 left); an unchanged copy in Custom Objects is deleted once.

## 1.9.216
- Replay, effects timeline (L1 + R1): the playhead only went backwards and moved in jerks. The game's progress bar rounds the frame down, so a forward step fell back onto the same frame; steps now aim a little past the frame. Holding left / right now scrubs by the time that went by (half the replay's speed, up to 1.6x, x4 with L2), the same both ways.
- Collisions: the game's shape numbers were guessed wrong (the "box" was probably another shape). The real values of Mujoco.MjShapeComponent.ShapeTypes are now read from the game and logged ("shape types of the game: ..."), and the box shape uses its real value. The probe also names the game's shapes correctly.
- The starter lamps created by the mod (Stage spot, Street lamp, Studio panel, Torch, Work lamp) are removed: no longer installed, and the unchanged copies in Custom Objects are deleted once.

## 1.9.215
- Fix: picking several objects quickly in the object dropper made the game's performance protection pause the mod ("Free Look was disabled for performance"): each object took 100-150 ms on the game thread. Models are now read and parsed on a background thread when the list opens, the colour texture loads with the mesh and the PBR maps (normal, metal / rough, ao, height) are decoded one step per frame afterwards (objects already placed get their lit material as soon as the maps are in), and the list is warmed up one object every 2 s.

## 1.9.214
- Quick menu, camera list: D-pad left / right or L1 / R1 change the camera (POV, Follow cam, Drone, Game camera); the "Edit Camera" row (Triangle) opens the settings of the camera in use. "Edit Camera" is a new bindable action ("Camera list: Edit Camera") and each camera keeps its own button; the list's Drone button moves from Triangle to R2 by default (existing setups are moved once).

## 1.9.213
- The "quick menu" reminder window is smaller and sits right next to the HUD's spawnpoint window instead of on top of it.

## 1.9.212
- 14 objects are now built into the mod, in the object dropper list: Boat, Dodge Challenger, Dumpster, Fancy bench, Flood Light, Glowstick, Lantern, Modern Bench, Park Bench, Portable Light, Rusty Car, Telephone Booth, Wooden Palette, Worklight (with their PBR maps, textures reduced to 1536 px for the colour and 1024 px for the other maps). Each folder is copied once into Custom Objects the first time (one you delete is not brought back). The old starter Lantern is replaced by this one.
- "Object placer" is now "Object dropper" everywhere in the mod (settings, banner "Dropping ...", READMEs); the game's own Object Placer keeps its name.

## 1.9.211
- Drone view: the view and the drone itself now turn and bank softly (the aim and the bank were applied in one go). New slider "Drone view: smoothness" (default 0.5 s, 0 = instant) in the Drone tab and the replay camera settings; the drone's own aim follows the rider with a 0.35 s time constant.
- Quick menu: the "Camera settings" entry of the Settings page is removed. With a camera selected (POV, Follow cam, Drone), Triangle (on the main list or the camera list) opens the settings of that camera only, without the other cameras' tabs.

## 1.9.210
- Custom objects: the tow rope (winch) is always the first object of the list.

## 1.9.209
- Collision, copied from the game's own objects (probe near rail_long2, flat_box, snowcannon): rails filter 1 / 2, boxes and objects 1 / 1, all in group 3, friction 0.0001 and margin 0 like the game's; each box is on layer 6 with a Unity collider of the same size and the game's "bmw" marker next to the physics geom. Choosing Rail or Box starts from one box around the model; Object finds the boxes from the shape again.
- Placing custom objects works with the Drone view, Follow cam and POV play cameras: while an object is in hand, the play camera steps aside and the placer flies the camera.
- The step by step guide is removed (also Settings > Guide). In the game a small reminder at the bottom left says "D-pad down: quick menu"; in a replay the effects timeline reminder (L1 + R1) is always shown at the bottom right.

## 1.9.208
- Hank Object Importer.html updated (new version carried by the DLL; the old file in the Hank Mod Pack folder is replaced at the next start).

## 1.9.207
- Custom objects: the collision of an object (type and boxes) is saved when you leave its edit window, in "<Name>.collision.json" next to the model and its textures (like the light's .json). Every object of that model placed later, and after a restart, starts with it. The file can be edited by hand: {"type": "rail", "boxes": [[cx, cy, cz, sx, sy, sz]]}.

## 1.9.206
- Collision tab: "Log the game's colliders within 12 m": writes into the log the game's own physics geoms around the object (hierarchy, components, scripts, shape, filtering, friction), to copy how the game builds its rails and boxes. Place the object next to a game rail or box, open the Collision tab, press it, send the log.

## 1.9.205
- Collision type: "Object (shape of the model)" is now just "Object".

## 1.9.204
- Custom objects edit window: "Move this object (its light goes with it)" is now "Edit/move this object".

## 1.9.203
- Drone: smoother flight (a precise clock instead of the millisecond tick, and the rider's point smoothed over about 50 ms so the drone no longer follows the physics steps).
- Drone view: the choice is now Off / Game drone / Game drone + light / each drone light. With the light on, the Drone tab shows its intensity, range, beam width, softness and colour; the light is on in the game and in the replay while the drone flies. Saved with the settings.

## 1.9.202
- Custom objects: the colour texture is also found as "<anything>_Base_Color.png" (Substance export, e.g. Mesh_Base_Color.png next to the model), besides Name_base / _basecolor / _albedo / _color / _diffuse.

## 1.9.201
- Drone view in the game: the drone now flies around the rider the game camera follows (the same one as the replay camera; it used the spawner's rider, which gave no position, so the view stayed far away).
- Collision: boxes are drawn in a colour per type (object green, rail orange, box blue; the chosen box stronger) and only while the object is open in the edit window. Surfaces: an object grips like snow, a box is slippery (friction 0.04), a rail slides almost freely (0.0001, like the game's slippery contact settings); contact starts 2 cm before the surface so the rider no longer sinks in.
- Edit window: the legend shows both L1 and R1 for the tabs.

## 1.9.200
- Custom objects edit window: the "Tab" row is now called "Object / Collision".

## 1.9.199
- Collision: fixed "engine class Mujoco.MjGeom not found" (the collider was never created: the physics classes are in Mujoco.Runtime.dll). The boxes now use the filter of the game's own static colliders (contype 8, conaffinity 63, read from the probe log) and the see-through boxes show even if the physics part fails.

## 1.9.198
- Custom objects edit window: L1 / R1 switch between the Object and Collision tabs.

## 1.9.197
- Winch, replay: the rider's arms are posed again on the handle while the replay shows the tow (the replay only records the physics, not the arm pose), and the handle is drawn at the hands.
- Winch, both hands: each arm now points at its own spot on the bar (a hand's width each side of its middle) from the middle of the shoulders, and the handle is placed at the middle of the left and right palms (it could take two palms from the same side), so the two hands sit side by side on the bar.

## 1.9.196
- Winch: the rope is now one continuous round tube (rebuilt every frame along the simulated points, steel texture running along it) instead of 40 separate pieces, so there is no joint and no crossing pieces any more.

## 1.9.195
- Drone view / game Drone camera: the view is now aimed at the rider by construction (look-at from the drone to the rider, the aim height of the Drone camera, then the bank), so it no longer points at the sky.

## 1.9.194
- Custom objects: the collision is now a set of boxes. "Object" finds them from the shape of the model (the model is voxelised, the inside filled, and the solid parts merged into at most 16 boxes: a bench gets a box for the seat, one for each leg and one for the back, the empty space stays empty). Rail and Box start with one box around the model. In the Collision tab: Find the boxes from the shape, choose a box, Add / Duplicate / Remove, size and position of the chosen one, Show the boxes (the chosen one in orange). Saved in layouts.
- Hank Object Importer.html: the importer tool is carried by the DLL and written at the root of the Hank Mod Pack folder. It converts a 3D model (FBX, OBJ+MTL, GLB, GLTF, DAE, STL, PLY, ZIP or folder) to .obj and renames its textures for Custom Objects. Described in the READMEs.

## 1.9.193
- Custom objects: collision. The edit window of a placed object (R2) has a Collision tab: type None / Object (the model's own shape) / Rail / Box, "Create the box around the model", box size and position, "Show the box". Saved in layouts, copied with Duplicate, and an object's .json can start with {"collision": "object" | "rail" | "box"}. The colliders are physics geoms added to the game's own scene, rebuilt through the game's scene recreation after a change.
- Rails: solid only for now. A probe writes into the log (after 25 s in a map, "custom objects: collision: probe") how the game builds its own rails and boxes (components, layer, geom settings) so they can be made grindable the same way.

## 1.9.192
- Drones: the game's Drone camera now has a real drone behind it ("game drone"): it flies with the Drone camera's settings, is invisible while you play and is drawn in the replay. The replay editor's Drone tab has a new "Drone view" row (Off / Game drone / each drone): the replay camera sits on that drone and looks where it looks (leaning in turns), with field of view, tilt up / down, turn left / right and horizon tilt options. A replay opened from the Drone camera starts in Drone view. Saved with the drone lights ("Vw").
- Docs: a README.txt in every folder of Hank Mod Pack (what each file is for, how to install objects, drones, overlays) and a README.md in every source folder; the root README is rewritten. The Custom Objects README now explains how to install an object and that the winch is in the same list.

## 1.9.191
- Winch: the rope is now a thinner steel cable (metallic, smooth), the handle is dark wood with black ends.

## 1.9.190
- Winch: the game's own accelerate binding (Rewired, Ragdoll controls) is switched off from the L1 / R1 press near the handle until a second after you let go, so the press that grabs or lets go no longer starts the accelerate pose. The log lists the gameplay actions it saw ("input block: gameplay actions seen") and how many bindings it switched off.

## 1.9.189
- Winch: the rope stops exactly at the winch and at the handle (its end pieces stuck out past the handle).
- Winch: the handle is drawn in the fist (a little past the wrist), not at the wrist.
- Winch: the arm pose is also applied right after the game's ragdoll controller update (the game wrote the bones back after mine, so the arms hung down).

## 1.9.188
- Replay editor: F1 (which hides the game's overlay) now hides the pack's windows and overlays too: the hints at the bottom, the controller display, the HUD. Press F1 again to bring them back; it also ends when you leave the replay. The messages (loaded, update...) stay.

## 1.9.187
- Winch: the winch now uses its real maps (base colour, normal, metallic, roughness; no AO) on the lit shader, two-sided, instead of the colour texture with the ambient occlusion baked in. If the game has no lit shader it falls back to the flat colour texture.

## 1.9.186
- Custom objects: every imported object comes in at about the same size: its largest side is brought to 1.5 m (so Scale 1.00x is that). A .json next to the model with {"size": 3} gives an object its own largest side (0 keeps the model's own size); objects with a light in their .json keep their own size. Objects already placed in saved layouts will change size.

## 1.9.185
- Custom objects with PBR maps were far too shiny (black, with sparkles). The metallic constant was 1 and the smoothness 1, which is what the shader uses when it has not got the map variants: it is now 0 and the (almost) highest smoothness of the roughness map, and the map is scaled to match, so a rough wood stays matte whichever way the shader runs. The log writes the smoothness used.

## 1.9.184
- Custom objects: the README in the Custom Objects folder is rewritten when the mod's text changes, and now explains the colour texture (Name_base.png) and the PBR maps (normal, roughness, metallic, AO, height). It was only written once, so it never showed the new maps.

## 1.9.183
- Winch: the accelerate pose is also switched off in the game's own tweak (the weights of each intent), from the L1 / R1 press near the handle until one second after letting go (it still played at the start and at the end).
- Winch: the arms are stretched forward towards the winch, from the shoulders. Every copy of the arm bones is posed (the game keeps more than one rig), and the arms keep their strength instead of going limp. The handle is drawn at the hands.

## 1.9.182
- Winch: the winch and the rope use an opaque shader (URP Unlit, drawn on both sides). The transparent one drew the inside faces over the outside ones, which made the winch look see-through and glitchy. The log says which shader was used ("model shader").

## 1.9.181
- Object placer: yaw, pitch, roll, height and scale change about 2.7 times slower (they moved too fast).

## 1.9.180
- Window font: the quick menu and every window drawn with it (custom objects, effects, layouts...) now use the chosen window font, like the HUD. They took the first text font the game had loaded, which changed from one moment to the next. A font change redraws the open window.

## 1.9.179
- Winch: the handle is drawn at the hand(s) that hold it (it floated in front of the rider, away from the hand).
- Winch: the accelerate pose stays off until L1 / R1 are released after letting go, then one more second (the press that lets go made it play once).

## 1.9.178
- Placing a custom object now shows the game's band at the top of the screen: "Placing <name> (N placed)" with the yaw, pitch, roll, height and scale.
- Winch: the drum was drawn ten times too small (fixed). Softer baked shadows on the winch texture (less black), and a natural beige rope instead of the orange strands on black.

## 1.9.177
- Custom objects: the colour texture is Name_base.png (Name.png, _basecolor, _albedo still work).
- Custom objects: PBR maps. Next to the .obj and its colour .png, add any of Name_normal.png, Name_roughness.png, Name_metallic.png, Name_ao.png, Name_height.png (other spellings like _nrm, _rough, _metalness, _occlusion, _displacement work too; a normal map named _normal_dx is flipped for DirectX). With at least one map the object uses the game's lit shader (URP Lit), so it is lit by the scene and reacts to the lights; without maps it stays as before.

## 1.9.175
- Winch: the rope leaves from the red end of the winch (the other side of the drum), and runs away from that end.

## 1.9.174
- Winch: new models. The winch is the textured industrial winch (the drum turns while it reels), the strap is the rope model (pieces that overlap, so it reads as one long rope), and the handle is a plastic one: an orange bar with black end caps, the rope tied to its middle (no pole, no ring, no block).
- The models are embedded in the mod (CustomObjects/Assets): the textures are reduced to 2048 (winch, with the ambient occlusion baked in) and 1024 (rope), and the rope piece to about 1400 vertices.

## 1.9.173
- Custom objects windows: the font is now the same as in the other windows (they used the raw theme without the window font, so the font changed when the window opened).
- Object edit window: the legend is on two lines, "back" was cut off on the right.
- Winch: held, the strap is a straight, tight line between the rider and the anchor.
- Winch: the "accelerating" pose stays off for 1.5 s after you let go (it played once right after the release).
- Winch: when you let go, the handle falls to the ground and lies there for 1.5 s before the winch reels it in (it stayed stuck in the body).

## 1.9.172
- Winch: only the "accelerating" pose is blocked while the handle is held (the tuck is yours again). The block is now re-applied every frame and every physics step, in case the game writes the value back.
- Winch: the handle is drawn on the hand(s) that hold it (the arms are turned to the grip, the bar is placed on the real hand position).

## 1.9.171
- Winch: the handle is glued to the grip (the smoothed follow made it trail about 50 cm behind a fast rider, so it ended up inside his body).
- Winch: the arm bones are now always turned straight to the grip (hands on the bar), on top of the ragdoll arms; before that the arms just fell down.
- Winch: the "tucking" response is switched off together with "accelerating" while the handle is held.

## 1.9.170
- Winch: the "L1 / R1 / both: grab the tow handle" message is shown at the bottom centre of the screen.

## 1.9.169
- Winch: the "accelerating" pose of the rider (the push the game plays when you accelerate) is switched off while the handle is held, and given back when you let go.
- Winch: the handle was built from two slightly different directions, which skewed it (it looked big and badly turned when held). It is now built from one direction: bar across the rope, pole pointing back from the strap end.

## 1.9.168
- Object placer camera: the left stick moves the camera much faster (6 -> 20 m/s, and 20 -> 60 m/s while L3 is held).

## 1.9.167
- Winch: the handle is now a short tow handle (pole 30 cm pointing back from the strap end, bar 36 cm), held at waist height 50 cm in front of the rider, bar across the rope. Hands 28 cm apart (12 cm single).
- Winch: the legs are no longer touched (the rider went limp); only the shoulders and arms go ragdoll.

## 1.9.166
- Replay editor: the first keyframe moves the trim start onto itself again (that was not the cause of the cut at the start of exported clips).

## 1.9.165
- Winch: the handle is much smaller (pole 56 cm, bar 50 cm, thinner strap) and stays in front of the chest where the hands are pulled, instead of following the (limp) hands. Hands 40 cm apart on the bar.
- Winch: "Pull strength" now matters: it is the acceleration up to the speed AND the braking when the rider goes faster than the set speed (the speed is a real cap).
- Winch: legs keep only 10% of their drive while holding.

## 1.9.164
- Winch in the replay: while you are pulled, the handle, strap and drum positions are recorded against the rider's position; in the replay they are shown again where the replayed rider is (nothing was moving before: the winch only worked live).
- Winch: the legs get a weak drive (30%) while you hold the handle, so the rider stops pushing with them.

## 1.9.163
- Winch: while the handle is held, the shoulders, arms and forearms go ragdoll (their motor strengths are set to 0, and put back when you let go), so the hand forces can stretch the arms towards the handle. If that cannot be done, the arm bones are turned straight to the handle instead. The pole leans more (about 40 degrees). The log has "arms limp (ragdoll)" and "arm bones found".

## 1.9.162
- Winch: the hands are pulled to the handle much harder (spring 90 -> 600, max force 160 -> 900 N) and the handle is held further forward and higher (60 cm ahead, chest height), so the rider holds it with his arms instead of being pushed by his skis. The pole now leans towards the winch like a T-bar lift, with the bar across the rope.
- Object controls window: the L3 picture is shown for "hold: move cam faster".

## 1.9.161
- Winch: found why nothing was offered: the game's rider object stays at the world origin (0,0,0), so the distance to the handle was ~620 m. The rider's position now comes from his hips bone (the log has "rider hips bone found").

## 1.9.160
- Winch: the light options are gone from its edit window.
- Winch: L1 = left hand, R1 = right hand, both together = both hands (the "Hand on the handle" setting is gone). The grab distance is now measured on the ground to the strap end or the end of the T bar (it was measured to the rope end, in 3D). The log has "winch: status" lines every 3 s and "L1/R1 pressed" lines to find why nothing was offered.

## 1.9.159
- Winch: the rider now holds the tow handle with a hand: setting "Hand on the handle" (left / right / both, R2 on the winch). The hand parts are found at the grab, the T bar is drawn where the hand(s) are, and a spring force on the hand's body (engine force) lifts the arm to the handle. The game's own grab cannot be used: it works on physics shapes built when the map loads. The log lists the ragdoll parts ("ragdoll parts near the rider", "hands found") to tune it.

## 1.9.158
- New custom object "Winch (tow rope)" (last in the object list, Triangle in the placer): a winch with a turning drum, a flat strap (a simulated rope that sags and lies on the snow) and a tow handle at its end. The rope goes out along the way the object faces. Walk up to the handle and press L1 or R1 (the message "L1 / R1: grab the tow handle" shows when you are close): the winch reels you in. L1 / R1 again lets go, and you are let go at the winch; the handle then goes back out. The pull is an acceleration along the rope applied to your rider's bodies in the physics each step, with a spring that keeps you on the line.
- Winch settings (R2 on the object): winch speed (m/s), pull strength, rope length, grab distance. They are saved in the layouts and kept by Duplicate.
- The log has "winch:" lines (grab, bodies held, speed along the rope every second) to tune it.

## 1.9.157
- Custom objects placer: the layouts line shows an "R3" button (it was an unclear round icon).

## 1.9.156
- Replay editor, Lights tab: the Cam Lamp now has "Blink rate (Hz, 0 = steady)" and "Blink: on-time (%)", keyframed like its other settings. (The Free / Drone lights already had them.)

## 1.9.155
- Custom objects' lights: new "Light turn (deg)" (turn the light left / right on its own, without turning the object); saved in layouts, copied by Copy / Paste.
- Blinking now also works in the game (outside the replay): it was only running when a replay light existed.
- Lens: after sending a lens the log now says whether the light really holds the texture ("readback ...").

## 1.9.154
- Blinking lights: new "Blink rate (Hz, 0 = steady)" and "Blink: on-time (%)" for the custom objects' lights (edit window, saved in the layouts, copied by Copy / Paste settings and Duplicate) and for the replay editor's Free / Drone lights. The blinking follows the replay's clock, so an extracted clip blinks the same way. (Not part of the effect keyframes.)

## 1.9.153
- Drone light / drone model: the drone moved in jerks in an extracted clip because its smoothing and sway used the real clock (which varies from frame to frame when the clip is rendered). While the replay plays, the drone and the lamp sway now follow the replay's own time (real time is kept only when the replay is paused).

## 1.9.152
- Custom objects edit window (R2): new "Duplicate this object" row. The copy (same size, turn, light and lens) is in hand: aim and press Cross to place it; Circle cancels and deletes the copy.

## 1.9.151
- Custom objects edit window: the left / right steps now work like the replay editor's (one step, then it repeats and speeds up while you hold; L2 = 5x).
- Lens: the engine's "_Injected" call was given a managed texture; it now gets the native pointers of the light and the texture (the log says which call was used).

## 1.9.150
- Custom objects: the log now says when a lens is sent to a light (and how), to find why lenses show nothing. Circle (back) no longer deletes the edited object since 1.9.148: install this build (the log of the test showed 1.9.147).

## 1.9.149
- Custom objects: new "Move this object" row in the edit window (R2). It picks the placed object up again; its light moves with it and stays at the same place on the object (Cross places it, Circle cancels and puts it back).

## 1.9.148
- Custom objects: pressing Circle (back) to close the edit window deleted the object you had just edited (its light too). The placer now ignores the buttons pressed in the edit / layouts windows.

## 1.9.147
- Custom objects: hiding the model ("Model: HIDDEN") no longer turns its light off; only the model disappears. The light has its own On / Off.

## 1.9.146
- Custom objects edit window (R2): "Copy these settings" and "Paste settings" rows. Copy the size, model visibility and the whole light (type, intensity, range, beam, softness, colour, shadows, lens, position) of one object, then paste them on another.

## 1.9.145
- Custom objects placer: the game's own controls are back (D-pad = pitch / roll, L2 + D-pad = scale). Cross places the object as before. Triangle opens the object list (D-pad to browse, the object shows in hand; Cross or Triangle to confirm), then the normal placing controls come back.

## 1.9.144
- The drone README now lives in "Drone Models" (not inside "Drone Hank"). The Custom Objects folder and its starter lamps are created at game start (not only when the placer opens).

## 1.9.143
- Drone folders: "Drone Textures" (and "Drone Models/Hank Drone") is now "Drone Models/Drone Hank": it holds the game's drone as "Drone Hank.obj" plus its .png skins. Old files are moved at game start. Any other folder in "Drone Models" is a new drone (.obj + one .png per skin). The built-in choice is now called "Drone Hank".

## 1.9.142
- Custom objects placer: R3 (press the right stick) opens the Layouts window: save the placed objects as a new layout (several per map, in "Hank Mod Pack/Custom Layouts/<map>"), load one (it replaces the placed objects), overwrite it (Square), delete it (Triangle, twice), and "Delete ALL placed objects" (Cross twice).

## 1.9.141
- Lens (light cookie): Light.set_cookie is stripped from this game build, so the lens did nothing. The mod now tries the engine's own internal call behind it (several names and calling styles), and the log says which ones exist ("Light.set_cookie is not available ... internal calls tried: ...").

## 1.9.140
- Custom objects placer: when you edit an object with R2, the object in hand is put away (so you can see the one you edit) and comes back, with the same turn and size, when you close the edit window.

## 1.9.139
- Drone skins: the "Drone Textures" folder is now "Drone Models/Hank Drone" (the game's 3D drone; its old .png files are moved there once). Your own drones stay in "Drone Models/<name>" (an .obj + .png files): every .png of a drone's folder is one of its skins.

## 1.9.138
- Custom objects placer: the aim now uses the free camera's own pose (the object no longer glitches / follows the rider when he moves). Hold L3 = the camera flies faster.
- Edit window of a placed object: the same light settings as the replay editor (preset, shadows, lens, intensity 0-500, range 5-3000, beam width 3-170, edge softness, colour); hold L2 = bigger steps, and the repeat is faster.

## 1.9.137
- Quick menu (D-pad down): Cameras is on Cross. The direct Follow cam, which was on Cross, moves to L1.

## 1.9.136
- Custom objects: one single list, no categories. One folder per object directly in "Hank Mod Pack/Custom Objects" (Lantern/Lantern.obj + Lantern.png + Lantern.json); the folder name is the object's name (a folder deeper down is still found, so your Lamps/Lantern works). L1 / R1 are the camera's up / down again; in the object choice (Triangle) the D-pad changes object. The starter lamps are copied once, only when no object exists.

## 1.9.135
- Custom objects placer, object choice (Triangle): L1 / R1 change folder, D-pad up / down change object (the camera's up / down is off meanwhile). Every sub folder of "Hank Mod Pack/Custom Objects" is a folder (Lights, Props, Industrial...).

## 1.9.134
- Custom objects placer: the right stick up / down was inverted for the camera (fixed); the camera flies slower (6 m/s) and turns slower; the object stays within 40 m of the camera (when you look at the sky or far away, it sits on the ground 12 m ahead instead of jumping far).

## 1.9.133
- Custom objects placer: the free camera now drives the same camera object as the game's follow camera (the replay camera does the same). Before it wrote to the main camera, which the game overwrote, so the view stayed on the rider.

## 1.9.132
- Custom objects placer: an "OBJECT CONTROLS" window on the right lists the controls like the game's own (Move cam L, Rotate cam R, Cam up / down R1 / L1, Place, Yaw / height, Pitch / roll, Scale, Edit aimed R2, Delete aimed, Done, Choose another object), with the free (drone) camera always on while placing.

## 1.9.131
- Custom objects placer: it now runs whatever the state of the rider (crashed, in the air, ragdoll). Before, it was paused while the game did not let the mod control the camera, so nothing seemed to happen.

## 1.9.130
- Quick menu > Custom objects (Triangle) now goes straight into the placer, like the game's: free camera at once, the first object in hand as a live 3D preview where you aim. Triangle = choose another object (D-pad left / right = folder, up / down = object, the preview changes live and keeps its turn and size); Triangle again = back to tilt / roll on the D-pad. Cross places, Square = Done.

## 1.9.129
- Trick banners come much sooner after landing: the wait is at most 0.2 s (it was the "Wait after landing" setting, 0.6 s, plus 1.2 s more for rails); the crash check is kept for the events only.
- Custom objects window: the D-pad also changes folder (left / right) and object (up / down).

## 1.9.128
- Custom objects placer (quick menu): same controls as the game's Object Placer. Move cam = left stick, rotate cam = right stick, cam up / down = R1 / L1, Place = Cross, yaw / height = hold L2 + left stick, pitch / roll = D-pad, scale = hold L2 + D-pad, Edit aimed = R2, Delete aimed = Circle, Done = Square. The free camera stays until Done (the player is frozen).
- R2 on a placed object opens its edit window (D-pad up / down = row, left / right = change, Cross = switch, Circle = back): model visible / hidden (light only), size, light attached, on / off, presets, type, shadows, intensity, range, beam, colour, position of the light on the object, delete.

## 1.9.127
- Custom objects from the quick menu: a real free camera while an object is in hand (left stick moves, right stick turns, R1 / L1 up / down; hold L2 to turn the object instead), and the player is frozen. Dropping the object (X) gives the game's camera back. The height of the object was also inverted with the left stick (fixed).

## 1.9.126
- Everything about custom objects inside the game's own Object Placer is removed (Custom tile, "Edit custom objects" rows, selection hooks, pad tests). Custom objects are placed from the quick menu only (D-pad down + Triangle).

## 1.9.125
- Quick menu (D-pad down): new "Custom objects" action on Triangle. It opens a window (L1 / R1 folder, L2 / R2 object, Cross = take in hand, B = close). The camera goes to Drone (free camera) and the object is placed like the game's: Cross places (and keeps a copy in hand), X drops it, hold L2 + stick = turn / height, D-pad = tilt / roll, L2 + D-pad = size. Cameras moved to L1 (Input visualizer has no button by default; it can be set in Settings > Binds).
- Replay editor: the drone has its own "Drone" tab, with the ON / OFF switches at the top of its list.
- Objects window of the Object Placer: the Custom tile's other click behaviours are switched off.

## 1.9.124
- Objects window: the Custom tile's click was also reaching the game (which opened an empty Props level over ours). The copy's other click behaviours are now switched off, and the tile's components are listed in the log.

## 1.9.123
- Pad: Cross (A) on the Custom tile and on "Clear Effects Keyframes" now runs their action when the game's button methods run on them (diagnostic lines "pad: method #n runs on our button" are logged).

## 1.9.122
- Objects window: the game handles its tiles' clicks in the button's Update, so the Custom tile now has its own click test (mouse) there and no longer opens Props.
- The guide no longer opens again after every update: once seen, it stays closed (still available from Settings > Guide).

## 1.9.121
- Objects window: the Custom tile is a copy of a game tile again (the game's button factory returned nothing in 1.9.120), but the copy's own click action is replaced by the mod's, so it no longer opens Props. The log tells which action fields the tile has.

## 1.9.120
- Objects window: the Custom tile (and the folder / object tiles) are now made with the game's own button factory, so a click really runs the mod's action (a copy of a game tile kept the game's Props action). The tile is added again if the game rebuilds its tiles.

## 1.9.119
- The Custom objects rows of the Object Placer no longer show up in the replay effects window's Weather tab (the Object Placer menu is skipped when the game's environment menu is looked for).

## 1.9.118
- Objects window of the Object Placer: a "Custom (N)" tile is added next to Props etc. (a copy of a game tile): it opens your folders as tiles, then the objects of a folder; choosing one puts it in hand and closes the window. "< Back" goes back. The game's own category list is no longer modified.

## 1.9.117
- Custom objects are also added to the game's "Props" category (test of where the Objects window reads its list from). The log lists the tiles of the Objects window and where they sit in the UI.

## 1.9.116
- Custom objects use the Object Placer's own controls: Cross places (the same object stays in hand), hold L2 + left stick = yaw / height, D-pad = pitch / roll, hold L2 + D-pad up / down = scale, Square = done; without an object in hand R2 edits the aimed one and Circle deletes it. What is in hand is shown in the placer window.
- The "Custom" category is added to the game's object list as early as possible (mod load, scene change, placer opening) so that its tile shows in the Objects window.

## 1.9.115
- Custom objects no longer use a game object (no stand-in, no collision): choosing one in the Object Placer puts the mod's own model in hand. It follows where the camera aims; LB / RB turn it, LT / RT make it smaller / bigger, D-pad up / down lift it, A / Cross or left click puts it down, B or right click cancels.

## 1.9.114
- Object Placer: native placing of Custom objects. Choosing one swaps it for a plain game object (the game's own preview, controls and placing run as usual) and our model follows that object. The log lists what the placer reports (selection calls, preview, placed objects) to finish the integration.

## 1.9.113
- Custom objects in the Object Placer are placed like the game's own: choosing one puts it in hand, it follows where the camera aims, LB / RB turn it, A / Cross (or left click) puts it down, B (or right click) cancels. "Edit custom objects" is for the placed objects (light, size...).

## 1.9.112
- Object Placer: the Custom folders are now categories of the game's own Objects window ("Custom" tile, one sub tile per folder of Custom Objects). Choosing one places it where the camera looks; the object under the crosshair is the one edited in "Edit custom objects" (now split in small folders: Size & turn, Move, Light settings, so the window fits). The "Custom objects (your folders)" folder is gone. The log tells what the placer reports when a custom object is chosen.

## 1.9.111
- Object Placer: the Custom rows are folded into one "Custom objects (your folders)" folder (one sub folder per folder of Custom Objects) and one "Edit custom objects" folder, moved right after the game's Object row. "Select the object I am aiming at". The log now lists the placer's own rows and object categories (for the native integration).

## 1.9.110
- Custom objects now live in the game's Object Placer window (rows added at its end: a "Custom / <folder>" section per folder to place objects, then the placed ones: select, duplicate, delete, size, turn, tilt, move, "Model visible" (off = only the light stays), attached light with presets, type, shadows, lens, intensity, range, beam, softness, colour and position on the object). Removed from the quick menu; the lights without an object are gone.
- Lens (beam pattern) fixed: the light cookie was never applied ("set_cookie" not found), for the replay lights, the Cam Lamp and the custom objects.

## 1.9.109
- Custom objects: "+ Light source (no model)" at the top of every folder (a light on its own); "Light" ON on any object attaches a light on top of it (moves with it). Menu navigation also works with the left stick. In the game's Object Placer, F8 opens / closes the Custom objects window.

## 1.9.108
- Custom objects window (Quick menu > Settings > LB): each folder of "Hank Mod Pack/Custom Objects" is a category, each .obj (+ .png texture, optional .json light) an object. A places it on the ground in front of the camera; then move, turn, tilt, resize, light (type, intensity, range, beam, softness, colour, shadows, position), duplicate, delete. "Placed" tab lists what is in the scene. Starter lamps are written on first use.
- Drone Light: your own drone models: put a folder with an .obj and .png textures in "Hank Mod Pack/Drone Models"; it appears in "Drone model", and "Drone texture" (also for the built-in 3D drone) lists the skins to switch from the replay.

## 1.9.107
- Free Light: "Lamp model" (None, Work lamp, Torch, Stage spot, Lantern, Street lamp, Studio panel) and "Lamp size". The lens takes the light's colour; the stand stays upright.

## 1.9.106
- Drone textures are PNG files in "Hank Mod Pack/Drone Textures" (Default + 16 themes named after the HUD themes, written on first use). Add or edit your own: Drone Light > Drone texture.

## 1.9.105
- Drone Light: the drone model choice is now near the top of the options (right after Light ON/OFF).

## 1.9.104
- Drone model: plain textured built-in shader (Sprites/Default) so the file's texture shows as is; the game's lit material stays as a fallback.

## 1.9.103
- Controller overlay: a diagnostic line in the replay (log) to find why it does not show.

## 1.9.102
- Drone models are visible now: the material is a plain lit game shader (it had picked a tree's), and the size is back to 1x.

## 1.9.101
- Drone model: uses a lit material copied from the game (the default primitive material is probably missing in the game's build, which drew nothing).

## 1.9.101
- Drone model: uses a lit material copied from the game (the default primitive material is probably missing in the game's build, which drew nothing).

## 1.9.100
- Drone Light: "Place a static drone light" (stays put, shows the drone model). Free Light: "Place a static light that follows the rider".
- Drone lights get the drone icon on the FX timeline.
- Drone model goes on the rider's layer (in case the camera was not drawing its own).

## 1.9.99
- Input Visualizer keyframes get a small controller icon on the FX timeline.
- Replay: with "Same as in game", a bottom position moves to the top (the replay bar hid it).

## 1.9.98
- Input Visualizer in the effects window now has real keyframes (show, theme, size, position) that play back along the replay.

## 1.9.97
- Drone model is 3x bigger (it was too small to see from the camera).

## 1.9.96
- Drone Light: "Leave in game" option added (like the other lights).

## 1.9.95
- Effects window: Down on the last option goes back to the first (Up on the first goes to the last).

## 1.9.94
- Drone model diagnostic fixed (it crashed on the camera lookup).

## 1.9.93
- Drone model: diagnostic line in the log (position, distance to camera, visibility).

## 1.9.92
- Fix: the 3D drone model failed to build (mesh constructor).

## 1.9.91
- Replay: choosing a Follow cam / POV preset previews it only when you actually change it (no more POV with a hidden head at replay start).
- Drone camera / Drone light: new "Drone (3D model)" choice with a real drone model.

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
