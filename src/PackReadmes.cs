namespace HankModPack;

/// <summary>
/// A README in each folder of "JibbersMods/Hank Mod Pack": what every file and folder is for, and how to install your own objects, drones, overlays...
/// Rewritten when the text of a new version differs, so the READMEs always describe the installed version.
/// </summary>
internal static class PackReadmes
{
    internal const string Repo = "https://github.com/hankhulerygit/Hank-Mod-Pack";

    const string Root = """
        Hank Mod Pack
        =============

        Hank Mod Pack is one mod (HankModPack.dll) made of several features. Everything it writes is in this folder (JibbersMods/Hank Mod Pack).
        Project page and updates: https://github.com/hankhulerygit/Hank-Mod-Pack

        Every folder below has its own README.txt that explains its files.

        HANK OBJECT IMPORTER (Hank Object Importer.html, in this folder): open it in your browser to prepare a 3D object for Custom Objects. Drop a model with its textures
        (FBX, OBJ+MTL, GLB, GLTF, DAE, STL, PLY, or a ZIP / folder of them) and it gives you a ZIP with the model converted to .obj and the textures renamed the way the mod reads them
        (Name_base.png, Name_normal.png ...). Unzip that ZIP into the Custom Objects folder.
        A heavy model can be reduced first: the "Reduce the 3D model" bar lowers the number of triangles with a live preview (Wireframe / Show the original to judge the quality) and can shrink the textures of the download. The mod rewrites this file with each update.

        FOLDERS
          Settings\                 one .json per feature (the values of Options > Mods and of the quick menu).
          Custom Objects\           YOUR 3D objects for the object dropper (Quick menu > Custom objects). The Winch is built in: it is in that list too.
          Custom Layouts\           the object layouts you saved, one folder per map.
          Drone Models\             the drones of the replay editor's Drone tab (the game's own "Drone Hank" and yours).
          Fonts\                    the fonts of the windows and of the HUD (written by the mod).
          Overlay Files\            GIF / video + sound of the trick banners.
          Fun Overlay\              the 5 "Fun" events (a GIF or video and a sound when a trick is landed).
          Replay Editor Keyframes\  the effect keyframes of each replay clip, and the saved presets.

        FILES
          Hank Object Importer.html converts 3D models to .obj and renames their textures for Custom Objects (see above).
          Camera Presets.json       the saved camera presets (Follow cam / POV / Drone).
          POV rig.json              the POV camera rig (where the camera sits on the rider).
          Light Sets.json           the saved sets of lights, per map.
          quick_menu_favorites.json favourite buttons of the quick menu.
          quick_menu_keyboard.json  keyboard binds of the quick menu.
          quick_menu_sets.json      saved quick menu layouts.
          update.json               "ask" (default), "auto" or "off": what the updater does.
          whatsnew.txt              the notes of the last update.
          state.txt                 one-time steps already done (do not edit).

        FEATURES
          Quick menu (hold D-pad down), free look, play cameras (POV / Follow cam / Drone), HUD themes, Input Visualizer,
          replay editor (effects, lights, drones, cameras), Improved Spawn, trick banners, Fun overlays, custom objects.

        You can delete a file to reset it; the mod writes it again. Restart the game after adding files so the lists refresh.
        """;

    const string Settings = """
        Settings
        ========
        One <feature>.json per feature of the pack (Quick Menu, HUD, Overlay, Replay Camera, ...). They hold the values of Options > Mods and of the quick menu.
        Delete one to bring that feature back to its defaults. Do not edit while the game runs.
        """;

    const string Layouts = """
        Custom Layouts
        ==============
        Layouts of placed custom objects, saved from the Custom objects window (Save layout).
        One folder per map, one .json per layout: Custom Layouts\<map>\<name>.json. A layout lists each object (name, position, rotation, size, winch settings).
        The objects themselves are not stored here: they come from the Custom Objects folder, so keep their folders when you share a layout.
        """;

