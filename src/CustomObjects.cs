using System.Globalization;
using System.Text.Json.Nodes;
using Jibbers.Sdk;
using Jibbers.Sdk.Interop;

namespace HankModPack;

/// <summary>
/// Custom objects: every sub folder of "Hank Mod Pack/Custom Objects" is a category, every .obj in it an object (with the .png or .jpg of the same name as its texture
/// and an optional .json with a light: {"light":{"x":0,"y":0.5,"z":0.1,"type":"Spot","pitch":0,"intensity":4,"range":60,"beam":100,"color":"#FFF2D0"}}).
/// Objects are placed from the Custom objects window of the quick menu (Settings), resized, moved, turned and lit there.
/// </summary>
internal sealed unsafe class CustomInstance
{
    public int Id; public string Category = "", Name = "";
    public Vector3 Pos; public float Yaw, Pitch, Roll, Scale = 1f;
    /// <summary>Stretch along the object's own axes (1 = none): the real size on each axis is Scale * Sx / Sy / Sz.</summary>
    public float Sx = 1f, Sy = 1f, Sz = 1f;
    /// <summary>Collision: 0 none, 1 object, 2 rail, 3 box. Every type is made of boxes (centre and size in the model's units, before the object's size): found from the shape for an object, one around the model for a rail or a box, then edited freely.</summary>
    public int ColType; public bool ColShow; public int ColSel; public List<float[]> ColBoxes = new();   // each box: centre x, y, z then size x, y, z
    public OwnedGameObject? Root, LightGo; public nint LightComp;
    /// <summary>The light made visible: 0 nothing, 1 ball, 2 flat panel (a light sign). Size: ShW (ball diameter / panel width) and ShH (panel height), in metres before the object's size.</summary>
    public OwnedGameObject? Head; public nint HeadTr; public float HeadYaw, HeadPitch; public bool CamTrack = true;   // the camera on its tripod: the head turns (in the object's own frame)
    public int Shape; public float ShW = 0.5f, ShH = 0.5f; public OwnedGameObject? ShapeGo; public nint ShapeTr, ShapeRend; public int ShapeBuilt = -1, ShapeCol = -1;
    public bool HasLight, LightOn = true; public int LightType; public float I = 4, R = 60, B = 100, S = 0.2f, Cr = 1, Cg = 0.95f, Cb = 0.8f; public int Shadows = 2;
    public float Lx, Ly, Lz, LPitch, LYaw, TopY = 0.5f;
    public bool Visible = true, Hidden, UseRot, Placed2; public Quaternion Rot = new(0, 0, 0, 1); public nint Target; public int Lens, LensApplied = -1; public float Bk, Bd = 50f; public WinchState? W;
    /// <summary>Attached to another object (its Id, 0 = none): it moves, turns and grows with it. LPos / LRot / LScale = where it sits in the parent's own frame.</summary>
    public float Hue, HueApplied; public long HueAt;   // hue shift of the model's colours, in degrees (0 = as imported)
    public Vector3 RopeAt = new(0, 1, 0);   // a winch made from an imported model: where the rope leaves it, in the object's own space (before its size)
    public bool WinchBuiltin => W != null && Name == Winch.Name;
    public bool WinchModel => W != null && Name != Winch.Name;
    public int DroneId;   // the drone object: its light / model lives in the replay editor's drone system (0 = not a drone)
    public int ParentId; public Vector3 LPos; public Quaternion LRot = new(0, 0, 0, 1); public float LScale = 1f;
    public string Label => $"{Name} #{Id}";
}

internal static unsafe class CustomObjectsStore
{
    internal const string LightOnly = "+ Light source (no model)";
    internal static string Dir => System.IO.Path.Combine(PackFiles.Dir, "Custom Objects");
    internal static readonly List<CustomInstance> Placed = new();
    /// <summary>Quick menu: every light of the placed custom objects is switched off (the objects keep their own on / off setting).</summary>
    internal static bool LightsOff;
    static int nextId;
    static bool inited;
    static Action<string>? log;

    internal static void Init(Action<string> logger)
    {
        log = logger;
        if (inited) return; inited = true;
        Jibbers.Sdk.Game.Event.ChangeScene.Subscribe(_ => MainThread.Run(DisposeAll));
    }
    static void Log(string m) { if (log is { } l) l("custom objects: " + m); else Jibbers.Sdk.Log.Info("hank_mod_pack", "custom objects: " + m); }   // the files are installed before the window gives its log
    internal static void LogPublic(string m) => log?.Invoke(m);