    const string DroneModels = """
        Drone Models
        ============
        The drones of the replay editor (FX window > Drone tab). The drone is also the game drone behind the Drone camera of the game:
        it is invisible while you play and visible in the replay. "Drone view" films from it.

        Drone Hank\               the game's own drone: Drone Hank.obj and its skins (.png). Add a .png here to add a skin.
        <Your drone>\             one folder per drone of yours (the folder name is the model name):
                                    <Your drone>.obj   the model (metres, origin = centre of the drone, +Z = front)
                                    *.png              every .png of the folder is a skin of that drone
        In the Drone tab: Drone model picks the drone, Drone texture picks the skin.
        """;

    const string DroneHank = """
        Drone Hank
        ==========
        Drone Hank.obj   the game's drone (written by the mod, so you can open it in Blender).
        *.png            the skins. Default.png is the original; add your own .png (same UV layout as Drone Hank.obj) and it shows in Drone texture.
        """;

    const string Fonts = """
        Fonts
        =====
        The fonts the mod carries, written here once (Unity reads a font from a file). Choose the font of the windows and of the HUD in the quick menu > Options > Themes.
        You can delete the files: they are written again when needed.
        """;

    const string Overlays = """
        Overlay Files
        =============
        The trick banners. One folder per overlay: Overlay Files\<name>\ holds one GIF or video (.gif .mp4 .webm .mov) and one sound (.mp3 .wav).
        known_tricks.txt   the tricks the mod has seen (it learns them as you ride).
        Overlay Sounds\    the sounds of the banners (created automatically).
        GIF input is limited to 32 MiB, audio to 64 MiB.
        """;

    const string Fun = """
        Fun Overlay
        ===========
        5 events that show a GIF or video and play a sound when a trick is landed.
        1\ ... 5\     the files of event 1 ... 5: one .gif/.mp4/.webm/.mov and one .mp3/.wav each. An empty folder shows nothing.
        events.json   advanced events (several tricks, regex); created automatically.
        Choose the trick of each event in Options > Mods > Hank Mod Pack: Fun.
        """;

    const string Keyframes = """
        Replay Editor Keyframes
        =======================
        <clip>.fx.json     the effect keyframes of each replay clip (weather, lights, drones, camera values...), saved with the clip.
        Presets\<map>\     saved keyframe presets, one folder per map (Save preset in the FX window).
        """;

    internal static void Ensure()
    {
        try
        {
            var dir = PackFiles.Dir;
            Write(dir, Root);
            ExportImporter(dir);
            Write(System.IO.Path.Combine(dir, "Settings"), Settings);
            Write(System.IO.Path.Combine(dir, "Custom Layouts"), Layouts);
            Write(System.IO.Path.Combine(dir, "Drone Models"), DroneModels);
            Write(System.IO.Path.Combine(dir, "Drone Models", "Drone Hank"), DroneHank);
            Write(System.IO.Path.Combine(dir, "Fonts"), Fonts);
            Write(System.IO.Path.Combine(dir, "Overlay Files"), Overlays);
            Write(System.IO.Path.Combine(dir, "Fun Overlay"), Fun);
            Write(System.IO.Path.Combine(dir, "Replay Editor Keyframes"), Keyframes);
        }
        catch { /* a README is a courtesy: never a reason to fail */ }
    }

    /// <summary>The importer tool (a single HTML page carried by the DLL) is written at the root of the pack folder, rewritten when the DLL carries a different one.</summary>
    static void ExportImporter(string dir)
    {
        try
        {
            if (Res.Bytes("HankModPack.tools.Hank_Object_Importer.html") is not { } bytes) return;
            var path = System.IO.Path.Combine(dir, "Hank Object Importer.html");
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) File.WriteAllBytes(path, bytes);
        }
        catch { }
    }

    static void Write(string folder, string text)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(folder, "README.txt");
            var body = string.Join("\r\n", text.Replace("\r", "").Split('\n').Select(l => l.StartsWith("        ") ? l.Substring(8) : l)) + "\r\n";
            if (!File.Exists(path) || File.ReadAllText(path) != body) File.WriteAllText(path, body);
        }
        catch { }
    }
}