    // ---------------------------------------------------------------- Folders
    static bool starterDone;
    internal static void EnsureStarter()
    {
        if (starterDone && Directory.Exists(Dir)) return;   // once a session (the object window asked for it, with the whole zip opened again, every 2 seconds)
        starterDone = true;
        try
        {
            Directory.CreateDirectory(Dir);
            var rd = System.IO.Path.Combine(Dir, "README.txt");
            var readme =
                "Custom objects\r\n\r\nOne folder per object. Put the objects in group folders (Custom Objects\\Light\\Lantern\\Lantern.obj, Custom Objects\\Props\\..., Custom Objects\\Wood\\...): the object dropper lists them by the name of the group folder (LB / RB changes folder); objects not in a group are in \"Other\". Make as many group folders as you like. Example for an object called Lantern:\r\n\r\n" +
                "  Custom Objects\\Lantern\\Lantern.obj           the model (the origin is the point the object stands on / turns around, with UV coordinates). Whatever its units, its largest side is brought to 1.5 m so every object comes in at about the same size; Lantern.json with {\"size\": 3} gives one object another size (0 = keep the model's own size).\r\n" +
                "  Custom Objects\\Lantern\\Lantern_base.png      its colour texture (Lantern.png works too). Optional.\r\n\r\n" +
                "PBR maps (all optional, any of them, .png or .jpg, next to the .obj). As soon as one is there the object is lit by the scene (it reacts to the lights and the sun) instead of being flat:\r\n" +
                "  Lantern_normal.png      normal map. If it comes from DirectX (Substance's default), call it Lantern_normal_dx.png and the green channel is flipped for Unity.\r\n" +
                "  Lantern_roughness.png   roughness (white = rough, black = shiny)\r\n" +
                "  Lantern_metallic.png    metallic (white = metal)\r\n" +
                "  Lantern_ao.png          ambient occlusion\r\n" +
                "  Lantern_height.png      height (a light parallax effect)\r\n" +
                "Other spellings work too: _albedo / _basecolor / _base_color (Substance: Mesh_Base_Color.png) / _color for the colour, _nrm for the normal, _rough, _metalness, _occlusion, _displacement. The log says \"with PBR maps\" when they were found.\r\n\r\n" +
                "Optional light (Lantern.json):\r\n" +
                "  {\"light\":{\"x\":0,\"y\":0.5,\"z\":0.1,\"type\":\"Spot\",\"pitch\":0,\"intensity\":4,\"range\":60,\"beam\":100,\"color\":\"#FFF2D0\"}}\r\n" +
                "  x/y/z = where the light is on the object, type = Spot or Point, pitch = degrees the beam is tilted down.\r\n\r\n" +
                "The folder name is the object's name in the object dropper (Quick menu > Custom objects).\r\n\r\n" +
                "COLLISION (so the rider can ride or hit the object): place the object, aim at it and open its edit window (R2), then the Collision tab: type Object (boxes found from the shape of the model: a bench gets one for the seat, one for each leg, one for the back), Rail or Box (a box around the model). Every type is a set of boxes you can add, duplicate, remove, size and move (Show the boxes helps; Find the boxes from the shape finds them again). It is saved when you leave the edit window, in Lantern.collision.json next to the model: every object of that model placed later, and after a restart, starts with it (you can also write {\"collision\": \"object\"} (or \"rail\" / \"box\") in Lantern.json). Rails and boxes are solid now; the game's grind is being linked. The log (\"collision: probe\") lists how the game builds its own rails.\r\n\r\n" +
                "THE WINCH is built into the mod: it is the last entry of the same object dropper list (Custom objects), there is nothing to install. Place it, then grab the handle with L1 / R1 near it: the winch reels the rope in and tows you. Its speed, length and hand are in the object's settings in the Custom objects window.\r\n" +
                "Your layouts (Custom Layouts) remember the winch like any other object.\r\n\r\n" +
                "HOW TO INSTALL AN OBJECT: the easiest is Hank Object Importer.html (one folder up, in Hank Mod Pack): open it in your browser, drop your model and textures (FBX, OBJ, GLB, GLTF, DAE, STL, PLY or a ZIP), download the ZIP and unzip it here. By hand: 1) make a folder here named after the object, 2) put the .obj (and its _base.png / PBR maps) inside, 3) restart the game or reopen the object dropper. Every folder of Hank Mod Pack has a README.txt that explains its files.\r\n";
            if (!File.Exists(rd) || File.ReadAllText(rd) != readme) File.WriteAllText(rd, readme);   // rewritten when the mod's text changes (new features)
            RemoveOldStarter(); RemoveRustyCar();
            // (the starter lamps are gone) the objects built into the mod
            if (Directory.EnumerateFiles(Dir, "*.obj", SearchOption.AllDirectories).Any()) { InstallDropperObjects(); return; }
            var asm = typeof(CustomObjectsStore).Assembly;
            foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("custom/")))
            {
                var parts = res.Substring("custom/".Length).Replace('\\', '/').Split('/');
                var file = parts[^1]; var objName = System.IO.Path.GetFileNameWithoutExtension(file);
                var path = System.IO.Path.Combine(Dir, objName, file);
                if (File.Exists(path)) continue;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                using var st = asm.GetManifestResourceStream(res); if (st == null) continue;
                using var fs = File.Create(path); st.CopyTo(fs);
            }
            InstallDropperObjects();
        }
        catch (Exception e) { Log("starter files: " + e.Message); }
    }
    /// <summary>The starter lamps the mod used to copy (Stage spot, Street lamp, Studio panel, Torch, Work lamp) are gone: the copies that were never changed are removed once.</summary>
    static readonly (string File, string Sha)[] oldStarter =
    {
        ("Stage spot.json", "8c6b7665fa87f70e9d7d3bcc3eb903368e7ae63e5fda645f7e6fcc14380dbe8d"),
        ("Stage spot.obj", "4f79f5858811b033a1d833f876efd023a9198d33b412296a936554f8834c00dd"),
        ("Stage spot.png", "45d4dff7a095b2217f173766f697f504dd1191099d1aaf003ceeb85be43ff4c7"),
        ("Street lamp.json", "721a513fbeb8841745d789c51bb01844329d013585c25e7be64b35f17ef9bdf3"),
        ("Street lamp.obj", "a345e8c58f4f18debf3a008f010e771e0da8df90af47bc6d49d4e7ce09a1efbb"),
        ("Street lamp.png", "c0c41d8fef87b1a4a601085fed481c81cc91bc5f50a5f34be5a930e8ac7cd126"),
        ("Studio panel.json", "c494a915e79cdaac193d9f4b593f52af04318a3b866cda637a8ccef3cd97843d"),
        ("Studio panel.obj", "e45007684d602f78d365be471408ed83b7cedce9eda054ab78f86721912bc48f"),
        ("Studio panel.png", "18da202e0e64c43af558837a6c9bdce631239b20a87268b1df7857d7972f5a1b"),
        ("Torch.json", "16c075641c2a4e45ea19ef0c1b87a8dfa804350d0731edb8466bd609595ace81"),
        ("Torch.obj", "0a14c94d12b64f4695a34d20ee287686a1b470bef687b0f74d035b6ed3804631"),
        ("Torch.png", "c17ed2f2790277bb7ea7c560b7456c66576876658de55f9fc9daf956caf91a9e"),
        ("Work lamp.json", "7d42bf1d52a4343c7955026585b09f82cd97a2069ee57522c64d26a895527e27"),
        ("Work lamp.obj", "800e669ebd51ca64fb90db35321853d119da89096b7549e83790b617bae73d50"),
        ("Work lamp.png", "7a1c221972cca5b718c096302c88a229dbf0d2ec10064d70fdc53920885ef6ce")
    };
    static readonly (string File, string Sha)[] oldRusty =
    {
        ("Rusty_Car_ao.png", "efe04dc1d5d894e59afd7d249596151a510bde03fdd035d37ba815bb0bbdd398"),
        ("Rusty_Car_metallic.png", "7b6746e3e1ea1500da2990f7b2ed7f3b6c9a67ed482f0bb23a2b5825930e298b"),
        ("Rusty_Car_normal.png", "0229a66240a09b7e6ea124147c51950027cdebfb7cecf8f32f3d7561aad04b40"),
        ("Rusty_Car_roughness.png", "132ab26da8a42b48895319da8fe41f92e07616199bbcfa6f71fb5a645366d398"),
        ("Rusty_Car.obj", "f3532dc22175108d5ff00a5e195e772bdc92d8e96d529375a67ba634bec2b893"),
        ("Rusty_Car_base.png", "4b386b40ba6c3aa24b05d0214198241d24cee6da7583864751deb4ac347135f4")
    };
    /// <summary>Rusty Car is no longer built in: its unchanged files are removed once (and it is not installed any more).</summary>
    /// <summary>The one-time steps used to leave a small hidden file in Custom Objects each: they live in the pack's state.txt now, and the old file is deleted.</summary>
    static bool OldMarkerDone(string oldFile, string key)
    {
        try
        {
            var path = System.IO.Path.Combine(Dir, oldFile);
            if (File.Exists(path)) { PackFiles.MarkDone(key); File.Delete(path); return true; }
        }
        catch { }
        return PackFiles.Done(key);
    }
    static void RemoveRustyCar()
    {
        try
        {
            if (OldMarkerDone(".removed_rusty_car.txt", "co_removed_rusty_car")) return;
            var folder = System.IO.Path.Combine(Dir, "Rusty Car");
            if (Directory.Exists(folder))
            {
                foreach (var (file, sha) in oldRusty)
                {
                    var path = System.IO.Path.Combine(folder, file); if (!File.Exists(path)) continue;
                    using var sh = System.Security.Cryptography.SHA256.Create();
                    if (Convert.ToHexString(sh.ComputeHash(File.ReadAllBytes(path))).ToLowerInvariant() == sha) File.Delete(path);
                }
                try { if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); } catch { }
            }
            PackFiles.MarkDone("co_removed_rusty_car"); Log("Rusty Car removed");
        }
        catch (Exception e) { Log("rusty car: " + e.Message); }
    }
    static void RemoveOldStarter()
    {
        try
        {
            if (OldMarkerDone(".removed_starter_lamps.txt", "co_removed_starter_lamps")) return;
            var folders = new List<string>(); var removed = 0;
            foreach (var (file, sha) in oldStarter)
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(file);
                foreach (var folder in new[] { System.IO.Path.Combine(Dir, name), System.IO.Path.Combine(Dir, "Lamps", name), System.IO.Path.Combine(Dir, "Lamps") })
                {
                    var path = System.IO.Path.Combine(folder, file); if (!File.Exists(path)) continue;
                    using var sh = System.Security.Cryptography.SHA256.Create(); var h = Convert.ToHexString(sh.ComputeHash(File.ReadAllBytes(path))).ToLowerInvariant();
                    if (h == sha) { File.Delete(path); removed++; if (!folders.Contains(folder)) folders.Add(folder); }
                }
            }
            foreach (var f in folders) { try { if (Directory.Exists(f) && !Directory.EnumerateFileSystemEntries(f).Any()) Directory.Delete(f); } catch { } }
            PackFiles.MarkDone("co_removed_starter_lamps");
            if (removed > 0) Log($"starter lamps removed ({removed} files)");
        }
        catch (Exception e) { Log("starter lamps: " + e.Message); }
    }
    /// <summary>The objects built into the mod (benches, cars, lights...): each folder is copied once, the first time; one you delete is not brought back.</summary>
    /// <summary>The folder each built-in object goes in: Custom Objects\<folder>\<object>\ (the folders are the groups of the object dropper).</summary>
    static readonly Dictionary<string, string> BuiltInFolder = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Worklight"] = "Light", ["Lantern"] = "Light", ["Glowstick"] = "Light", ["Portable Light"] = "Light", ["Flood Light"] = "Light",
        ["Park Bench"] = "Wood", ["Modern Bench"] = "Wood", ["Fancy bench"] = "Wood", ["Wooden Palette"] = "Wood",
        ["Telephone Booth"] = "Props", ["Dumpster"] = "Props", ["Boat"] = "Props", ["Dodge Challenger"] = "Props",
        ["Camera Tripod"] = "Tools", ["Flatrail"] = "Rails", ["Concrete Pipe"] = "Rails", ["Pvc Pipe"] = "Rails", ["Steelbeam"] = "Rails",
    };
    static string ObjDir(string name) => BuiltInFolder.TryGetValue(name, out var f) ? System.IO.Path.Combine(Dir, f, name) : System.IO.Path.Combine(Dir, name);

    /// <summary>Objects installed by an earlier version sit directly in Custom Objects: they move into their folder (nothing else is touched).</summary>
    static void MigrateBuiltInFolders()
    {
        foreach (var (name, folder) in BuiltInFolder)
        {
            try
            {
                var old = System.IO.Path.Combine(Dir, name); var neu = System.IO.Path.Combine(Dir, folder, name);
                if (!Directory.Exists(old) || Directory.Exists(neu)) continue;
                Directory.CreateDirectory(System.IO.Path.Combine(Dir, folder));
                Directory.Move(old, neu); Log($"object dropper: {name} moved into the folder {folder}");
            }
            catch (Exception e) { Log($"object dropper: {name}: could not move it into its folder: {e.Message}"); }
        }
    }

    static void InstallDropperObjects()
    {
        try
        {
            MigrateBuiltInFolders();
            var marker = System.IO.Path.Combine(Dir, ".installed_objects.txt");
            if (File.Exists(marker)) { try { foreach (var ln in File.ReadAllLines(marker)) if (ln.Trim().Length > 0) PackFiles.MarkDone("co_installed:" + ln.Trim()); File.Delete(marker); } catch { } }   // the marker file moved into the pack's state.txt
            var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var asm = typeof(CustomObjectsStore).Assembly;
            using var st = asm.GetManifestResourceStream("HankModPack.dropper_objects.zip"); if (st == null) return;
            using var zip = new System.IO.Compression.ZipArchive(st, System.IO.Compression.ZipArchiveMode.Read);
            var todo = zip.Entries.Where(e => e.Length > 0 && e.FullName.Contains('/')).GroupBy(e => e.FullName.Split('/')[0]).Where(g => !PackFiles.Done("co_installed:" + g.Key)).ToList();
            // the first Fancy bench was 28 MB (98 000 triangles): replaced by the light one (30 000 triangles, same textures)
            try
            {
                var fo = System.IO.Path.Combine(ObjDir("Fancy bench"), "Fancy bench.obj");
                if (File.Exists(fo) && new FileInfo(fo).Length > 10_000_000 && zip.GetEntry("Fancy bench/Fancy bench.obj") is { } fe)
                { using var es = fe.Open(); using var of = File.Create(fo); es.CopyTo(of); Log("object dropper: Fancy bench replaced by its light model"); }
            }
            catch (Exception e) { Log("object dropper: Fancy bench: " + e.Message); }
            // no object starts with a collider of its own any more: the type is chosen in the collision window, on any object
            try
            {
                var fj = System.IO.Path.Combine(ObjDir("Flatrail"), "Flatrail.json");
                if (File.Exists(fj) && File.ReadAllText(fj).Contains("\"collision\"")) { File.WriteAllText(fj, "{}"); Log("object dropper: Flatrail no longer starts with a collider"); }
            }
            catch (Exception e) { Log("object dropper: Flatrail.json: " + e.Message); }
            // the rail pipes (22 Dec): the Pvc Pipe is a new straight round tube, and the Concrete Pipe / Steelbeam shine less: their files are replaced once (the saved collisions stay)
            try
            {
                if (!PackFiles.Done("co_rails_refresh_1"))
                {
                    foreach (var e in zip.Entries.Where(e => e.Length > 0 && (e.FullName.StartsWith("Pvc Pipe/") || e.FullName.EndsWith("_roughness.jpg") && (e.FullName.StartsWith("Concrete Pipe/") || e.FullName.StartsWith("Steelbeam/")))))
                    {
                        var fol = ObjDir(e.FullName.Split('/')[0]); if (!Directory.Exists(fol)) continue;
                        var to = System.IO.Path.Combine(fol, System.IO.Path.GetFileName(e.FullName)); Extract(e, to);
                        if (to.EndsWith(".jpg")) File.Delete(System.IO.Path.ChangeExtension(to, ".png"));
                    }
                    PackFiles.MarkDone("co_rails_refresh_1"); Log("object dropper: rail pipes refreshed");
                }
            }
            catch (Exception e) { Log("object dropper: rail pipes: " + e.Message); }
            ReplacePngs(zip);
            if (todo.Count == 0) return;
            foreach (var g in todo)
            {
                var folder = ObjDir(g.Key);
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    foreach (var e in g) Extract(e, System.IO.Path.Combine(folder, System.IO.Path.GetFileName(e.FullName)));
                    Log($"object dropper: {g.Key} installed");
                }
                done.Add(g.Key);
            }
            foreach (var dn in done) PackFiles.MarkDone("co_installed:" + dn);
        }
        catch (Exception e) { Log("object dropper objects: " + e.Message); }
    }
    /// <summary>Writes a file of the objects' zip; under a temporary name first, so a stopped copy never leaves half a file.</summary>
    static void Extract(System.IO.Compression.ZipArchiveEntry e, string path)
    {
        var tmp = path + ".tmp";
        using (var es = e.Open()) using (var of = File.Create(tmp)) es.CopyTo(of);
        File.Move(tmp, path, true);
    }
    /// <summary>
    /// The pictures of the built-in objects are high quality .jpg now (three times lighter): the .png an earlier version installed are replaced, once. Only the exact files the mod shipped
    /// (their size and checksum are listed in the zip): a picture the player changed stays, and nothing comes back into a folder he emptied.
    /// </summary>
    static void ReplacePngs(System.IO.Compression.ZipArchive zip)
    {
        try
        {
            if (PackFiles.Done("co_jpg_1") || zip.GetEntry("replaced_png.txt") is not { } list) return;
            var known = new Dictionary<string, HashSet<(long, uint)>>();
            using (var rd = new StreamReader(list.Open()))
                while (rd.ReadLine() is { } line)
                    if (line.Split('|') is { Length: 3 } c)
                    {
                        if (!known.TryGetValue(c[0], out var set)) known[c[0]] = set = new();
                        set.Add((long.Parse(c[1], CultureInfo.InvariantCulture), uint.Parse(c[2], CultureInfo.InvariantCulture)));
                    }
            int replaced = 0, kept = 0, failed = 0; long saved = 0;
            foreach (var (name, versions) in known)
            {
                try
                {
                    var png = System.IO.Path.Combine(ObjDir(name.Split('/')[0]), name.Split('/')[1]); var info = new FileInfo(png);
                    var now = zip.GetEntry(System.IO.Path.ChangeExtension(name, ".jpg")) ?? zip.GetEntry(name);   // a few stay .png (transparent, or lighter that way)
                    if (!info.Exists || now is null) continue;
                    if (!versions.Any(v => v.Item1 == info.Length)) { kept++; continue; }
                    var crc = Crc32(File.ReadAllBytes(png)); if (!versions.Contains((info.Length, crc))) { kept++; continue; }
                    if (now.Name.EndsWith(".png") && now.Crc32 == crc) continue;
                    var to = System.IO.Path.Combine(info.DirectoryName!, now.Name); var before = info.Length;
                    Extract(now, to); if (to != png) File.Delete(png);
                    saved += before - now.Length; replaced++;
                }
                catch (Exception e) { failed++; Log($"object dropper: {name}: could not be replaced by its .jpg: {e.Message}"); }
            }
            if (failed == 0) PackFiles.MarkDone("co_jpg_1");   // a file in use: tried again at the next start
            Log($"object dropper: {replaced} pictures replaced by lighter ones ({saved / 1048576.0:0.0} MB freed), {kept} changed by the player and left as they are");
        }
        catch (Exception e) { Log("object dropper: jpg: " + e.Message); }
    }
    static uint Crc32(byte[] data)
    {
        Span<uint> table = stackalloc uint[256];
        for (uint i = 0; i < 256; i++) { var c = i; for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; table[(int)i] = c; }
        var crc = 0xFFFFFFFFu; foreach (var b in data) crc = table[(int)((crc ^ b) & 0xFF)] ^ (crc >> 8);
        return ~crc;
    }
    /// <summary>Every object: one folder each ("Custom Objects/Lantern/Lantern.obj"); a folder deeper down is found too. Name -> the .obj file.</summary>
    static readonly Dictionary<string, string> catOf = new(StringComparer.OrdinalIgnoreCase);
    const string OtherFolder = "Other";
    static Dictionary<string, string>? idxCache; static long idxAt;
    static Dictionary<string, string> Index()
    {
        if (idxCache != null && Environment.TickCount64 - idxAt < 2000) return idxCache;   // the window asks several times a frame
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        catOf.Clear();
        try
        {
            EnsureStarter();
            foreach (var dir in Directory.EnumerateDirectories(Dir, "*", SearchOption.AllDirectories).Prepend(Dir))
            {
                var objs = Directory.GetFiles(dir, "*.obj");
                foreach (var f in objs)
                {
                    var name = objs.Length == 1 && dir != Dir ? System.IO.Path.GetFileName(dir) : System.IO.Path.GetFileNameWithoutExtension(f);
                    if (!map.ContainsKey(name))
                    {
                        map[name] = f;
                        // Custom Objects\\<folder>\\<object>\\<object>.obj: the first folder is the group; objects directly in Custom Objects\\<object>\\ go in "Other"
                        var rel = System.IO.Path.GetRelativePath(Dir, f).Split('\\', '/');
                        catOf[name] = rel.Length >= 3 ? rel[0] : OtherFolder;
                    }
                }
            }
        }
        catch { }
        idxCache = map; idxAt = Environment.TickCount64;
        return map;
    }
    /// <summary>One single list: the category is always "".</summary>
    internal static List<string> Categories()
    {
        Index();
        var l = catOf.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c == OtherFolder ? 1 : 0).ThenBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
        l.RemoveAll(c => string.Equals(c, WinchFolder, StringComparison.OrdinalIgnoreCase) || c == ToolsFolder);
        l.Insert(0, WinchFolder); l.Insert(1, ToolsFolder);   // the winch folder always comes first, then the tools (drone)
        return l;
    }
    const string ToolsFolder = "Tools";
    /// <summary>The "Winch" folder: the built-in winch, and every model put in a folder of that name (the tow rope is then placed on that model).</summary>
    internal const string WinchFolder = "Winch";
    internal const string DroneName = "Drone";
    /// <summary>The camera on a tripod (Tools folder): the tripod is the object, the head (the camera) is a second model that turns.</summary>
    internal const string CamName = "Camera Tripod", CamHeadName = "Camera Tripod Head";
    internal static List<string> Objects(string cat)
    {
        Prefetch(); Index();
        if (cat == ToolsFolder) return new List<string> { DroneName }.Concat(catOf.Where(kv => string.Equals(kv.Value, ToolsFolder, StringComparison.OrdinalIgnoreCase) && kv.Key != CamHeadName).Select(kv => kv.Key).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)).ToList();
        if (string.Equals(cat, WinchFolder, StringComparison.OrdinalIgnoreCase))
            return catOf.Where(kv => string.Equals(kv.Value, cat, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Prepend(Winch.Name).ToList();
        return catOf.Where(kv => string.Equals(kv.Value, cat, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------------------------------------------------------------- Meshes
    sealed class Loaded { public byte[]? ColBytes; public (int, int, byte[]?)? ColPx; public Queue<Action>? Todo; public string Key = ""; public int Collision; public List<float[]>? ColBoxes; public float TopY = 0.5f; public nint Mesh, Tex, Normal, Mrs, Ao, Height; public float Smooth = 0.3f; public DateTime Stamp; public JsonObject? Light; }
    static readonly Dictionary<string, Loaded> cache = new();

    static Loaded? Load(string cat, string name)
    {
        var key = name;
        if (!Index().TryGetValue(name, out var objPath)) { Log($"{name}: not found"); return null; }
        var dir = System.IO.Path.GetDirectoryName(objPath)!; var stem = System.IO.Path.GetFileNameWithoutExtension(objPath);
        try
        {
            var stamp = File.GetLastWriteTimeUtc(objPath);
            if (cache.TryGetValue(key, out var c) && c.Stamp == stamp && c.Mesh != 0 && !Unity.IsNull(c.Mesh)) return c;
            // the file is usually already read and parsed by a background thread (Prefetch), so the frame does not stall on it
            ObjData parsedObj;
            if (prefetched.TryRemove(key, out var pt) && pt.Stamp == stamp) { try { parsedObj = pt.Task.Result; } catch { parsedObj = ParseObj(File.ReadAllLines(objPath)); } }
            else parsedObj = ParseObj(File.ReadAllLines(objPath));
            var (P, N, U, I) = parsedObj;
            if (P.Length == 0) { Log($"{key}: no triangles"); return null; }
            // an object keeps the size of its model; only a huge one (largest side over 20 m, a wrong unit) is brought down to 15 m, or to the "size" of its .json
            {
                double? want = null; var jsFit = System.IO.Path.Combine(dir, stem + ".json"); if (!File.Exists(jsFit)) jsFit = Directory.GetFiles(dir, "*.json").FirstOrDefault(f => !f.EndsWith(".collision.json", StringComparison.OrdinalIgnoreCase)) ?? jsFit;
                try { if (File.Exists(jsFit) && JsonNode.Parse(File.ReadAllText(jsFit)) is JsonObject jo) { if (jo["size"] is JsonNode sz) want = sz.GetValue<double>(); } } catch { }
                float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
                foreach (var q in P) { minX = Math.Min(minX, q.X); maxX = Math.Max(maxX, q.X); minY = Math.Min(minY, q.Y); maxY = Math.Max(maxY, q.Y); minZ = Math.Min(minZ, q.Z); maxZ = Math.Max(maxZ, q.Z); }
                var big = Math.Max(maxX - minX, Math.Max(maxY - minY, maxZ - minZ));
                if (want == null && big > 20f) want = 15;
                if (want is > 0 && big > 1e-5f) { var f = (float)want.Value / big; for (var i = 0; i < P.Length; i++) P[i] = new Vector3(P[i].X * f, P[i].Y * f, P[i].Z * f); Log($"{key}: largest side {big:0.##} -> {want.Value:0.##} m (x{f:0.###})"); }
            }
            var mk = Unity.Class("UnityEngine.Mesh"); var mesh = mk.New(); mk.Method(".ctor", 0).Invoke(mesh);
            if (P.Length > 65000) { var f32 = 1; Unity.Call(mesh, "set_indexFormat", (nint)(&f32)); }
            SetArr(mesh, "set_vertices", Unity.Class("UnityEngine.Vector3"), P);
            if (N != null) SetArr(mesh, "set_normals", Unity.Class("UnityEngine.Vector3"), N);
            if (U != null) SetArr(mesh, "set_uv", Unity.Class("UnityEngine.Vector2"), U);
            SetArr(mesh, "set_triangles", Il2Cpp.RequireClass("mscorlib.dll", "System.Int32"), I);
            if (N == null) Unity.Call(mesh, "RecalculateNormals");
            Unity.Call(mesh, "RecalculateBounds");
            var l = new Loaded { Mesh = Pin.Scene(mesh), Stamp = stamp, TopY = P.Max(q => q.Y) };
            l.Key = key;
            LoadMaps(l, dir, stem);   // the colour now, the PBR maps one per frame afterwards (Pump)
            var js = System.IO.Path.Combine(dir, stem + ".json"); if (!File.Exists(js)) js = Directory.GetFiles(dir, "*.json").FirstOrDefault(f => !f.EndsWith(".collision.json", StringComparison.OrdinalIgnoreCase)) ?? js;
            if (File.Exists(js)) { try { var jn = JsonNode.Parse(File.ReadAllText(js)); l.Light = jn?["light"] as JsonObject; l.Collision = ParseCollision(jn?["collision"]); } catch (Exception e) { Log($"{key}.json: {e.Message}"); } }
            // the collision saved with the object (its own file next to the model, like the light): <Name>.collision.json
            try
            {
                var cf = System.IO.Path.Combine(dir, stem + ".collision.json");
                if (File.Exists(cf) && JsonNode.Parse(File.ReadAllText(cf)) is JsonObject co)
                {
                    l.Collision = ParseCollision(co["type"]); l.ColBoxes = ReadBoxes(co["boxes"]);
                    savedCol[key] = File.ReadAllText(cf);
                }
            }
            catch (Exception e) { Log($"{key}.collision.json: {e.Message}"); }
            cache[key] = l;
            Log($"{key}: {P.Length} vertices, {I.Length / 3} triangles" + (l.Tex != 0 ? ", textured" : "") + (HasMaps(l) ? ", with PBR maps" : "") + (l.Light != null ? ", with a light" : "") + (l.ColBoxes is { Count: > 0 } ? $", collision ({l.ColBoxes.Count} box(es))" : ""));
            return l;
        }
        catch (Exception e) { Log($"{key}: {e.Message}"); return null; }
    }

    static bool HasMaps(Loaded l) => l.Normal != 0 || l.Mrs != 0 || l.Ao != 0 || l.Height != 0;

    /// <summary>The pictures next to a model. A .png comes before a .jpg of the same map: it is the one a player put there himself.</summary>
    static string[] Pictures(string dir) => new[] { ".png", ".jpg", ".jpeg" }.SelectMany(x => Directory.GetFiles(dir, "*" + x).Where(f => f.EndsWith(x, StringComparison.OrdinalIgnoreCase))).ToArray();

    /// <summary>Finds the base colour and the PBR maps next to the .obj: Name.png or Name.jpg (colour), Name_normal / _roughness / _metallic / _ao / _height (other spellings work too).</summary>
    static void LoadMaps(Loaded l, string dir, string stem)
    {
        var pics = Pictures(dir);
        string? col = null, nrm = null, rgh = null, met = null, ao = null, hgt = null; var maps = new HashSet<string>();
        foreach (var f in pics)
        {
            var n = System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
            var rest = n.StartsWith(stem.ToLowerInvariant()) ? n.Substring(stem.Length) : n;
            var t = rest.Trim('_', '-', ' ', '.');
            bool Has(params string[] k) => k.Any(x => t == x || t.EndsWith("_" + x) || t.EndsWith("-" + x) || t.EndsWith(" " + x) || t.StartsWith(x + "_") || t.StartsWith(x + "-") || t.StartsWith(x + " "));
            if (Has("normal", "normalgl", "normaldx", "normal_gl", "normal_dx", "nrm", "nor", "normalmap")) { nrm ??= f; maps.Add(f); }
            else if (Has("roughness", "rough", "gloss", "glossiness")) { rgh ??= f; maps.Add(f); }
            else if (Has("metallic", "metalness", "metal")) { met ??= f; maps.Add(f); }
            else if (Has("ao", "occlusion", "ambientocclusion", "ambient_occlusion")) { ao ??= f; maps.Add(f); }
            else if (Has("height", "displacement", "disp", "bump", "parallax")) { hgt ??= f; maps.Add(f); }
        }
        var main = pics.FirstOrDefault(f => string.Equals(System.IO.Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase));
        // the colour: Name_base / _basecolor / _base_color (Substance: Mesh_Base_Color) / _albedo / _color / _diffuse, with any prefix
        var colKeys = new[] { "base_color", "basecolor", "base color", "base-color", "base", "albedo", "diffuse", "color", "colour" };
        string? baseTex = null;
        foreach (var pass in new[] { 0, 1 })
            foreach (var k in colKeys)
            {
                baseTex ??= pics.FirstOrDefault(f => !maps.Contains(f) && System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant() is var b
                    && (pass == 0 ? b == stem.ToLowerInvariant() + "_" + k || b == k : b.EndsWith("_" + k) || b.EndsWith("-" + k) || b.EndsWith(" " + k)));
            }
        if (baseTex != null) col = baseTex;
        else if (main != null && !maps.Contains(main)) col = main;
        else col = pics.FirstOrDefault(f => !maps.Contains(f) && System.IO.Path.GetFileNameWithoutExtension(f).ToLowerInvariant().StartsWith(stem.ToLowerInvariant())) ?? pics.FirstOrDefault(f => !maps.Contains(f));
        if (col != null) { l.ColBytes = File.ReadAllBytes(col); l.Tex = Pin.Scene(LoadPng(l.ColBytes)); }
        // The other maps are decoded one step per frame (Pump): a frame of 80 ms or more makes the game's performance guard pause the mod.
        var todo = l.Todo = new Queue<Action>();
        if (nrm != null) todo.Enqueue(() => { var (w, h, px) = Pixels(File.ReadAllBytes(nrm)); if (px != null) { var dx = System.IO.Path.GetFileNameWithoutExtension(nrm).ToLowerInvariant().Contains("dx"); for (int i = 0; i < px.Length; i += 4) { if (dx) px[i + 1] = (byte)(255 - px[i + 1]); px[i + 3] = 255; } l.Normal = Pin.Scene(MakeLinear(w, h, px)); } });
        if (ao != null) todo.Enqueue(() => { var (w, h, px) = Pixels(File.ReadAllBytes(ao)); if (px != null) l.Ao = Pin.Scene(MakeLinear(w, h, px)); });
        if (hgt != null) todo.Enqueue(() => { var (w, h, px) = Pixels(File.ReadAllBytes(hgt)); if (px != null) l.Height = Pin.Scene(MakeLinear(w, h, px)); });
        if (met != null || rgh != null)
        {
            (int, int, byte[]?) mp = (0, 0, null), rp = (0, 0, null);
            if (met != null) todo.Enqueue(() => mp = Pixels(File.ReadAllBytes(met)));
            if (rgh != null) todo.Enqueue(() => rp = Pixels(File.ReadAllBytes(rgh)));
            todo.Enqueue(() => l.Mrs = Pin.Scene(MakeMrsFrom(l, mp, rp)));
        }
    }

    // ---- staged loading: background parse, maps one per frame, a slow warm-up of the whole list
    sealed record Prefetched(DateTime Stamp, System.Threading.Tasks.Task<ObjData> Task);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Prefetched> prefetched = new();
    static bool warmStarted; static readonly Queue<string> warmQueue = new(); static float warmNext;
    /// <summary>Starts reading and parsing every model on a background thread (the list is open: one of them is going to be picked), then warms them up one by one.</summary>
    internal static void Prefetch()
    {
        if (warmStarted) return; warmStarted = true;
        try
        {
            var items = Index().Where(kv => !cache.ContainsKey(kv.Key)).ToList();
            foreach (var kv in items) warmQueue.Enqueue(kv.Key);
            System.Threading.Tasks.Task.Run(() =>
            {
                foreach (var kv in items)
                {
                    try { var path = kv.Value; var st = File.GetLastWriteTimeUtc(path); prefetched[kv.Key] = new Prefetched(st, System.Threading.Tasks.Task.FromResult(ParseObj(File.ReadAllLines(path)))); }
                    catch { }
                }
            });
        }
        catch (Exception e) { Log("prefetch: " + e.Message); }
    }
    /// <summary>Every frame: the next staged step (at most ~20 ms), and every 2 s the next model of the list is loaded in advance.</summary>
    internal static void Pump()
    {
        try
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            foreach (var l in cache.Values.ToList())
            {
                if (l.Todo is not { Count: > 0 } q) continue;
                while (q.Count > 0)
                {
                    var step = q.Dequeue();
                    try { step(); } catch (Exception e) { Log("maps: " + e.Message); }
                    if (q.Count == 0) FinishMaps(l);
                    if (System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds > 20) return;
                }
            }
            if (warmQueue.Count > 0 && Unity.Time >= warmNext)
            {
                var name = warmQueue.Peek();
                if (cache.ContainsKey(name)) { warmQueue.Dequeue(); return; }
                if (!prefetched.ContainsKey(name)) return;   // still being read by the background thread
                warmQueue.Dequeue(); warmNext = Unity.Time + 2f; Load("", name);
            }
        }
        catch (Exception e) { Log("pump: " + e.Message); }
    }
    /// <summary>The last map of an object is in: tangents for the normal map, and the objects already placed get their lit material.</summary>
    static void FinishMaps(Loaded l)
    {
        try
        {
            if (l.Normal != 0) Unity.Call(l.Mesh, "RecalculateTangents");
            if (!HasMaps(l)) return;
            Log($"{l.Key}: PBR maps ready");
            nint mat = 0;
            foreach (var inst in Placed)
            {
                if (inst.Name != l.Key || inst.Root == null) continue;
                var rend = Unity.GetComponent(inst.Root.Target, Unity.Class("UnityEngine.MeshRenderer")); if (rend == 0) continue;
                ApplyMaterial(inst, l, rend); _ = mat;
            }
        }
        catch (Exception e) { Log("maps: " + e.Message); }
    }


    /// <summary>The RGBA bytes of a PNG (rows bottom to top, as Unity stores them).</summary>
    static (int, int, byte[]?) Pixels(byte[] png)
    {
        var t = LoadPng(png); if (t == 0) return (0, 0, null);
        var w = Unity.Call<int>(t, "get_width"); var h = Unity.Call<int>(t, "get_height");
        var arr = Unity.Class("UnityEngine.Texture2D").Method("GetPixels32", 0).Invoke(t); if (arr == 0) return (0, 0, null);
        var n = Il2Cpp.ArrayLength(arr) * 4; var px = new byte[n]; new Span<byte>((void*)Il2Cpp.ArrayData(arr), n).CopyTo(px);
        try { Unity.Destroy(t); } catch { }
        return (w, h, px);
    }

    /// <summary>A texture read as plain data (no sRGB conversion), for normal / metallic / AO / height maps.</summary>
    static nint MakeLinear(int w, int h, byte[] rgba)
    {
        var k = Unity.Class("UnityEngine.Texture2D"); var tex = k.New(); int fmt = 4; byte mips = 1, lin = 1;
        k.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean", "System.Boolean").Invoke(tex, (nint)(&w), (nint)(&h), (nint)(&fmt), (nint)(&mips), (nint)(&lin));
        var arr = Il2Cpp.NewArray(Il2Cpp.RequireClass("UnityEngine.CoreModule.dll", "UnityEngine.Color32"), rgba.Length / 4);
        rgba.CopyTo(new Span<byte>((void*)Il2Cpp.ArrayData(arr), rgba.Length));
        k.Method("SetPixels32", 1).Invoke(tex, arr); Unity.Call(tex, "Apply");
        UnityProperties.Set(tex, "set_wrapMode", 0); UnityProperties.Set(tex, "set_filterMode", 2);
        return tex;
    }

    /// <summary>Metallic (R) and smoothness (A) in one texture, as the lit shader reads them; sets l.Smooth.</summary>
    static nint MakeMrs(Loaded l, byte[]? metPng, byte[]? rghPng) => MakeMrsFrom(l, metPng != null ? Pixels(metPng) : (0, 0, null), rghPng != null ? Pixels(rghPng) : (0, 0, null));
    static nint MakeMrsFrom(Loaded l, (int, int, byte[]?) met, (int, int, byte[]?) rgh)
    {
        var (mw, mh, mp) = met; var (rw, rh, rp) = rgh;
        int W = Math.Max(mw, rw), H = Math.Max(mh, rh);
        if (W <= 0 || H <= 0) return 0;
        var o = new byte[W * H * 4];
        // the smoothness scale: the shader multiplies the map by _Smoothness, which is also what is used if the game left the map variants out of the build: so it is the (almost) highest smoothness of the object, never a mirror
        float smooth = 0.3f;
        if (rp != null) { var hist = new int[256]; for (int i = 0; i < rp.Length; i += 4) hist[255 - rp[i]]++; long tot = rp.Length / 4, acc = 0; int cut = 0; for (int v = 255; v >= 0; v--) { acc += hist[v]; if (acc >= tot * 0.02) { cut = v; break; } } smooth = Math.Clamp(cut / 255f, 0.05f, 1f); }
        l.Smooth = smooth;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var d = (y * W + x) * 4;
                o[d] = mp != null ? mp[((y * mh / H) * mw + x * mw / W) * 4] : (byte)0;
                o[d + 3] = rp != null ? (byte)Math.Min(255, (255 - rp[((y * rh / H) * rw + x * rw / W) * 4]) / (smooth * 255f) * 255f) : (byte)255;
                o[d + 1] = o[d + 2] = 0;
            }
        return MakeLinear(W, H, o);
    }

    /// <summary>A lit material from PNG / JPG bytes (the winch's embedded maps). 0 when the game has no lit shader.</summary>
    internal static nint PbrMaterial(byte[] col, byte[]? nrm, byte[]? met, byte[]? rgh)
    {
        var l = new Loaded { Tex = LoadPng(col) };
        if (nrm != null) { var (w, h, px) = Pixels(nrm); if (px != null) { for (int i = 3; i < px.Length; i += 4) px[i] = 255; l.Normal = Pin.Scene(MakeLinear(w, h, px)); } }
        if (met != null || rgh != null) l.Mrs = Pin.Scene(MakeMrs(l, met, rgh));
        return LitMaterial(l, true);
    }

    /// <summary>A lit material (URP Lit) with the PBR maps. Null when the game has no such shader.</summary>
    static nint LitMaterial(Loaded l, bool twoSided = false, nint baseTex = 0)
    {
        var find = Unity.Class("UnityEngine.Shader").Method("Find", 1); nint sh = 0; bool urp = true;
        foreach (var name in new[] { "Universal Render Pipeline/Lit", "Standard" })
        { sh = find.Invoke(0, Il2Cpp.String(name)); if (sh != 0 && !Unity.IsNull(sh)) break; sh = 0; urp = false; }
        if (sh == 0) { Log("no lit shader in the game: the PBR maps are ignored"); return 0; }
        var mk = Unity.Class("UnityEngine.Material"); var m = mk.New(); mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
        var setTex = mk.Method("SetTexture", "System.String", "UnityEngine.Texture"); var setF = mk.Method("SetFloat", "System.String", "System.Single"); var kw = mk.Method("EnableKeyword", "System.String");
        void Tex(string prop, nint t) { if (t != 0) setTex.Invoke(m, Il2Cpp.String(prop), t); }
        void F(string prop, float v) => setF.Invoke(m, Il2Cpp.String(prop), (nint)(&v));
        var bt0 = baseTex != 0 ? baseTex : l.Tex; Tex(urp ? "_BaseMap" : "_MainTex", bt0); if (urp && bt0 != 0) Tex("_MainTex", bt0);
        if (l.Normal != 0) { Tex("_BumpMap", l.Normal); F("_BumpScale", 1f); kw.Invoke(m, Il2Cpp.String("_NORMALMAP")); }
        F("_Metallic", 0f);   // with the map the shader reads the metal from it; without it (a variant the game left out) the object is not a black mirror
        if (l.Mrs != 0) { Tex("_MetallicGlossMap", l.Mrs); kw.Invoke(m, Il2Cpp.String("_METALLICSPECGLOSSMAP")); F("_Smoothness", l.Smooth); F("_GlossMapScale", l.Smooth); F("_Glossiness", l.Smooth); }
        else { F("_Smoothness", 0.3f); F("_Glossiness", 0.3f); }
        F("_SpecularHighlights", 1f); F("_EnvironmentReflections", 1f);
        if (twoSided) F("_Cull", 0f);
        if (l.Ao != 0) { Tex("_OcclusionMap", l.Ao); F("_OcclusionStrength", 1f); kw.Invoke(m, Il2Cpp.String("_OCCLUSIONMAP")); }
        if (l.Height != 0) { Tex("_ParallaxMap", l.Height); F("_Parallax", 0.02f); kw.Invoke(m, Il2Cpp.String("_PARALLAXMAP")); }
        Log($"lit material: {(urp ? "URP Lit" : "Standard")}, smoothness {l.Smooth:0.00}, maps: " + (l.Normal != 0 ? "normal " : "") + (l.Mrs != 0 ? "metal/rough " : "") + (l.Ao != 0 ? "ao " : "") + (l.Height != 0 ? "height" : ""));
        return m;
    }

    internal static nint LoadPng(byte[] png)
    {
        var k = Unity.Class("UnityEngine.Texture2D"); var tex = k.New(); var two = 2;
        k.Method(".ctor", "System.Int32", "System.Int32").Invoke(tex, (nint)(&two), (nint)(&two));
        var arr = Il2Cpp.NewArray(Il2Cpp.RequireClass("mscorlib.dll", "System.Byte"), png.Length);
        png.CopyTo(new Span<byte>((void*)Il2Cpp.ArrayData(arr), png.Length));
        var conv = Il2Cpp.RequireClass("UnityEngine.ImageConversionModule.dll", "UnityEngine.ImageConversion");
        if (!conv.Method("LoadImage", "UnityEngine.Texture2D", "System.Byte[]").Invoke<bool>(0, tex, arr)) return 0;
        UnityProperties.Set(tex, "set_wrapMode", 0); UnityProperties.Set(tex, "set_filterMode", 1);
        return tex;
    }

    internal static nint MeshFromFile(string objPath) => MeshFrom(ParseObj(File.ReadAllLines(objPath)));
    /// <summary>The box around a model read from its text (centre x/y/z, size x/y/z), without touching the engine.</summary>
    internal static float[]? BoxOf(ObjData data)
    {
        var P = data.P; if (P.Length == 0) return null;
        float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
        foreach (var q in P) { x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y); z0 = Math.Min(z0, q.Z); z1 = Math.Max(z1, q.Z); }
        return new[] { (x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2, x1 - x0, y1 - y0, z1 - z0 };
    }
    /// <summary>A mesh made from a model's arrays.</summary>
    internal static nint MeshFrom(ObjData data)
    {
        var (P, N, U, I) = data;
        if (P.Length == 0) return 0;
        var mk = Unity.Class("UnityEngine.Mesh"); var mesh = mk.New(); mk.Method(".ctor", 0).Invoke(mesh);
        if (P.Length > 65000) { var f32 = 1; Unity.Call(mesh, "set_indexFormat", (nint)(&f32)); }
        SetArr(mesh, "set_vertices", Unity.Class("UnityEngine.Vector3"), P);
        if (N != null) SetArr(mesh, "set_normals", Unity.Class("UnityEngine.Vector3"), N);
        if (U != null) SetArr(mesh, "set_uv", Unity.Class("UnityEngine.Vector2"), U);
        SetArr(mesh, "set_triangles", Il2Cpp.RequireClass("mscorlib.dll", "System.Int32"), I);
        if (N == null) Unity.Call(mesh, "RecalculateNormals");
        Unity.Call(mesh, "RecalculateBounds");
        return mesh;
    }

    internal static void SetArr<T>(nint mesh, string setter, Il2CppClass element, T[] values) where T : unmanaged
    {
        var arr = Il2Cpp.NewArray(element, values.Length);
        values.AsSpan().CopyTo(new Span<T>((void*)Il2Cpp.ArrayData(arr), values.Length));
        Unity.Call(mesh, setter, arr);
    }

    internal sealed record ObjData(Vector3[] P, Vector3[]? N, Vector2[]? U, int[] I);
    /// <summary>A Wavefront .obj (v, vt, vn, f with any face size) turned into Unity arrays: X mirrored and the winding flipped (OBJ is right-handed).</summary>
    internal static ObjData ParseObj(string[] lines)
    {
        var v = new List<Vector3>(); var vt = new List<Vector2>(); var vn = new List<Vector3>();
        var P = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var I = new List<int>();
        var map = new Dictionary<(int, int, int), int>();
        float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
        int Idx(string s, int count) { var i = int.Parse(s, CultureInfo.InvariantCulture); return i < 0 ? count + i : i - 1; }
        var anyN = false; var anyU = false;
        foreach (var raw in lines)
        {
            var line = raw.Trim(); if (line.Length < 2 || line[0] == '#') continue;
            var t = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (t[0])
            {
                case "v" when t.Length >= 4: v.Add(new Vector3(-F(t[1]), F(t[2]), F(t[3]))); break;
                case "vt" when t.Length >= 3: vt.Add(new Vector2(F(t[1]), F(t[2]))); break;
                case "vn" when t.Length >= 4: vn.Add(new Vector3(-F(t[1]), F(t[2]), F(t[3]))); break;
                case "f" when t.Length >= 4:
                    var corners = new List<int>();
                    for (var k = 1; k < t.Length; k++)
                    {
                        var parts = t[k].Split('/');
                        var vi = Idx(parts[0], v.Count); var ti = parts.Length > 1 && parts[1].Length > 0 ? Idx(parts[1], vt.Count) : -1; var ni = parts.Length > 2 && parts[2].Length > 0 ? Idx(parts[2], vn.Count) : -1;
                        if (vi < 0 || vi >= v.Count) continue;
                        if (!map.TryGetValue((vi, ti, ni), out var id))
                        {
                            id = P.Count; map[(vi, ti, ni)] = id; P.Add(v[vi]);
                            if (ti >= 0 && ti < vt.Count) { U.Add(vt[ti]); anyU = true; } else U.Add(new Vector2(0, 0));
                            if (ni >= 0 && ni < vn.Count) { N.Add(vn[ni]); anyN = true; } else N.Add(new Vector3(0, 1, 0));
                        }
                        corners.Add(id);
                    }
                    for (var k = 1; k + 1 < corners.Count; k++) { I.Add(corners[0]); I.Add(corners[k + 1]); I.Add(corners[k]); }
                    break;
            }
        }
        return new ObjData(P.ToArray(), anyN ? N.ToArray() : null, anyU ? U.ToArray() : null, I.ToArray());
    }

    // ---------------------------------------------------------------- Camera and ground
    internal static bool CameraPose(out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = new Quaternion(0, 0, 0, 1);
        if (fcOn) { pos = fcPos; rot = Euler(fcPitch, fcYaw, 0f); return true; }   // our own camera: the aim does not depend on what the game does with its camera
        try
        {
            var cam = fcCam != 0 && !Unity.IsNull(fcCam) ? fcCam : Unity.CallStatic(Unity.Class("UnityEngine.Camera"), "get_main");
            if (cam == 0 || Unity.IsNull(cam))
                foreach (var c in Unity.FindObjects(Unity.Class("UnityEngine.Camera"))) { if (!Unity.IsNull(c) && Unity.Call<bool>(c, "get_enabled")) { cam = c; break; } }
            if (cam == 0 || Unity.IsNull(cam)) return false;
            var tr = Unity.Transform(cam);
            pos = Unity.Call<Vector3>(tr, "get_position"); rot = Unity.Call<Quaternion>(tr, "get_rotation");
            return true;
        }
        catch { return false; }
    }
    static Il2CppMethod rayM, hitPoint; static bool rayReady;
    /// <summary>The ground under a point (a ray straight down), or null.</summary>
    internal static Vector3? Ground(Vector3 above) => RayHit(above, new Vector3(0, -1, 0), 400f);
    /// <summary>The first thing a ray hits (the camera's look direction places objects where you aim), or null.</summary>
    internal static Vector3? RayHit(Vector3 from, Vector3 down, float len)
    {
        try
        {
            if (!rayReady)
            {
                var physics = Il2Cpp.RequireClass("UnityEngine.PhysicsModule.dll", "UnityEngine.Physics");
                var hit = Il2Cpp.RequireClass("UnityEngine.PhysicsModule.dll", "UnityEngine.RaycastHit");
                rayM = physics.Method("Raycast", "UnityEngine.Vector3", "UnityEngine.Vector3", "UnityEngine.RaycastHit&", "System.Single", "System.Int32", "UnityEngine.QueryTriggerInteraction");
                hitPoint = hit.Method("get_point", 0); rayReady = true;
            }
            var mask = -5; var trig = 1;
            var buf = stackalloc byte[512]; new Span<byte>(buf, 512).Clear();
            var res = rayM.Invoke(0, (nint)(&from), (nint)(&down), (nint)buf, (nint)(&len), (nint)(&mask), (nint)(&trig));
            if (res == 0 || !Il2Cpp.Unbox<bool>(res)) return null;
            return hitPoint.Invoke<Vector3>((nint)buf);
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- Instances
    /// <summary>The placed object the camera is aiming at (the ray's closest pass within the object's size), or null.</summary>
    internal static CustomInstance? Aimed()
    {
        if (!CameraPose(out var cp, out var cq)) return null;
        var d = Rotate(cq, new Vector3(0, 0, 1)); CustomInstance? best = null; var bestT = float.MaxValue;
        foreach (var o in Placed)
        {
            if (o == Carrying) continue;
            var c = new Vector3(o.Pos.X, o.Pos.Y + o.TopY * o.Scale * o.Sy * 0.5f, o.Pos.Z);
            var v = new Vector3(c.X - cp.X, c.Y - cp.Y, c.Z - cp.Z); var t = v.X * d.X + v.Y * d.Y + v.Z * d.Z; if (t <= 0) continue;
            var px = v.X - d.X * t; var py = v.Y - d.Y * t; var pz = v.Z - d.Z * t; var dist = (float)Math.Sqrt(px * px + py * py + pz * pz);
            var rad = Math.Max(0.6f, Math.Max(o.TopY * o.Sy, Math.Max(o.Sx, o.Sz)) * o.Scale * 0.6f);
            if (dist <= rad && t < bestT) { best = o; bestT = t; }
        }
        return best;
    }
    internal static CustomInstance? Sel;
    /// <summary>The winch (made from a model) whose rope point is being edited: a small marker shows it in the game.</summary>
    internal static CustomInstance? RopeMarkFor; internal static bool EditShown;
    /// <summary>Puts the rope point of a winch where the camera looks, at the depth of the object's middle (the sliders fine-tune it).</summary>
    internal static bool SetRopeFromView(CustomInstance o)
    {
        if (!CameraPose(out var cp, out var cq)) return false;
        var fw = Rotate(cq, new Vector3(0, 0, 1));
        var mid = new Vector3(o.Pos.X, o.Pos.Y + o.TopY * o.Scale * o.Sy * 0.5f, o.Pos.Z);
        var t = (mid.X - cp.X) * fw.X + (mid.Y - cp.Y) * fw.Y + (mid.Z - cp.Z) * fw.Z; if (t < 0.5f) return false;
        var p = new Vector3(cp.X + fw.X * t, cp.Y + fw.Y * t, cp.Z + fw.Z * t);
        var l = Rotate(Conj(RotOf(o)), new Vector3(p.X - o.Pos.X, p.Y - o.Pos.Y, p.Z - o.Pos.Z)); var sc = Math.Max(o.Scale, 1e-4f);
        o.RopeAt = new Vector3(l.X / (sc * o.Sx), l.Y / (sc * o.Sy), l.Z / (sc * o.Sz)); Log($"{o.Label}: rope point set to {o.RopeAt.X:0.00},{o.RopeAt.Y:0.00},{o.RopeAt.Z:0.00}"); return true;
    }
    /// <summary>The object waiting to be attached: the next object clicked in the game (it glows when aimed at) becomes its parent.</summary>
    internal static CustomInstance? AttachFor; internal static bool AttachChildren;
    internal static List<CustomInstance> ChildrenOf(CustomInstance p) => Placed.Where(c => c.ParentId == p.Id).ToList();
    /// <summary>Several objects to attach TO this one: Cross / click attaches the aimed object, Triangle detaches it, Circle leaves.</summary>
    internal static void StartChildPick(CustomInstance o)
    {
        stash = null; Cancel(); resyncPad = true; AttachFor = o; AttachChildren = true; Sel = null; Carrying = null; Active = true; EditNow = false; carryStart = Unity.Time; carryT = Unity.Time;
        Toast.Show("Attach objects to " + o.Label + ": aim at one (it glows)\nCross / left click = attach it (as many as you want)   Triangle = detach it   Circle = done", 8f);
    }
    internal static void StartAttachPick(CustomInstance o)
    {
        stash = null; Cancel(); resyncPad = true; AttachFor = o; AttachChildren = false; Sel = null; Carrying = null; Active = true; EditNow = false; carryStart = Unity.Time; carryT = Unity.Time;
        Toast.Show("Attach " + o.Label + ": move around and click the object it should be attached to (it glows).\nA / Cross or left click = attach, Circle = cancel", 8f);
    }
    static bool online; static long onlineAt;
    /// <summary>Other players are in the session (their name plates exist): custom objects crash the game online, so they are blocked. Looked up every 3 s.</summary>
    internal static bool Online
    {
        get
        {
            var now = Environment.TickCount64; if (now < onlineAt) return online; onlineAt = now + 3000;
            try
            {
                var finder = Unity.Class("UnityEngine.Object").Method("FindObjectsByType", "System.Type", "UnityEngine.FindObjectsInactive", "UnityEngine.FindObjectsSortMode");
                int inc = 1, srt = 0; var found = false;
                foreach (var t in Il2Cpp.ArrayObjects(finder.Invoke(0, Unity.Class("TMPro.TMP_Text").SystemType, (nint)(&inc), (nint)(&srt))))
                {
                    var tr = Unity.Transform(t); nint clone = 0, below = tr;
                    while (tr != 0 && !Unity.IsNull(tr)) { if (Unity.Name(tr).EndsWith("(Clone)", StringComparison.Ordinal)) clone = tr; var par = Unity.Call(tr, "get_parent"); if (par != 0 && !Unity.IsNull(par)) below = tr; tr = par; }
                    var root = clone != 0 ? clone : below;
                    if (Unity.Name(root).StartsWith("Nameplate", StringComparison.Ordinal)) { found = true; if (!online) Log("multiplayer: name plate '" + Il2Cpp.ReadString(Unity.Call(t, "get_text")) + "' (" + Unity.Name(root) + ")"); break; }
                }
                if (found != online) Log(found ? "multiplayer: other players found, custom objects blocked" : "multiplayer: alone, custom objects allowed");
                online = found;
            }
            catch (Exception e) { Log("online check: " + e.Message); }
            return online;
        }
    }
    /// <summary>The object in hand: it follows where the camera looks until it is put down (like the game's own objects).</summary>
    /// <summary>The placer is on (like the game's Object Placer): free camera, player frozen, until Square (Done).</summary>
    internal static bool Active; internal static bool EditNow; internal static bool PickerMode;
    /// <summary>Swaps the object in hand for another one, keeping its turn and size (the hand is the live preview).</summary>
    internal static void SwapInHand(string cat, string name)
    {
        var c = Carrying; float yaw = 0, pitch = 0, roll = 0, scale = 1, lift = carryLift; if (c != null) { yaw = c.Yaw; pitch = c.Pitch; roll = c.Roll; scale = c.Scale; }
        PickUp(cat, name);
        if (Carrying != null) { if (c != null) { Carrying.Yaw = yaw; Carrying.Pitch = pitch; Carrying.Roll = roll; Carrying.Scale = name == Winch.Name ? 0.5f : scale; carryLift = lift; } carryStart = Unity.Time - 1f; }
    }
    static (string Cat, string Name, float Yaw, float Pitch, float Roll, float Scale, float Lift)? stash;
    /// <summary>The object in hand is put aside (while another one is edited) ...</summary>
    internal static void StashHand()
    {
        var c = Carrying; if (c == null) return;
        stash = (c.Category, c.Name, c.Yaw, c.Pitch, c.Roll, c.Scale, carryLift); Cancel();
    }
    /// <summary>... and comes back with the same turn and size.</summary>
    internal static void RestoreHand()
    {
        resyncPad = true;
        if (stash is not { } s) return; stash = null;
        PickUp(s.Cat, s.Name);
        if (Carrying != null) { Carrying.Yaw = s.Yaw; Carrying.Pitch = s.Pitch; Carrying.Roll = s.Roll; Carrying.Scale = s.Scale; carryLift = s.Lift; carryStart = Unity.Time - 1f; }
    }
    internal static void Done() { stash = null; Cancel(); Active = false; PickerMode = false; fcOn = false; EditNow = false; }
    internal static CustomInstance? Carrying; static float carryLift, carryStart; static float carryT;
    internal static void PickUp(string cat, string name)
    {
        if (Carrying != null) Cancel();
        carryLift = 0; Carrying = Place(cat, name); carryStart = Unity.Time; carryT = Unity.Time; if (Carrying != null) Active = true;
    }
    static bool movingCopy; static CustomInstance? moving; static (Vector3 Pos, float Yaw, float Pitch, float Roll) moveOrig;
    /// <summary>Picks a placed object up again to move it: its light (and every setting) goes with it, at the same place on the object.</summary>
    internal static void MoveSel(CustomInstance o, bool isCopy = false)
    {
        movingCopy = isCopy;
        if (!Placed.Contains(o)) return;
        stash = null; Cancel();
        resyncPad = true; moving = o; moveOrig = (o.Pos, o.Yaw, o.Pitch, o.Roll);
        Carrying = o; carryLift = 0; carryStart = Unity.Time; carryT = Unity.Time; Active = true; Sel = null;
    }
    internal static void Cancel()
    {
        if (Carrying == null) return;
        if (Carrying == moving && movingCopy) { var cp = Carrying; moving = null; movingCopy = false; Carrying = null; Remove(cp); return; }
        if (Carrying == moving) { var o = Carrying; o.Pos = moveOrig.Pos; o.Yaw = moveOrig.Yaw; o.Pitch = moveOrig.Pitch; o.Roll = moveOrig.Roll; Update(o); moving = null; Carrying = null; return; }
        Remove(Carrying); Carrying = null;
    }
    static PadButton carryPrev;
    /// <summary>The game-like band at the top of the screen while an object is in hand (null in hand = hidden).</summary>
    internal static void BannerTick()
    {
        var c = Carrying;
        if (c == null) { PlacerBanner.Hide(); return; }
        var n = Placed.Count(o => o != c && o.Name == c.Name);
        try { PlacerBanner.Show($"Dropping {c.Name}   ({n} dropped)", $"Yaw {c.Yaw:0}°    Pitch {c.Pitch:0}°    Roll {c.Roll:0}°    Height {carryLift:0.00} m    Scale {c.Scale:0.00}x"); } catch (Exception e) { Log("banner: " + e.Message); }
    }
    internal static void BannerHide() => PlacerBanner.Hide();
    /// <summary>
    /// Every frame while something is in hand, with the placer's own controls: it sits where the camera aims; Cross places it (and the same object stays in hand);
    /// hold L2 + left stick = yaw (left / right) and height (up / down); D-pad = pitch (up / down) and roll (left / right); hold L2 + D-pad up / down = scale; Square = done.
    /// Without an object in hand: R2 edits the aimed one, Circle deletes it.
    /// </summary>
    static float carryStamp = -1; static bool carryRet;
    internal static bool CarryTick()
    {
        Pump();
        if (Unity.Time == carryStamp) return carryRet;
        carryStamp = Unity.Time; return carryRet = CarryTick0();
    }
    static bool resyncPad;
    static bool CarryTick0()
    {
        PadButton btn = 0; float lt = 0, rt = 0, lx = 0, ly = 0, rx = 0, ry = 0;
        for (var slot = 0; slot < 4; slot++) { var pd = Gamepad.Read(slot); if (!pd.Connected) continue; var d = pd.WithDeadzone(0.2f); btn |= pd.Buttons; lt = Math.Max(lt, pd.LeftTrigger); rt = Math.Max(rt, pd.RightTrigger); if (Math.Abs(d.LeftX) > Math.Abs(lx)) lx = d.LeftX; if (Math.Abs(d.LeftY) > Math.Abs(ly)) ly = d.LeftY; if (Math.Abs(d.RightX) > Math.Abs(rx)) rx = d.RightX; if (Math.Abs(d.RightY) > Math.Abs(ry)) ry = d.RightY; }
        if (resyncPad) { carryPrev = btn; resyncPad = false; }   // buttons pressed in the edit / layouts window do not count here (Circle = back must not delete the object)
        var edges = btn & ~carryPrev; carryPrev = btn;
        var now = Unity.Time; var dt = Math.Clamp(now - carryT, 0f, 0.1f); carryT = now;
        var c = Carrying;
        if (!Active) { fcOn = false; try { ObjectCollision.Highlight(null); } catch { } return false; }
        if (Online) { Done(); Log("custom objects closed: other players joined"); return false; }
        try { ObjectCollision.Highlight(PickerMode && Carrying != null ? Carrying : !EditNow ? Aimed() : null); } catch { }   // browsing the list: the object shown in hand glows   // the object that can be selected glows
        if (AttachFor is { } af)
        {   // picking the object to attach to: it glows when aimed at, A / Cross or a click attaches
            var aim = Aimed(); var click = (edges & PadButton.A) != 0 || (Input.IsDown(Key.MouseLeft) && !carryMouse);
            carryMouse = Input.IsDown(Key.MouseLeft);
            if (!Placed.Contains(af)) { AttachFor = null; AttachChildren = false; Done(); return false; }
            if (AttachChildren)
            {
                if (now - carryStart > 0.4f && aim != null && aim != af && click && ParentOf(aim) != af && Attach(aim, af)) Toast.Show(aim.Label + " attached to " + af.Label, 2f, good: true);
                else if (now - carryStart > 0.4f && aim != null && (edges & PadButton.Y) != 0 && ParentOf(aim) == af) { Detach(aim); Toast.Show(aim.Label + " detached", 2f, good: true); }
                if (now - carryStart > 0.4f && (edges & PadButton.B) != 0) { AttachFor = null; AttachChildren = false; Sel = af; EditNow = true; return true; }
                FreeMove(lt > 0.5f, lx, ly, rx, ry, btn, dt); return true;
            }
            if (now - carryStart > 0.4f && aim != null && aim != af && click && Attach(af, aim)) { AttachFor = null; Sel = af; EditNow = true; return true; }
            if (now - carryStart > 0.4f && (edges & PadButton.B) != 0) { AttachFor = null; Sel = af; EditNow = true; return true; }
            FreeMove(lt > 0.5f, lx, ly, rx, ry, btn, dt); return true;
        }
        // the game's placer: R2 edits the aimed object, Circle deletes it, Square = Done
        if (!(rt > 0.6f)) rtHeld = false;
        if (rt > 0.6f && !rtHeld && Aimed() is { } ea) { rtHeld = true; Sel = ea; EditNow = true; }
        else if (rt > 0.6f && !rtHeld && Carrying is { } hand && Placed.Contains(hand) && now - carryStart > 0.4f)
        {   // R2 while an object is in hand (moving it or placing a new one): it is put down where it is and its edit window opens, as when it is aimed at
            rtHeld = true; var h2 = hand; if (moving == h2) moving = null; Carrying = null; Sel = h2; EditNow = true; Log($"edit window opened from the hand: {h2.Label}");
            return true;
        }
        if (moving != null && Carrying == moving)
        {   // moving a placed object: Circle cancels (it goes back where it was), Square does nothing
            if ((edges & PadButton.B) != 0 && now - carryStart > 0.3f) { var cat0 = Carrying.Category; var nm0 = Carrying.Name; Cancel(); PickUp(cat0, nm0); Log("move cancelled"); return true; }
        }
        else if ((edges & PadButton.B) != 0 && Aimed() is { } da) { Remove(da); Log("deleted " + da.Label); }
        if ((edges & PadButton.X) != 0 && now - carryStart > 0.4f && (moving == null || Carrying != moving)) { Done(); Log("placer: done"); return false; }
        if (c == null) { FreeMove(lt > 0.5f, lx, ly, rx, ry, btn, dt); return true; }
        if (!Placed.Contains(c)) { Carrying = null; return false; }
        FreeMove(lt > 0.5f, lx, ly, rx, ry, btn, dt);
        if (CameraPose(out var cp, out var cq)) { var fw = Rotate(cq, new Vector3(0, 0, 1)); if (RayHit(cp, fw, 40f) is { } h) c.Pos = h; else if (Ground(new Vector3(cp.X + fw.X * 12f, cp.Y + 30f, cp.Z + fw.Z * 12f)) is { } g12) c.Pos = g12; }
        var l2 = lt > 0.5f;
        if (l2) { c.Yaw = ((c.Yaw + lx * 45f * dt) % 360f + 360f) % 360f; carryLift = Math.Clamp(carryLift + ly * 0.6f * dt, -50f, 50f); }
        var up = (btn & PadButton.DpadUp) != 0; var dn = (btn & PadButton.DpadDown) != 0; var lf = (btn & PadButton.DpadLeft) != 0; var rg = (btn & PadButton.DpadRight) != 0;
        if (PickerMode) { up = dn = lf = rg = false; }   // the D-pad chooses the object then
        if (l2) { if (up) c.Scale = Math.Clamp(c.Scale * (1f + 0.3f * dt), 0.02f, 50f); if (dn) c.Scale = Math.Clamp(c.Scale * (1f - 0.3f * dt), 0.02f, 50f); }
        else
        {
            if (up) c.Pitch = Math.Clamp(c.Pitch + 22f * dt, -180f, 180f); if (dn) c.Pitch = Math.Clamp(c.Pitch - 22f * dt, -180f, 180f);
            if (rg) c.Roll = Math.Clamp(c.Roll + 22f * dt, -180f, 180f); if (lf) c.Roll = Math.Clamp(c.Roll - 22f * dt, -180f, 180f);
        }
        c.Pos = new Vector3(c.Pos.X, c.Pos.Y + carryLift, c.Pos.Z);
        Update(c);
        var grace = now - carryStart < 0.4f;
        if (!grace && !PickerMode && ((edges & PadButton.A) != 0 || (Input.IsDown(Key.MouseLeft) && !carryMouse)))
        {   // placed: the same object stays in hand, with the same turn and size
            if (c == moving) moving = null;
            var cat = c.Category; var name = c.Name; var yaw = c.Yaw; var pitch = c.Pitch; var roll = c.Roll; var scale = c.Scale; var lift = carryLift;
            Sel = c; Carrying = null; Log($"placed {c.Label}");
            PickUp(cat, name); if (Carrying != null) { Carrying.Yaw = yaw; Carrying.Pitch = pitch; Carrying.Roll = roll; Carrying.Scale = scale; carryLift = lift; carryStart = now - 1f; }
        }
        else if (!grace && Input.IsDown(Key.MouseRight)) Done();
        carryMouse = Input.IsDown(Key.MouseLeft);
        return true;
    }
    static bool carryMouse, rtHeld;
    // ---- the free camera used while an object is in hand (the player does not move, the camera flies)
    static bool fcOn; static Vector3 fcPos; static float fcYaw, fcPitch;
    static void FreeMove(bool l2, float lx, float ly, float rx, float ry, PadButton btn, float dt)
    {
        if (!fcOn)
        {
            if (!CameraPose(out fcPos, out var q)) return;
            var f = Rotate(q, new Vector3(0, 0, 1));
            fcYaw = (float)Math.Atan2(f.X, f.Z) * 180f / (float)Math.PI; fcPitch = -(float)Math.Asin(Math.Clamp(f.Y, -1f, 1f)) * 180f / (float)Math.PI;
            fcOn = true;
        }
        fcYaw = (fcYaw + rx * 70f * dt) % 360f; fcPitch = Math.Clamp(fcPitch - ry * 55f * dt, -85f, 85f);
        if (l2) return;   // L2 + left stick turn the object (the game's own placer does the same)
        var yr = fcYaw * (float)Math.PI / 180f; var pr = fcPitch * (float)Math.PI / 180f;
        var fw = new Vector3((float)(Math.Sin(yr) * Math.Cos(pr)), -(float)Math.Sin(pr), (float)(Math.Cos(yr) * Math.Cos(pr)));
        var rg = new Vector3((float)Math.Cos(yr), 0, -(float)Math.Sin(yr));
        var up = ((btn & PadButton.RightShoulder) != 0 ? 1f : 0f) - ((btn & PadButton.LeftShoulder) != 0 ? 1f : 0f);
        var speed = (btn & PadButton.LeftStick) != 0 ? 60f : 20f;   // hold L3 (press the left stick): faster
        fcPos = new Vector3(fcPos.X + (fw.X * ly + rg.X * lx) * speed * dt, fcPos.Y + (fw.Y * ly + up * 0.7f) * speed * dt, fcPos.Z + (fw.Z * ly + rg.Z * lx) * speed * dt);
    }
    /// <summary>After the game moved its camera: the free camera takes the pose.</summary>
    static nint fcCam;
    /// <summary>The camera the game's follow camera drives (the same one the replay camera uses), else the main camera.</summary>
    static nint ResolveCam(nint follow)
    {
        if (fcCam != 0 && !Unity.IsNull(fcCam)) return fcCam;
        fcCam = 0;
        var k = Unity.Class("UnityEngine.Camera");
        if (follow != 0 && !Unity.IsNull(follow))
        {
            var f = Unity.GetComponent(follow, k);
            if (f == 0) { var c = Unity.GetComponentsInChildren(follow, k, true); if (c.Length > 0) f = c[0]; }
            if (f != 0) { fcCam = Pin.Scene(f); return f; }
        }
        var main = Unity.CallStatic(k, "get_main"); if (main != 0 && !Unity.IsNull(main)) fcCam = Pin.Scene(main);
        return fcCam;
    }
    internal static void FreeFrame(nint follow)
    {
        if (!fcOn) { fcCam = 0; return; }
        try
        {
            var cam = ResolveCam(follow); if (cam == 0 || Unity.IsNull(cam)) return;
            var tr = Unity.Transform(cam);
            var p = fcPos; var r = Euler(fcPitch, fcYaw, 0f);
            Unity.Call(tr, "set_position", (nint)(&p)); Unity.Call(tr, "set_rotation", (nint)(&r));
        }
        catch { }
    }
    internal static void Step(int d) { if (Placed.Count == 0) { Sel = null; return; } var i = Sel == null ? -1 : Placed.IndexOf(Sel); Sel = Placed[((i + d) % Placed.Count + Placed.Count) % Placed.Count]; }
    internal static void ApplyPreset(CustomInstance o, int idx)
    {
        var p = global::TimelineFx.TimelineFxMod.LampPresets[Math.Clamp(idx, 0, global::TimelineFx.TimelineFxMod.LampPresets.Length - 1)];
        o.LightType = p.Type; o.I = p.I; o.R = p.R; o.B = p.B; o.S = p.S; o.Cr = p.Cr; o.Cg = p.Cg; o.Cb = p.Cb; Update(o);
    }
    /// <summary>"collision": "object" | "rail" | "box" | true (= object) in the object's .json: the type it starts with when placed (0 none, 1 object, 2 rail, 3 box).</summary>
    static int ParseCollision(JsonNode? n)
    {
        try
        {
            if (n == null) return 0;
            if (n is JsonValue v && v.TryGetValue<bool>(out var b)) return b ? 1 : 0;
            var t = n.GetValue<string>().Trim().ToLowerInvariant();
            return t switch { "rail" => 2, "box" => 3, "object" or "mesh" or "true" or "yes" or "on" => 1, _ => 0 };
        }
        catch { return 0; }
    }
    static readonly Dictionary<string, string> savedCol = new();
    /// <summary>Writes the collision of an object (its type and boxes) into "<Name>.collision.json" next to the model and its textures, so every object placed later (and after a restart) starts with it.</summary>
    internal static void SaveCollision(CustomInstance i)
    {
        try
        {
            if (i.WinchBuiltin || !Index().TryGetValue(i.Name, out var objPath)) return;
            var dir = System.IO.Path.GetDirectoryName(objPath)!; var stem = System.IO.Path.GetFileNameWithoutExtension(objPath);
            var path = System.IO.Path.Combine(dir, stem + ".collision.json");
            var typeName = i.ColType switch { 1 => "object", 2 => "rail", 3 => "box", _ => "none" };
            if (i.ColType == 0 && !File.Exists(path)) return;
            var boxes = new JsonArray(i.ColBoxes.Select(b => (JsonNode?)new JsonArray(b.Select(f => (JsonNode?)JsonValue.Create((float)Math.Round(f, 4))).ToArray())).ToArray());
            var text = new JsonObject { ["type"] = typeName, ["boxes"] = boxes }.ToJsonString(global::HankModPack.PackFiles.Json);
            if (savedCol.TryGetValue(i.Name, out var old) && old == text) return;
            File.WriteAllText(path, text); savedCol[i.Name] = text;
            if (cache.TryGetValue(i.Name, out var l)) { l.Collision = i.ColType; l.ColBoxes = i.ColBoxes.Select(b => (float[])b.Clone()).ToList(); }
            Log($"collision saved: {System.IO.Path.GetFileName(path)} ({typeName}, {i.ColBoxes.Count} box(es))");
        }
        catch (Exception e) { Log("collision save: " + e.Message); }
    }
    static List<float[]> ReadBoxes(JsonNode? n)
    {
        var r = new List<float[]>();
        try { if (n is JsonArray a) foreach (var b in a.OfType<JsonArray>()) { var f = b.Select(x => (float)x!.GetValue<double>()).ToArray(); if (f.Length == 6 || f.Length == 9 || f.Length == 10) r.Add(f); } } catch { }
        return r;
    }
    internal static nint MeshOf(CustomInstance i) { try { return Load(i.Category, i.Name)?.Mesh ?? 0; } catch { return 0; } }
    internal static CustomInstance? Place(string cat, string name)
    {
        var light = name == LightOnly; var winch = name == Winch.Name; var drone = name == DroneName;
        var l = light || winch || drone ? null : Load(cat, name); if (l == null && !light && !winch && !drone) return null;
        if (!CameraPose(out var cp, out var cq)) { Log("no camera found"); return null; }
        var fw = Rotate(cq, new Vector3(0, 0, 1));
        var flat = new Vector3(fw.X, 0, fw.Z); var len = (float)Math.Sqrt(flat.X * flat.X + flat.Z * flat.Z); if (len < 0.01f) flat = new Vector3(0, 0, 1); else flat = new Vector3(flat.X / len, 0, flat.Z / len);
        var spot = new Vector3(cp.X + flat.X * 4f, cp.Y, cp.Z + flat.Z * 4f);
        var g = RayHit(cp, fw, 300f) ?? Ground(new Vector3(spot.X, spot.Y + 30f, spot.Z)); if (g is { } gp) spot = gp; 
        var inst = new CustomInstance { Id = ++nextId, Category = cat, Name = name, Pos = spot, Yaw = (float)Math.Atan2(-flat.X, -flat.Z) * 180f / (float)Math.PI + 180f };
        if (name == CamName) { inst.Ly = 0f; inst.Lz = 0.25f; inst.LPitch = 0f; }   // its light (added in the object window) sits at the lens, looking where the camera looks
        if (light) { inst.HasLight = true; inst.Ly = 0f; inst.LPitch = 90f; inst.Pos = new Vector3(spot.X, spot.Y + 2.5f, spot.Z); }
        else if (drone) { inst.Pos = new Vector3(spot.X, spot.Y + 1.5f, spot.Z); }   // the drone hovers a little above the ground
        else if (winch) { inst.W = new WinchState(); inst.Scale = 0.5f; }   // the winch comes in at half size
        else { if (string.Equals(cat, WinchFolder, StringComparison.OrdinalIgnoreCase)) { inst.W = new WinchState(); inst.RopeAt = new Vector3(0, l!.TopY, 0); } inst.TopY = l!.TopY; inst.ColType = l.Collision; if (l.ColBoxes != null) inst.ColBoxes = l.ColBoxes.Select(b => (float[])b.Clone()).ToList(); }
        if (l?.Light != null)
        {
            var j = l.Light; inst.HasLight = true;
            float G(string k, float d) { try { return j[k] is JsonNode n ? (float)n.GetValue<double>() : d; } catch { return d; } }
            inst.Lx = G("x", 0); inst.Ly = G("y", 0.5f); inst.Lz = G("z", 0); inst.LPitch = G("pitch", 0); inst.I = G("intensity", 4); inst.R = G("range", 60); inst.B = G("beam", 100);
            inst.LightType = (j["type"]?.GetValue<string>() ?? "Spot").StartsWith("P", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
            if (j["color"]?.GetValue<string>() is { Length: 7 } hex) { try { var n = Convert.ToInt32(hex.TrimStart('#'), 16); inst.Cr = ((n >> 16) & 255) / 255f; inst.Cg = ((n >> 8) & 255) / 255f; inst.Cb = (n & 255) / 255f; } catch { } }
            if (j["on"] is JsonNode on) { try { inst.LightOn = on.GetValue<bool>(); } catch { } }
        }
        Build(inst, l); Placed.Add(inst); Sel = inst; Update(inst);
        Log($"placed {inst.Label} at {spot.X:F1},{spot.Y:F1},{spot.Z:F1}");
        return inst;
    }

    static void Build(CustomInstance inst, Loaded? l)
    {
        if (l == null) { inst.Root = OwnedGameObject.Create("Hank.CustomObject " + inst.Id); if (inst.Name == DroneName && (inst.DroneId == 0 || !global::TimelineFx.TimelineFxMod.DroneObjExists(inst.DroneId))) inst.DroneId = global::TimelineFx.TimelineFxMod.DroneObjCreate(inst.Pos, inst.UseRot ? inst.Rot : Mul(Euler(0, inst.Yaw, 0), Euler(inst.Pitch, 0, inst.Roll))); if (inst.Name == Winch.Name) { try { Winch.BuildModel(inst); } catch (Exception e) { Log("winch model: " + e.Message); } } return; }
        inst.Root = OwnedGameObject.Create("Hank.CustomObject " + inst.Id);
        var mf = inst.Root.AddComponent("UnityEngine.MeshFilter"); Unity.Call(mf, "set_sharedMesh", l.Mesh);
        var rend = inst.Root.AddComponent("UnityEngine.MeshRenderer");
        ApplyMaterial(inst, l, rend);
        if (inst.Name == CamName) BuildHead(inst, l);
    }

    static readonly Vector3 CamPivot = new(-0.019f, 1.50f, 0.20f);   // where the camera turns on the tripod (the head model is made around this point)
    static void BuildHead(CustomInstance inst, Loaded l)
    {
        try
        {
            var hl = Load("", CamHeadName); if (hl == null) { Log("camera: the head model was not found"); return; }
            inst.Head = OwnedGameObject.Create("Hank.CamHead " + inst.Id); inst.HeadTr = Pin.Scene(inst.Head.Transform);
            var mf = inst.Head.AddComponent("UnityEngine.MeshFilter"); Unity.Call(mf, "set_sharedMesh", hl.Mesh);
            var rend = inst.Head.AddComponent("UnityEngine.MeshRenderer"); ApplyMaterial(inst, l, rend);
            var no = (byte)0; Unity.Call(inst.HeadTr, "SetParent", inst.Root!.Transform, (nint)(&no));
            var lp = CamPivot; var id = new Quaternion(0, 0, 0, 1); var one = new Vector3(1, 1, 1);
            Unity.Call(inst.HeadTr, "set_localPosition", (nint)(&lp)); Unity.Call(inst.HeadTr, "set_localRotation", (nint)(&id)); Unity.Call(inst.HeadTr, "set_localScale", (nint)(&one));
        }
        catch (Exception e) { Log("camera head: " + e.Message); }
    }

    /// <summary>The light of a camera object: placed on the camera head (it turns with it); the Light height / forward / sideways rows are in the head\'s own frame.</summary>
    static bool CamLightPose(CustomInstance i, out Vector3 lp, out Quaternion lr)
    {
        lp = default; lr = new Quaternion(0, 0, 0, 1);
        if (i.Name != CamName || i.HeadTr == 0 || Unity.IsNull(i.HeadTr)) return false;
        var hq = Unity.Call<Quaternion>(i.HeadTr, "get_rotation"); var hp = Unity.Position(i.HeadTr);
        var o = Rotate(hq, new Vector3(i.Lx * i.Scale, i.Ly * i.Scale, i.Lz * i.Scale));
        lp = new Vector3(hp.X + o.X, hp.Y + o.Y, hp.Z + o.Z); lr = Mul(hq, Mul(Euler(0, i.LYaw, 0), Euler(i.LPitch, 0, 0)));
        return true;
    }
    static long camTk;
    /// <summary>Every frame: the camera head turns towards the rider (when it follows him) or with the stick / arrow keys while the replay is filmed from it.</summary>
    static float camPanAt = -99f, aimT = -1f;
    /// <summary>Turns the head of a camera towards the rider, smoothly (dt in seconds; 0 = at once).</summary>
    static void AimHead(CustomInstance i, Quaternion rot, float dt, bool manual)
    {
        if (manual || !i.CamTrack || (PhotoCam.Viewing && Unity.Time - camPanAt <= 1.2f) || !Winch.HipsPos(out var rp)) return;
        var hp = Unity.Position(i.HeadTr);
        var dl = Rotate(new Quaternion(-rot.X, -rot.Y, -rot.Z, rot.W), new Vector3(rp.X - hp.X, rp.Y + 0.4f - hp.Y, rp.Z - hp.Z));
        var h = (float)Math.Sqrt(dl.X * dl.X + dl.Z * dl.Z);
        if (h <= 0.01f && Math.Abs(dl.Y) <= 0.01f) return;
        var ty = (float)(Math.Atan2(dl.X, dl.Z) * 180 / Math.PI); var tp = -(float)(Math.Atan2(dl.Y, h) * 180 / Math.PI);
        var k = dt <= 0f ? 1f : 1f - (float)Math.Exp(-PhotoCam.TrackSpeed * dt);
        var dy = ((ty - i.HeadYaw) % 360f + 540f) % 360f - 180f;
        i.HeadYaw += dy * k; i.HeadPitch += (Math.Clamp(tp, -70f, 70f) - i.HeadPitch) * k;
    }
    /// <summary>Called by the replay camera right before it films from the camera: the head follows the rider with the game's own time (an exported video renders at its own pace, the real clock would make the movement jerky).</summary>
    internal static void PhotoAimNow()
    {
        if (PhotoCam.Current is not { } i || i.HeadTr == 0 || Unity.IsNull(i.HeadTr)) return;
        var t = Unity.Time; var dt = aimT < 0 ? 0f : Math.Clamp(t - aimT, 0f, 0.1f); aimT = t;
        var rot = i.UseRot ? i.Rot : Mul(Euler(0, i.Yaw, 0), Euler(i.Pitch, 0, i.Roll));
        AimHead(i, rot, dt, false);
        var q = Euler(i.HeadPitch, i.HeadYaw, 0); Unity.Call(i.HeadTr, "set_localRotation", (nint)(&q));
    }
    static void CamTick()
    {
        var nowT = System.Diagnostics.Stopwatch.GetTimestamp(); var dt = camTk == 0 ? 0.016f : Math.Clamp((nowT - camTk) / (float)System.Diagnostics.Stopwatch.Frequency, 0.001f, 0.1f); camTk = nowT;
        PhotoCam.Tick(dt);
        foreach (var i in Placed)
        {
            if (i.Name != CamName || i.HeadTr == 0 || Unity.IsNull(i.HeadTr)) continue;
            var rot = i.UseRot ? i.Rot : Mul(Euler(0, i.Yaw, 0), Euler(i.Pitch, 0, i.Roll));
            var manual = false;
            if (PhotoCam.Viewing && ReferenceEquals(i, PhotoCam.Current))
            {
                float rx = 0, ry = 0;
                for (var slot = 0; slot < 4; slot++) { var pd = Gamepad.Read(slot); if (!pd.Connected) continue; var d = pd.WithDeadzone(0.2f); rx += d.RightX; ry += d.RightY; }
                if (Input.GameFocused) { if (Input.IsDown(Key.Left)) rx -= 1; if (Input.IsDown(Key.Right)) rx += 1; if (Input.IsDown(Key.Up)) ry += 1; if (Input.IsDown(Key.Down)) ry -= 1; }
                rx = Math.Clamp(rx, -1, 1); ry = Math.Clamp(ry, -1, 1);
                if (Math.Abs(rx) > 0.05f || Math.Abs(ry) > 0.05f)
                {
                    manual = true; camPanAt = Unity.Time;   // the stick turns the camera; with "follows the rider" on, the following resumes a moment after
                    i.HeadYaw += rx * PhotoCam.PanSpeed * dt; i.HeadPitch = Math.Clamp(i.HeadPitch - ry * PhotoCam.PanSpeed * 0.7f * dt, -70f, 70f);
                }
            }
            var filmed = PhotoCam.Viewing && ReferenceEquals(i, PhotoCam.Current);
            if (!filmed) AimHead(i, rot, dt, manual);   // the camera that is filmed from is aimed by PhotoAimNow, just before the picture is taken
            var q = Euler(i.HeadPitch, i.HeadYaw, 0); Unity.Call(i.HeadTr, "set_localRotation", (nint)(&q));
            if (i.HasLight && i.LightGo != null && !Unity.IsNull(i.LightGo.Target) && CamLightPose(i, out var lp2, out var lr2))
            {
                Unity.Call(i.LightGo.Transform, "set_position", (nint)(&lp2)); Unity.Call(i.LightGo.Transform, "set_rotation", (nint)(&lr2));
                if (i.ShapeGo != null && !Unity.IsNull(i.ShapeGo.Target)) { Unity.Call(i.ShapeGo.Transform, "set_position", (nint)(&lp2)); Unity.Call(i.ShapeGo.Transform, "set_rotation", (nint)(&lr2)); }
            }
        }
    }

    /// <summary>Where the replay is filmed from: the lens of the selected camera, looking where its head looks.</summary>
    internal static bool PhotoPose(out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = new Quaternion(0, 0, 0, 1);
        if (PhotoCam.Current is not { } c || c.HeadTr == 0 || Unity.IsNull(c.HeadTr)) return false;
        var q = Unity.Call<Quaternion>(c.HeadTr, "get_rotation"); var p = Unity.Position(c.HeadTr);
        pos = new Vector3(p.X, p.Y, p.Z); var f = Rotate(q, new Vector3(0, 0, 0.18f * c.Scale)); pos = new Vector3(p.X + f.X, p.Y + f.Y, p.Z + f.Z); rot = q; return true;
    }

    /// <summary>The material of an instance: the model's own (lit with its maps, or flat), with the colour texture hue-shifted when the object asks for it.</summary>
    static void ApplyMaterial(CustomInstance inst, Loaded l, nint rend)
    {
        var tex = 0; nint ht = 0;
        try { if (Math.Abs(inst.Hue) > 0.5f) ht = HueTex(l, inst.Hue); } catch (Exception e) { Log("hue: " + e.Message); }
        inst.HueApplied = inst.Hue; _ = tex;
        if (HasMaps(l)) { try { var lit = LitMaterial(l, false, ht); if (lit != 0) { Unity.Call(rend, "set_sharedMaterial", lit); return; } } catch (Exception e) { Log("lit material: " + e.Message); } }
        var find = Unity.Class("UnityEngine.Shader").Method("Find", 1);
        var sh = find.Invoke(0, Il2Cpp.String("Sprites/Default"));
        if (sh != 0 && !Unity.IsNull(sh))
        {
            var mk = Unity.Class("UnityEngine.Material"); var m = mk.New(); mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
            var bt = ht != 0 ? ht : l.Tex; if (bt != 0) Unity.Call(m, "set_mainTexture", bt);
            Unity.Call(rend, "set_sharedMaterial", m);
        }
    }

    static readonly Dictionary<string, nint> hueTex = new();
    /// <summary>The colour texture of a model turned around the colour wheel by <paramref name="deg"/> (made once per 5 degrees, kept).</summary>
    static nint HueTex(Loaded l, float deg)
    {
        if (l.ColBytes == null) return 0;
        var step = (int)(Math.Round(((deg % 360f) + 360f) % 360f / 5f) * 5) % 360; if (step == 0) return 0;
        var key = l.Key + "|" + step;
        if (hueTex.TryGetValue(key, out var t) && t != 0 && !Unity.IsNull(t)) return t;
        l.ColPx ??= Pixels(l.ColBytes);
        var (w, h, px) = l.ColPx.Value; if (px == null || w <= 0) return 0;
        var a = step * Math.PI / 180.0; float c = (float)Math.Cos(a), sn = (float)Math.Sin(a);
        float m00 = .213f + c * .787f - sn * .213f, m01 = .715f - c * .715f - sn * .715f, m02 = .072f - c * .072f + sn * .928f;
        float m10 = .213f - c * .213f + sn * .143f, m11 = .715f + c * .285f + sn * .140f, m12 = .072f - c * .072f - sn * .283f;
        float m20 = .213f - c * .213f - sn * .787f, m21 = .715f - c * .715f + sn * .715f, m22 = .072f + c * .928f + sn * .072f;
        var o = new byte[px.Length];
        for (var i = 0; i < px.Length; i += 4)
        {
            float r = px[i], g = px[i + 1], b = px[i + 2];
            o[i] = (byte)Math.Clamp(r * m00 + g * m01 + b * m02, 0f, 255f); o[i + 1] = (byte)Math.Clamp(r * m10 + g * m11 + b * m12, 0f, 255f); o[i + 2] = (byte)Math.Clamp(r * m20 + g * m21 + b * m22, 0f, 255f); o[i + 3] = px[i + 3];
        }
        var k = Unity.Class("UnityEngine.Texture2D"); var tex = k.New(); int fmt = 4; byte mips = 1, lin = 0;   // a colour texture: sRGB
        k.Method(".ctor", "System.Int32", "System.Int32", "UnityEngine.TextureFormat", "System.Boolean", "System.Boolean").Invoke(tex, (nint)(&w), (nint)(&h), (nint)(&fmt), (nint)(&mips), (nint)(&lin));
        var arr = Il2Cpp.NewArray(Il2Cpp.RequireClass("UnityEngine.CoreModule.dll", "UnityEngine.Color32"), o.Length / 4);
        o.CopyTo(new Span<byte>((void*)Il2Cpp.ArrayData(arr), o.Length));
        k.Method("SetPixels32", 1).Invoke(tex, arr); Unity.Call(tex, "Apply");
        UnityProperties.Set(tex, "set_wrapMode", 0); UnityProperties.Set(tex, "set_filterMode", 1);
        Log($"hue shift {step} deg: {w}x{h} texture made for {l.Key}");
        return hueTex[key] = Pin.Scene(tex);
    }

    /// <summary>Every frame: an object whose hue shift was changed gets its new colours once the slider rests for a moment.</summary>
    static void HueTick()
    {
        var now = Environment.TickCount64;
        foreach (var i in Placed)
        {
            if (Math.Abs(i.Hue - i.HueApplied) < 0.5f || now - i.HueAt < 180 || i.Root == null || i.WinchBuiltin || i.Name == LightOnly || i.Name == DroneName) continue;
            var l = Load(i.Category, i.Name); if (l == null) { i.HueApplied = i.Hue; continue; }
            var rend = Unity.GetComponent(i.Root.Target, Unity.Class("UnityEngine.MeshRenderer")); if (rend == 0) { i.HueApplied = i.Hue; continue; }
            ApplyMaterial(i, l, rend);
        }
    }

    // ---------------------------------------------------------------- Attaching one object to another
    static Quaternion RotOf(CustomInstance i) => i.UseRot ? i.Rot : Mul(Euler(0, i.Yaw, 0), Euler(i.Pitch, 0, i.Roll));
    static Quaternion Conj(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);
    internal static CustomInstance? ParentOf(CustomInstance i) => i.ParentId == 0 ? null : Placed.FirstOrDefault(p => p.Id == i.ParentId);
    internal static bool IsDescendant(CustomInstance x, CustomInstance of)
    {
        var p = ParentOf(x);
        for (var n = 0; p != null && n < 50; n++, p = ParentOf(p)) if (p == of) return true;
        return false;
    }
    /// <summary>The objects this one can be attached to: not itself, not the winch, not one of its own children.</summary>
    internal static List<CustomInstance> AttachCandidates(CustomInstance o) => Placed.Where(p => p != o && p != Carrying && !p.WinchBuiltin && p.DroneId == 0 && !IsDescendant(p, o)).ToList();
    internal static bool Attach(CustomInstance child, CustomInstance parent)
    {
        if (child == parent || child.WinchBuiltin || parent.WinchBuiltin || IsDescendant(parent, child) || !Placed.Contains(parent)) return false;
        child.ParentId = parent.Id; RefreshLocal(child); Log($"{child.Label} attached to {parent.Label}"); return true;
    }
    internal static void Detach(CustomInstance child) { if (child.ParentId != 0) Log($"{child.Label} detached"); child.ParentId = 0; }
    static void RefreshLocal(CustomInstance i)
    {
        var p = ParentOf(i); if (p == null) { i.ParentId = 0; return; }
        var pr = RotOf(p); var l = Rotate(Conj(pr), new Vector3(i.Pos.X - p.Pos.X, i.Pos.Y - p.Pos.Y, i.Pos.Z - p.Pos.Z)); var sc = Math.Max(p.Scale, 1e-4f);
        i.LPos = new Vector3(l.X / (sc * p.Sx), l.Y / (sc * p.Sy), l.Z / (sc * p.Sz)); i.LRot = Mul(Conj(pr), RotOf(i)); i.LScale = i.Scale / sc;
    }
    /// <summary>The children follow their parent: position, turn and size.</summary>
    static void DriveChildren(CustomInstance parent, int depth = 0)
    {
        if (depth > 20) return;
        foreach (var c in Placed.Where(c => c.ParentId == parent.Id).ToList())
        {
            var pr = RotOf(parent); var off = Rotate(pr, new Vector3(c.LPos.X * parent.Scale * parent.Sx, c.LPos.Y * parent.Scale * parent.Sy, c.LPos.Z * parent.Scale * parent.Sz));
            c.Pos = new Vector3(parent.Pos.X + off.X, parent.Pos.Y + off.Y, parent.Pos.Z + off.Z); c.Rot = Mul(pr, c.LRot); c.UseRot = true; c.Scale = parent.Scale * c.LScale;
            Update0(c); DriveChildren(c, depth + 1);
        }
    }
    /// <summary>Applies the position, turn, size and light of an instance (and of the objects attached to it) to its game objects.</summary>
    internal static void Update(CustomInstance i)
    {
        if (i.ParentId != 0) RefreshLocal(i);   // moved on its own: its place on the parent is learned again
        Update0(i); DriveChildren(i);
    }
    static void Update0(CustomInstance i)
    {
        try
        {
            if (i.Root == null || Unity.IsNull(i.Root.Target)) { if (!Rebuild(i)) return; }
            var rot = i.UseRot ? i.Rot : Mul(Euler(0, i.Yaw, 0), Euler(i.Pitch, 0, i.Roll)); var pos = i.Pos; var sc = new Vector3(i.Scale * i.Sx, i.Scale * i.Sy, i.Scale * i.Sz);
            Unity.Call(i.Root!.Transform, "set_position", (nint)(&pos)); Unity.Call(i.Root.Transform, "set_rotation", (nint)(&rot)); Unity.Call(i.Root.Transform, "set_localScale", (nint)(&sc));
            if (i.DroneId != 0) { try { global::TimelineFx.TimelineFxMod.DroneObjPlace(i.DroneId, pos, rot); } catch { } }
            var vis = (byte)(i.Visible && !i.Hidden ? 1 : 0); Unity.Call(i.Root.Target, "SetActive", (nint)(&vis));
            if (!i.HasLight) { if (i.LightGo != null) { try { i.LightGo.Dispose(); } catch { } i.LightGo = null; i.LightComp = 0; } DropShape(i); return; }
            if (i.LightGo == null || Unity.IsNull(i.LightGo.Target)) { i.LightGo = OwnedGameObject.Create("Hank.CustomLight " + i.Id); i.LightComp = Pin.Scene(i.LightGo.AddComponent("UnityEngine.Light")); i.LensApplied = -1; }
            var lp = pos + Rotate(rot, new Vector3(i.Lx * i.Scale * i.Sx, i.Ly * i.Scale * i.Sy, i.Lz * i.Scale * i.Sz)); var lr = Mul(rot, Mul(Euler(0, i.LYaw, 0), Euler(i.LPitch, 0, 0)));
            if (CamLightPose(i, out var clp, out var clr)) { lp = clp; lr = clr; }   // the camera's light sits on the camera head and turns with it
            Unity.Call(i.LightGo.Transform, "set_position", (nint)(&lp)); Unity.Call(i.LightGo.Transform, "set_rotation", (nint)(&lr));
            var unityI = i.I * Math.Max(0.05f, (i.R / 80f) * (i.R / 80f)); var inner = i.B * (1f - Math.Clamp(i.S, 0f, 1f));
            var c = new Color(i.Cr, i.Cg, i.Cb, 1f); var ty = i.LightType; var shd = i.Shadows; var en = (byte)(i.LightOn && (!LightsOff || i.Name == CamName) && (i.Bk <= 0.01f || (blinkClock * i.Bk) % 1f < Math.Clamp(i.Bd, 1f, 99f) / 100f) ? 1 : 0); var rng = i.R; var ang = i.B; var str = 1f;
            Unity.Call(i.LightComp, "set_type", (nint)(&ty)); Unity.Call(i.LightComp, "set_color", (nint)(&c)); Unity.Call(i.LightComp, "set_intensity", (nint)(&unityI));
            Unity.Call(i.LightComp, "set_range", (nint)(&rng)); Unity.Call(i.LightComp, "set_spotAngle", (nint)(&ang));
            try { Unity.Call(i.LightComp, "set_innerSpotAngle", (nint)(&inner)); } catch { }
            Unity.Call(i.LightComp, "set_shadows", (nint)(&shd)); try { Unity.Call(i.LightComp, "set_shadowStrength", (nint)(&str)); } catch { }
            Unity.Call(i.LightComp, "set_enabled", (nint)(&en));
            ShapeTick(i, lp, lr, en != 0);
            var lens = i.LightType == 0 ? i.Lens : 0;
            if (lens != i.LensApplied) { var err = global::TimelineFx.TimelineFxMod.CookieSet(i.LightComp, lens); i.LensApplied = lens; if (err != null) Log("lens: " + err); else { var mt = global::TimelineFx.TimelineFxMod.CookieModeText; Log($"lens {lens} sent to the light (light type {i.LightType}, internal call mode {mt})"); } }
        }
        catch (Exception e) { Log("update: " + e.Message); }
    }
    static bool Rebuild(CustomInstance i)
    {
        var special = i.Name == LightOnly || i.Name == Winch.Name || i.Name == DroneName; var l = special ? null : Load(i.Category, i.Name); if (l == null && !special) return false;
        try { i.Root?.Dispose(); } catch { }
        Build(i, l); return true;
    }

    internal static CustomInstance Duplicate(CustomInstance s)
    {
        var l = s.Name == LightOnly || s.Name == Winch.Name || s.Name == DroneName ? null : Load(s.Category, s.Name);
        var n = new CustomInstance { Id = ++nextId, Category = s.Category, Name = s.Name, Pos = s.Pos, Hidden = s.Hidden, Bk = s.Bk, Bd = s.Bd, Yaw = s.Yaw, Pitch = s.Pitch, Roll = s.Roll, Scale = s.Scale, Sx = s.Sx, Sy = s.Sy, Sz = s.Sz, UseRot = s.UseRot, Rot = s.Rot,
            CamTrack = s.CamTrack, Shape = s.Shape, ShW = s.ShW, ShH = s.ShH,
            HasLight = s.HasLight, LightOn = s.LightOn, LightType = s.LightType, I = s.I, R = s.R, B = s.B, S = s.S, Cr = s.Cr, Cg = s.Cg, Cb = s.Cb, Shadows = s.Shadows, Lx = s.Lx, Ly = s.Ly, Lz = s.Lz, LPitch = s.LPitch, LYaw = s.LYaw, TopY = s.TopY, Lens = s.Lens, Hue = s.Hue, RopeAt = s.RopeAt, ColType = s.ColType, ColBoxes = s.ColBoxes.Select(b => (float[])b.Clone()).ToList() };
        if (s.W is { } sw) n.W = new WinchState { Speed = sw.Speed, Pull = sw.Pull, Len = sw.Len, Grab = sw.Grab, Hand = sw.Hand, Wait = sw.Wait };
        Build(n, l); Placed.Add(n); Sel = n; Update(n); return n;
    }
    // ---- the visible body of a light: a ball or a flat panel (a light sign), glowing in the light's colour
    static void DropShape(CustomInstance i) { if (i.ShapeGo != null) { try { i.ShapeGo.Dispose(); } catch { } } i.ShapeGo = null; i.ShapeTr = 0; i.ShapeRend = 0; i.ShapeBuilt = -1; i.ShapeCol = -1; }
    static void ShapeTick(CustomInstance i, Vector3 lp, Quaternion lr, bool lit)
    {
        try
        {
            if (i.Shape == 0) { DropShape(i); return; }
            if (i.ShapeGo == null || Unity.IsNull(i.ShapeGo.Target) || i.ShapeBuilt != i.Shape)
            {
                DropShape(i);
                i.ShapeGo = OwnedGameObject.Create("Hank.LightShape " + i.Id);
                i.ShapeTr = Pin.Scene(Winch.PrimShape(i.ShapeGo.Transform, i.Shape == 1 ? 0 : 3, out i.ShapeRend)); Pin.Scene(i.ShapeRend);
                i.ShapeBuilt = i.Shape; i.ShapeCol = -1;
            }
            // lit = the light's own colour, brightened; off = dark
            var k = lit ? ((int)(Math.Min(1f, i.Cr * 1.1f) * 255) << 16) | ((int)(Math.Min(1f, i.Cg * 1.1f) * 255) << 8) | (int)(Math.Min(1f, i.Cb * 1.1f) * 255) : 0x2a2a2a;
            if (k != i.ShapeCol && i.ShapeRend != 0) { i.ShapeCol = k; var m = Winch.MatShape(((k >> 16) & 255) / 255f, ((k >> 8) & 255) / 255f, (k & 255) / 255f); if (m != 0) Unity.Call(i.ShapeRend, "set_sharedMaterial", m); }
            var s = i.Scale; var sc = i.Shape == 1 ? new Vector3(i.ShW * s * i.Sx, i.ShW * s * i.Sx, i.ShW * s * i.Sx) : new Vector3(i.ShW * s * i.Sx, i.ShH * s * i.Sy, 0.05f * s * i.Sz);
            var vis = (byte)(i.Visible ? 1 : 0); Unity.Call(i.ShapeGo.Target, "SetActive", (nint)(&vis));
            Unity.Call(i.ShapeGo.Transform, "set_position", (nint)(&lp)); Unity.Call(i.ShapeGo.Transform, "set_rotation", (nint)(&lr)); Unity.Call(i.ShapeGo.Transform, "set_localScale", (nint)(&sc));
        }
        catch (Exception e) { Log("light shape: " + e.Message); }
    }

    /// <summary>Another light on this object: a light source placed on it and attached to it (so it follows it); the object can carry as many as wanted.</summary>
    internal static CustomInstance? AddLightTo(CustomInstance o)
    {
        var n = new CustomInstance { Id = ++nextId, Category = "", Name = LightOnly, Pos = o.Pos, Yaw = o.Yaw, Pitch = o.Pitch, Roll = o.Roll, Scale = 1f, HasLight = true, LPitch = 90f, Shape = o.Shape, ShW = o.ShW, ShH = o.ShH, I = o.I, R = o.R, B = o.B, S = o.S, Cr = o.Cr, Cg = o.Cg, Cb = o.Cb, LightType = o.LightType, Shadows = o.Shadows };
        if (!o.HasLight) { n.Pos = new Vector3(o.Pos.X, o.Pos.Y + 1f, o.Pos.Z); n.Shape = 0; }
        Build(n, null); Placed.Add(n); Attach(n, o); Update(n); Sel = n;
        Log($"{n.Label} added on {o.Label}"); return n;
    }
    static float blinkClock;
    /// <summary>Every frame: the blinking lights are switched on / off (clock in seconds).</summary>
    internal static void BlinkTick(float clk)
    {
        blinkClock = clk;
        Dbg.T("BlinkTick: Winch.Frame");
        Winch.Frame();
        Dbg.T("BlinkTick: HueTick");
        try { HueTick(); } catch (Exception e) { Log("hue: " + e.Message); }
        Dbg.T("BlinkTick: CamTick");
        try { CamTick(); } catch (Exception e) { Log("camera: " + e.Message); }
        Dbg.T("BlinkTick: ObjectCollision");
        ObjectCollision.Tick(Placed, Carrying);
        Dbg.T("BlinkTick: lights");
        foreach (var i in Placed)
        {
            if (!i.HasLight || i.Bk <= 0.01f || i.LightComp == 0 || Unity.IsNull(i.LightComp)) continue;
            var en = (byte)(i.LightOn && (!LightsOff || i.Name == CamName) && (clk * i.Bk) % 1f < Math.Clamp(i.Bd, 1f, 99f) / 100f ? 1 : 0);
            Unity.Call(i.LightComp, "set_enabled", (nint)(&en));
        }
        Dbg.End();   // this part runs outside the Free Look's own step: without this the watchdog believed the game was stuck here while no camera was moving (loading, menus)
    }
    internal static void Remove(CustomInstance i)
    {
        try { Winch.Remove(i); } catch { }
        if (i.DroneId != 0) { try { global::TimelineFx.TimelineFxMod.DroneObjRemove(i.DroneId); } catch { } i.DroneId = 0; }
        DropShape(i);
        try { i.Root?.Dispose(); } catch { } try { if (i.LightComp != 0 && !Unity.IsNull(i.LightComp)) { var off = (byte)0; Unity.Call(i.LightComp, "set_enabled", (nint)(&off)); } i.LightGo?.Dispose(); } catch { }
        foreach (var ch in Placed.Where(c => c.ParentId == i.Id)) ch.ParentId = 0;
        Placed.Remove(i); if (Sel == i) Sel = Placed.Count > 0 ? Placed[^1] : null;
    }
    // ---------------------------------------------------------------- Saved layouts: "Hank Mod Pack/Custom Layouts/<map>/<name>.json"
    static string LayoutDir(string? map) { map ??= ""; if (System.Text.RegularExpressions.Regex.IsMatch(map, @"^Clip_\d{4}-\d\d-\d\d")) map = "Replay clips";   /* a replay clip is named by its date: every clip would get its own folder */ var m = string.Concat(map.Select(ch => System.IO.Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim(); return System.IO.Path.Combine(PackFiles.Dir, "Custom Layouts", m.Length == 0 ? "Unknown map" : m); }
    static string LayoutRoot => System.IO.Path.Combine(PackFiles.Dir, "Custom Layouts");
    /// <summary>The file of a layout: "Name" is in the folder of the map, "Map/Name" (a layout of another map, or saved while the map name was not known) in that map's folder.</summary>
    static string LayoutFile(string map, string name)
    {
        var i = name.IndexOf('/');
        return i > 0 ? System.IO.Path.Combine(LayoutRoot, name[..i], name[(i + 1)..] + ".json") : System.IO.Path.Combine(LayoutDir(map), name + ".json");
    }
    static int CountIn(string f) { try { return (JsonNode.Parse(File.ReadAllText(f))?["objects"] as JsonArray)?.Count ?? 0; } catch { return 0; } }
    /// <summary>The layouts of this map first, then the ones saved for another map ("Map/Name"): the map name can differ between two visits (the replay editor open or not), so nothing saved is ever hidden.</summary>
    internal static List<(string Name, int Count)> Layouts(string map)
    {
        var r = new List<(string, int)>();
        try
        {
            var d = LayoutDir(map);
            if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) r.Add((System.IO.Path.GetFileNameWithoutExtension(f), CountIn(f)));
            if (Directory.Exists(LayoutRoot))
                foreach (var md in Directory.GetDirectories(LayoutRoot).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (string.Equals(System.IO.Path.GetFullPath(md).TrimEnd('\\', '/'), System.IO.Path.GetFullPath(d).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var f in Directory.GetFiles(md, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) r.Add((System.IO.Path.GetFileName(md) + "/" + System.IO.Path.GetFileNameWithoutExtension(f), CountIn(f)));
                }
        }
        catch (Exception e) { Log("layouts list: " + e.Message); }
        return r;
    }
    internal static string NewLayoutName(string map) { var have = Layouts(map).Where(x => !x.Name.Contains('/')).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); for (var i = 1; ; i++) if (!have.Contains("Layout " + i)) return "Layout " + i; }
    internal static int Save(string map, string name)
    {
        var arr = new JsonArray(); var saved = Placed.Where(o => o != Carrying && o.DroneId == 0).ToList();   // the drone is not part of a layout
        foreach (var o in saved)
            arr.Add(new JsonObject
            {
                ["parent"] = saved.FindIndex(p => p.Id == o.ParentId), ["lpx"] = o.LPos.X, ["lpy"] = o.LPos.Y, ["lpz"] = o.LPos.Z, ["lrx"] = o.LRot.X, ["lry"] = o.LRot.Y, ["lrz"] = o.LRot.Z, ["lrw"] = o.LRot.W, ["lsc"] = o.LScale,
                ["name"] = o.Name, ["x"] = o.Pos.X, ["y"] = o.Pos.Y, ["z"] = o.Pos.Z, ["yaw"] = o.Yaw, ["pitch"] = o.Pitch, ["roll"] = o.Roll, ["scale"] = o.Scale, ["sx"] = o.Sx, ["sy"] = o.Sy, ["sz"] = o.Sz, ["hidden"] = o.Hidden,
                ["camtrack"] = o.CamTrack, ["shape"] = o.Shape, ["shw"] = o.ShW, ["shh"] = o.ShH, ["hasLight"] = o.HasLight, ["lightOn"] = o.LightOn, ["type"] = o.LightType, ["intensity"] = o.I, ["range"] = o.R, ["beam"] = o.B, ["soft"] = o.S,
                ["r"] = o.Cr, ["g"] = o.Cg, ["b"] = o.Cb, ["shadows"] = o.Shadows, ["lx"] = o.Lx, ["ly"] = o.Ly, ["lz"] = o.Lz, ["lpitch"] = o.LPitch, ["lyaw"] = o.LYaw, ["lens"] = o.Lens, ["bk"] = o.Bk, ["bd"] = o.Bd, ["col"] = o.ColType, ["colboxes"] = new JsonArray(o.ColBoxes.Select(b => (JsonNode?)new JsonArray(b.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray())).ToArray()), ["winch"] = o.W != null, ["hue"] = o.Hue, ["wax"] = o.RopeAt.X, ["way"] = o.RopeAt.Y, ["waz"] = o.RopeAt.Z, ["wspeed"] = o.W?.Speed ?? 0f, ["wpull"] = o.W?.Pull ?? 0f, ["wlen"] = o.W?.Len ?? 0f, ["wgrab"] = o.W?.Grab ?? 0f, ["wwait"] = o.W?.Wait ?? 2f, ["whand"] = o.W?.Hand ?? 2,
            });
        var file = LayoutFile(map, name); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JsonObject { ["objects"] = arr }.ToJsonString(global::HankModPack.PackFiles.Json));
        Log($"layout '{name}' saved for {map}: {arr.Count} objects");
        return arr.Count;
    }
    internal static void DeleteLayout(string map, string name) { try { File.Delete(LayoutFile(map, name)); Log($"layout '{name}' deleted"); } catch { } }
    /// <summary>Removes every placed object (the one in hand stays).</summary>
    internal static int DeleteAll() { var n = 0; foreach (var o in Placed.Where(o => o != Carrying).ToList()) { Remove(o); n++; } Sel = null; Log($"all placed objects deleted ({n})"); return n; }
    /// <summary>Replaces the placed objects with a saved layout.</summary>
    internal static int LoadLayout(string map, string name)
    {
        var path = LayoutFile(map, name);
        if (!File.Exists(path)) { Log("layout file not found: " + path); return 0; }
        var arr = JsonNode.Parse(File.ReadAllText(path))?["objects"] as JsonArray; if (arr == null) return 0;
        DeleteAll(); var n = 0; var made = new List<(CustomInstance Inst, JsonObject J)>();
        foreach (var j in arr.OfType<JsonObject>())
        {
            try
            {
                float F(string k, float d = 0) { try { return j[k] is JsonNode v ? (float)v.GetValue<double>() : d; } catch { return d; } }
                bool Bo(string k, bool d) { try { return j[k] is JsonNode v ? v.GetValue<bool>() : d; } catch { return d; } }
                var nm = j["name"]?.GetValue<string>() ?? ""; var isW = nm == Winch.Name; var l = isW ? null : Load("", nm); if (l == null && !isW) continue;
                var inst = new CustomInstance
                {
                    Id = ++nextId, Category = "", Name = nm, Pos = new Vector3(F("x"), F("y"), F("z")), Yaw = F("yaw"), Pitch = F("pitch"), Roll = F("roll"), Scale = F("scale", 1f), Sx = F("sx", 1f), Sy = F("sy", 1f), Sz = F("sz", 1f), Hidden = Bo("hidden", false),
                    CamTrack = Bo("camtrack", true), Shape = (int)F("shape"), ShW = F("shw", 0.5f), ShH = F("shh", 0.5f),
                    HasLight = Bo("hasLight", false), LightOn = Bo("lightOn", true), LightType = (int)F("type"), I = F("intensity", 4), R = F("range", 60), B = F("beam", 100), S = F("soft", 0.2f),
                    Cr = F("r", 1), Cg = F("g", 0.95f), Cb = F("b", 0.8f), Shadows = (int)F("shadows", 2), Lx = F("lx"), Ly = F("ly"), Lz = F("lz"), LPitch = F("lpitch"), LYaw = F("lyaw"), Lens = (int)F("lens"), Bk = F("bk"), Bd = F("bd", 50f), TopY = l?.TopY ?? 0.5f,
                    ColType = (int)F("col", l?.Collision ?? 0), ColBoxes = ReadBoxes(j["colboxes"]), Hue = F("hue"), RopeAt = new Vector3(F("wax"), F("way", 1f), F("waz")),
                };
                if (!isW && Bo("winch", false)) inst.W = new WinchState { Speed = F("wspeed", 8f), Pull = F("wpull", 40f), Len = F("wlen", 40f), Grab = F("wgrab", 3.5f), Hand = (int)F("whand", 2), Wait = F("wwait", 2f) };
                if (isW) inst.W = new WinchState { Speed = F("wspeed", 8f), Pull = F("wpull", 40f), Len = F("wlen", 40f), Grab = F("wgrab", 3.5f), Hand = (int)F("whand", 2), Wait = F("wwait", 2f) };
                Build(inst, l); Placed.Add(inst); Update(inst); n++; made.Add((inst, j));
            }
            catch (Exception e) { Log("layout object: " + e.Message); }
        }
        try   // the objects that were attached to another one
        {
            var byIndex = arr.OfType<JsonObject>().ToList();
            foreach (var (inst, j) in made)
            {
                var pi = j["parent"] is JsonNode pn ? pn.GetValue<int>() : -1; if (pi < 0 || pi >= byIndex.Count) continue;
                var par = made.FirstOrDefault(m => ReferenceEquals(m.J, byIndex[pi])).Inst; if (par == null || par == inst) continue;
                float G(string k, float d = 0) { try { return j[k] is JsonNode v ? (float)v.GetValue<double>() : d; } catch { return d; } }
                inst.ParentId = par.Id; inst.LPos = new Vector3(G("lpx"), G("lpy"), G("lpz")); inst.LRot = new Quaternion(G("lrx"), G("lry"), G("lrz"), G("lrw", 1f)); inst.LScale = G("lsc", 1f);
            }
            foreach (var (inst, _) in made) if (inst.ParentId == 0) DriveChildren(inst);
        }
        catch (Exception e) { Log("layout attachments: " + e.Message); }
        Log($"layout '{name}' loaded: {n} objects");
        return n;
    }
    internal static void DisposeAll() { ObjectCollision.ProbeReset(); Active = false; fcOn = false; Carrying = null; foreach (var i in Placed.ToList()) Remove(i); cache.Clear(); hueTex.Clear(); fcCam = 0; ObjectCollision.SceneReset(); Winch.SceneReset(); PhotoCam.SceneReset(); Pin.ReleaseScene(); }

    // ---------------------------------------------------------------- Quaternion helpers (Unity order: Z, then X, then Y)
    internal static Quaternion Mul(Quaternion a, Quaternion b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y, a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W, a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
    internal static Quaternion Euler(float xDeg, float yDeg, float zDeg)
    {
        const float h = MathF.PI / 360f;
        var (sx, cx) = MathF.SinCos(xDeg * h); var (sy, cy) = MathF.SinCos(yDeg * h); var (sz, cz) = MathF.SinCos(zDeg * h);
        return Mul(Mul(new Quaternion(0, sy, 0, cy), new Quaternion(sx, 0, 0, cx)), new Quaternion(0, 0, sz, cz));
    }
    internal static Vector3 Rotate(Quaternion q, Vector3 v)
    {
        var u = new Vector3(q.X, q.Y, q.Z); var s = q.W;
        var uv = new Vector3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
        var uuv = new Vector3(u.Y * uv.Z - u.Z * uv.Y, u.Z * uv.X - u.X * uv.Z, u.X * uv.Y - u.Y * uv.X);
        return new Vector3(v.X + 2f * (s * uv.X + uuv.X), v.Y + 2f * (s * uv.Y + uuv.Y), v.Z + 2f * (s * uv.Z + uuv.Z));
    }
}
