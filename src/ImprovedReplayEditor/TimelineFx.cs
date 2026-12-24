using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jibbers.Sdk;
using Jibbers.Sdk.Interop;
using Jibbers.Sdk.Game.Camera;
using Jibbers.Sdk.Game.Event;
using Jibbers.Sdk.Game.Player;
using Jibbers.Sdk.Game.Replay;
using Jibbers.Sdk.UI;
using EnvManager = Jibbers.Sdk.Game.Env.Manager;
using RawFormMenu = Jibbers.Interop.Game.FormMenu;

namespace TimelineFx;

/// <summary>
/// Adds "Time of day" and "Camera shake" to the replay editor's own keyframe panel. Each camera keyframe
/// carries the two values; they are interpolated between keyframes like the game's FOV or roll.
/// The values are saved per clip in JibbersMods\Hank Mod Pack\Replay Editor Keyframes\.
/// </summary>
public sealed unsafe class TimelineFxMod : HankModPack.PackPart
{
    protected override string[] SectionOrder => new[] { "Timeline", "Preset", "Time of day", "Camera shake" };
    // Form-menu row classes, named through the generated bindings so a game update that renames
    // them breaks the build (or is remapped with the bindings) instead of silently matching nothing.
    static readonly string SliderRow = Jibbers.Interop.Game.bec.Class.Name;     // label + slider
    static readonly string ChoiceRow = Jibbers.Interop.Game.bee.Class.Name;     // label + arrow selection
    static readonly string ButtonRow = Jibbers.Interop.Game.bef.Class.Name;     // single button (Back)
    static readonly string HeaderRow = Jibbers.Interop.Game.ber.Class.Name;     // text header
    static readonly string HorizontalRow = Jibbers.Interop.Game.bew.Class.Name; // row of rows (Copy/Paste...)
    static readonly string SeparatorRow = Jibbers.Interop.Game.bex.Class.Name;  // separator
    protected override string PartId => "timeline_fx";
    public override string Name => "Hank Mod Pack: Improved Replay Editor";
    public override string Author => "Hank";
    public override string Description => "Replay editor: time of day and camera shake as keyframe parameters.";

    [Toggle("Smooth time of day between keyframes", Key = "smooth", Section = "Time of day")]
    public bool Smooth { get; private set; }
    [KeyBinding("Save the effect keyframes as preset", (Key)0, Key = "save_preset_key", Section = "Preset")]
    public Key SavePresetKey { get; private set; }
    [KeyBinding("Delete the effect keyframe at the playhead", (Key)0, Key = "delete_key", Section = "Keys")]
    public Key DeleteKey { get; private set; }

    [Slider("Shake max rotation at strength 1 (degrees)", 1.5, 0, 8, 0.05, Key = "shake_rot4", Section = "Camera shake", Tooltip = "Each keyframe has its own strength, speed, rotation/position/roll percentages and smoothness.")]
    public double RotationDeg { get; private set; }
    [Slider("Shake max position at strength 1 (metres)", 0.06, 0, 0.5, 0.005, Key = "shake_pos4", Section = "Camera shake")]
    public double PositionM { get; private set; }

    [Slider("FX timeline: gap below the game's text row (% of screen height)", 0.2, 0, 30, 0.5, Key = "strip_gap", Section = "Timeline", Tooltip = "Scales with the player's resolution.")]
    public double StripY { get; private set; }
    [Toggle("Group the game's own keyframe rows into tabs (experimental)", false, Key = "organize_base2", Section = "Timeline",
        Tooltip = "Transition tab (frame, path, position, rotation) and Camera tab (FOV, roll, time scale). Experimental: turn it off if the keyframe panel looks wrong.")]
    public bool OrganizeBaseRows { get; private set; }
    [Toggle("Add the Timeline FX tabs to the keyframe panel", true, Key = "menu_rows", Section = "Timeline")]
    public bool MenuRows { get; private set; }
    [Toggle("Apply the newest saved preset of the map to replays that have no effect keyframes yet", false, Key = "auto_preset", Section = "Preset",
        Tooltip = "Save a preset with the \"Save preset\" button of the keyframe panel. Every replay opened without effect keyframes of its own then starts from it.")]
    public bool AutoPreset { get; private set; }
    [Choice("Save preset: what to save", "Effects", "Effects", "Game keyframes", "Both", Key = "preset_content", Section = "Preset",
        Tooltip = "Used by the save key (F11). The buttons of the keyframe panel let you pick per click. Effects = this mod's effect keyframes. Game keyframes = the replay's own camera keyframes (position, rotation, FOV...). Both = the two together.")]
    public string PresetContent { get; private set; } = "Effects";
    [Toggle("Show the effects window (all the replay effects, live)", true, Key = "fx_window", Section = "Timeline",
        Tooltip = "A window in the style of the HUD theme with the value of every effect at the playhead, on the side of the screen opposite to the keyframe panel.")]
    public bool FxWindowOn { get; private set; }
    [Choice("Effects window side", "Right", "Right", "Left", Key = "fx_window_side", Section = "Timeline")]
    public string FxWindowSide { get; private set; } = "Right";
    [Toggle("Show the FX timeline", true, Key = "strip_on", Section = "Timeline")]
    public bool StripOn { get; private set; }

    // ---- per keyframe data ----
    sealed class KfData
    {
        public bool Tod { get; set; }
        public float TodVal { get; set; } = 0.5f;
        public bool ShakeOn { get; set; }
        public float Shake { get; set; }
        public float Hz { get; set; } = 3;
        public float RotPct { get; set; } = 100;
        public float PosPct { get; set; } = 100;
        public float RollPct { get; set; } = 20;
        public float Smoothness { get; set; } = 80;
        public Dictionary<string, float> Fx { get; set; } = new();
    }
    sealed class Saved
    {
        public int Frame { get; set; } public bool ShakeOn { get; set; } public bool Tod { get; set; } public float TodVal { get; set; } public float Shake { get; set; } public float Hz { get; set; } = 3;
        public float RotPct { get; set; } = 100; public float PosPct { get; set; } = 100; public float RollPct { get; set; } = 20; public float Smoothness { get; set; } = 80; public Dictionary<string, float>? Fx { get; set; }
    }

    sealed class FxKey { public int Frame; public KfData D = new(); }
    readonly List<FxKey> keys = new();                      // the effect keyframes of the clip
    (int Frame, KfData D)[] ordered = Array.Empty<(int, KfData)>();
    string clipKey = "";
    bool dirty; float nextSave;

    // ---- state (main thread) ----
    bool inReplay => HankModPack.CameraOwnership.InReplay;
    bool needInit, envSaved;
    GameRef? environmentRoot;
    readonly HankModPack.ObjectRoots cameraRoots = new();
    float playhead, maxSeen;
    float savedT, savedSpeed; bool savedFixed, savedUpdate;
    float phase;
    nint lastCam; Vector3 lastPosOffset; Quaternion lastRotOffset = Quaternion.Identity;
    int frame, hitFollow, hitRecorder, hitApply; float nextDiag;
    float previewTod = -1, previewUntil; KfData? previewShake;
    static TimelineFxMod? current;
    /// <summary>The map being played or replayed (used to file the saved custom object layouts).</summary>
    internal static string CurrentMapName { get { try { return current?.MapName() ?? "Unknown map"; } catch { return "Unknown map"; } } }

    // ---- menu injection ----
    readonly Dictionary<nint, string> menuTitle = new();
    readonly Dictionary<nint, float> menuTouched = new();
    readonly HashSet<nint> injected = new();
    int injectedCount;

    public override void OnLoad()
    {
        ImportPackSettings();
        Log($"TLFX: Hank Mod Pack build {typeof(TimelineFxMod).Assembly.GetName().Version}");
        MoveOldFolder();
        DroneThemes(); CustomDrones();
        try { global::HankModPack.Winch.Install(); } catch (Exception e) { Log("winch: could not hook the physics step: " + e.Message); }
        global::HankModPack.CustomObjectsStore.EnsureStarter();
        global::HankModPack.PackReadmes.Ensure();
        try { global::HankModPack.PackFiles.Cleanup(m => Log("TLFX: " + m)); } catch { }
        current = this;
        Input.OnPressed(() => DeleteKey, () => { if (inReplay) DeleteHere(); });
        Input.OnPressed(() => SavePresetKey, () => { if (inReplay) SavePresetNamed(WhatFromOption(PresetContent), DefaultPresetName()); });
        HankModPack.ReplayCameraMod.PresetApplied += v => MainThread.Later(() => { try { OnCamPreset(v); } catch (Exception e) { LogOnce("campreset", e); } });
        EnterReplay.Subscribe(_ => { MainThread.Run(ResetAll);  needInit = true; Log("TLFX: EnterReplay"); });
        ExitReplay.Subscribe(_ => {   Log($"TLFX: ExitReplay (max playhead seen {maxSeen:0.###})"); MainThread.Run(ResetAll); });
        LoadReplayClip.Subscribe(_ => { clipKey = ""; });

        EnvManager.UpdateMethod.Before((self, _) => { try { OnEnvUpdate(self); } catch (Exception e) { LogOnce("env", e); } });
        HankModPack.CameraCallbacks.Follow.Register(this,
            _ => { hitFollow++; UndoShake(); },
            self => { if (self != 0) lastFollow = self; if (!inReplay) { try { BlinkTick(); } catch (Exception e) { LogOnce("blink-game", e); } }
                if (!inReplay && (freeLights.Count > 0 || gameDrone != null)) { try { FreeAimTick(); } catch (Exception e) { LogOnce("freegametick", e); } } ApplyShake("follow", self); ApplySunLight(); InjectPlayMenus(); }, order: 20);
        HankModPack.CameraCallbacks.Recorder.Register(this,
            _ => { hitRecorder++; UndoShake(); },
            _ => { ApplyShake("recorder"); InjectMenus(); TimelineStrip(); FxWindow(); }, order: 20);
        ChangeScene.Subscribe(_ => { ResetAll(); GameDroneDrop(); });
        try { clickDetour = Jibbers.Interop.Game.Button.OnPointerClick_Method.Detour<ClickFn>(ButtonClick); clickDetour.Enable(); }
        catch (Exception e) { Log("TLFX: the 'Clear Effects Keyframes' button click is not intercepted: " + e.Message); }
        // Menus we add our rows to: the Camera Effects menu, and the game's "Keyframe #N" panels.
        Hooks.Before(RawFormMenu.mey_Method.Method, (self, arg0) =>
        {
            try
            {
                menuTitle[self] = arg0 == 0 ? "" : Il2Cpp.ReadString(arg0);
                if (inReplay) Log("TLFX: replay menu opened: '" + menuTitle[self] + "'");
                if (!menuTitle[self].StartsWith("Keyframe", StringComparison.OrdinalIgnoreCase) && envOpts.Count == 0) envScanAt = Unity.Time + 1.5f;
                if (!menuTitle[self].StartsWith("Keyframe", StringComparison.OrdinalIgnoreCase)) { fxHoldUntil = Unity.Time + 1.5f; nextFxScan = Math.Max(nextFxScan, Unity.Time + 1.5f); }
                menuTouched[self] = Unity.Time;
                injected.Remove(self);
            }
            catch (Exception e) { LogOnce("title", e); }
        });
        RawFormMenu.Clear_Method.Around((self, original) =>
        {
            try { menuTitle.Remove(self); injected.Remove(self); menuTouched[self] = Unity.Time; } catch { }
            original();
        });
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void ClickFn(nint self, nint eventData, nint methodInfo);
    Detour<ClickFn>? clickDetour;
    void ButtonClick(nint self, nint eventData, nint methodInfo)
    {
        if (clearClones.Contains(self)) { try { DeleteAllFxKeyframes(); } catch (Exception e) { LogOnce("clearfx", e); } return; }   // our own button: it must not clear the game's keyframes
        clickDetour!.Original(self, eventData, methodInfo);
    }

    // ---- "Clear Effects Keyframes" under the game's "Clear Keyframes" button (replay menu): a copy of that button with its own action.
    readonly HashSet<nint> clearClones = new(); readonly Dictionary<nint, nint> clearOrig = new(); float nextClearScan;
    unsafe void EnsureClearFxButton()
    {
        if (!inReplay || !Enabled || Unity.Time < nextClearScan) return;
        nextClearScan = Unity.Time + 0.5f;
        foreach (var k in clearOrig.Keys.ToList()) if (Unity.IsNull(k) || Unity.IsNull(clearOrig[k])) { clearClones.Remove(clearOrig[k]); clearOrig.Remove(k); }
        foreach (var b in Jibbers.Interop.Game.Button.Live())
        {
            if (clearClones.Contains(b.Ptr) || clearOrig.ContainsKey(b.Ptr)) continue;
            string text;
            try { var tmp = b.bdvi; if (tmp == 0) continue; text = Il2Cpp.ReadString(Unity.Call(tmp, "get_text")) ?? ""; } catch { continue; }
            if (text.IndexOf("clear keyframes", StringComparison.OrdinalIgnoreCase) < 0 || text.IndexOf("effect", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            try
            {
                var clone = Unity.Instantiate(b.Ptr);
                if (clone == 0) continue;
                var tr = Unity.Transform(b.Ptr); var par = Unity.Call(tr, "get_parent"); var ctr = Unity.Transform(clone);
                var no = (byte)0; Unity.Call(ctr, "SetParent", par, (nint)(&no));
                var one = new Vector3(1, 1, 1); Unity.Call(ctr, "set_localScale", (nint)(&one));
                var idx = Unity.Call<int>(tr, "GetSiblingIndex") + 1; Unity.Call(ctr, "SetSiblingIndex", (nint)(&idx));
                var ctmp = new Jibbers.Interop.Game.Button(clone).bdvi;
                if (ctmp != 0) Unity.Call(ctmp, "set_text", Il2Cpp.String("Clear Effects Keyframes"));
                clearClones.Add(clone); clearOrig[b.Ptr] = clone;
                Log("TLFX: 'Clear Effects Keyframes' button added under the game's 'Clear Keyframes'");
            }
            catch (Exception e) { LogOnce("clearbtn", e); clearOrig[b.Ptr] = 0; }
        }
    }

    protected override void OnDeactivated() => ResetAll();

    protected override void OnPackUnload()
    {
        ResetAll();
        fxView?.Dispose(); fxView = null;
        fxHint?.Dispose(); fxHint = null;
        current = null;
    }

    /// <summary>Forgets everything tied to the replay that just ended, so the next replay starts clean.</summary>
    void ResetAll()
    { lastFollow = 0; riderLogged = false;
        Cleanup(() =>
        {
            if (environmentRoot is { } environment && !Unity.IsNull(environment.Target))
            {
                var previousEnvironment = new EnvManager(environment.Target).Raw;
                Cleanup(() => RestoreEnv(previousEnvironment), () => RestoreSky(previousEnvironment));
            }
        });
        envSaved = skySaved = false;
        environmentRoot?.Dispose(); environmentRoot = null;
        try { UndoShake(); } catch { }
        Cleanup(() => fxView?.Hide(), () => fxHint?.Hide(), () => fxMute?.Restore());
        fxHintOn = false; fxWinSig = ""; fxMuted = false;
        dirty = false;
        try { RestoreFx(); } catch (Exception e) { LogOnce("restorefx", e); }
        try { RestoreAlp(); } catch (Exception e) { LogOnce("restorealp", e); }
        try { ClearStrip(); } catch { }
        keys.Clear(); ordered = Array.Empty<(int, KfData)>(); clipKey = ""; lastGameCount = -1; trimWant = -1;
        DropFx(); nextFxScan = 0; fxPreviewUntil = 0;
        try { DropLights(); } catch { }
        lightMode = "Off";
        menuTitle.Clear(); menuTouched.Clear(); injected.Clear(); injectedCount = 0;
        lock (bindings) { for (var index = 0; index < bindings.Count; index++) bindings[index] = default; }
        foreach (var g in keep) { try { g.Dispose(); } catch { } }
        keep.Clear();
        camCache = 0; lastCam = 0; camLogged = false;
        cameraRoots.Dispose();
        previewTod = -1; previewShake = null; previewUntil = 0;
        maxSeen = 0; curFrame = 0; playhead = 0;
        lastCam = 0; lastPosOffset = default; lastRotOffset = Quaternion.Identity;
        try { HankModPack.PhotoCam.ResetLook(); } catch { }
        Log("TLFX: state reset");
    }

    readonly HashSet<string> logged = new();
    void LogOnce(string where, Exception e)
    {
        lock (logged) { if (logged.Add(where + e.GetType().Name)) Log($"TLFX error in {where}: {e}"); }
    }

    // ================= the clip and its keyframes =================

    float ReadPlayhead() => Recorder.Instance.Raw.playbackTime;

    static string Sanitize(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
    static string Dir => Path.Combine(RickBackflip.Shared.PackDir, "Replay Editor Keyframes");

    /// <summary>The clips' effects live in JibbersMods\Hank Mod Pack\Replay Editor Keyframes (moved there from the old JibbersMods\timeline_fx).</summary>
    static void MoveOldFolder()
    {
        try
        {
            // Older names of the folder (timeline_fx, then "Ire") are moved to the current one the first time.
            foreach (var old in new[] { Path.Combine(RickBackflip.Shared.PackDir, "Ire"), Path.Combine(Bootstrap.ModsDir, "timeline_fx") })
                if (Directory.Exists(old) && !Directory.Exists(Dir)) { Directory.CreateDirectory(RickBackflip.Shared.PackDir); Directory.Move(old, Dir); }
        }
        catch { /* the folder is created when the first clip is saved */ }
    }

    void RefreshClip()
    {
        var clip = Recorder.Instance.Clip;
        if (clip.IsNull) return;
        var name = clip.Raw.bdkp;
        var key = Sanitize(string.IsNullOrWhiteSpace(name) ? "clip" : name);
        if (key == clipKey) return;
        clipKey = key;
        keys.Clear();
        try
        {
            var file = Path.Combine(Dir, key + ".fx.json");
            if (!File.Exists(file)) file = Path.Combine(Dir, key + ".kf.json");   // v5-v7 files
            if (File.Exists(file))
                foreach (var s in JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(file)) ?? new())
                    keys.Add(new FxKey { Frame = s.Frame, D = new KfData { Tod = s.Tod, TodVal = s.TodVal, ShakeOn = s.ShakeOn || s.Shake > 0, Shake = s.Shake, Hz = s.Hz, RotPct = s.RotPct, PosPct = s.PosPct, RollPct = s.RollPct, Smoothness = s.Smoothness, Fx = s.Fx ?? new() } });
        }
        catch (Exception e) { Log($"TLFX: could not read the clip's effects: {e.Message}"); }
        SyncKeyframes();
        if (keys.Count == 0 && AutoPreset && LatestPreset() is { } auto && ApplyPreset(auto, false, true)) { }
        Log($"TLFX: clip '{key}': {keys.Count} effect keyframes loaded");
    }

    // ---- preset: effect keyframes and/or the game's own camera keyframes, reusable on any replay ----
    // Positions are stored as a fraction of the clip (x10000), so a preset stretches to a longer or shorter replay.

    sealed class SavedCam
    {
        public int Frame { get; set; }
        public float[] Pos { get; set; } = new float[3];
        public float[] Rot { get; set; } = new float[4];
        public float[] F { get; set; } = new float[3];     // the three float values of the keyframe (FOV, roll, time scale)
        public bool[] B { get; set; } = new bool[6];       // which of them are keyed, and the other flags
        public string Command { get; set; } = "";
        public int[] Modes { get; set; } = new int[6];     // position mode, look direction, transition, path, ease in, ease out
    }
    sealed class PresetData
    {
        public List<Saved>? Effects { get; set; }
        public List<SavedCam>? Game { get; set; }
        public string Map { get; set; } = "";
        public string Name { get; set; } = "";
    }

    /// <summary>The replay's own camera keyframes, in time order.</summary>
    List<Jibbers.Interop.Game.bas> GameKeyframes()
    {
        var result = new List<Jibbers.Interop.Game.bas>();
        var clip = Recorder.Instance.Clip;
        if (clip.IsNull) return result;
        var list = clip.Raw.bdkr;
        if (list == 0) return result;
        var n = Unity.Call<int>(list, "get_Count");
        for (var i = 0; i < n; i++)
        {
            var it = Unity.Call(list, "get_Item", (nint)(&i));
            if (it != 0) result.Add(new Jibbers.Interop.Game.bas(it));
        }
        result.Sort((x, y) => x.bdme.CompareTo(y.bdme));
        return result;
    }

    List<SavedCam> CaptureGame()
    {
        var total = Math.Max(TotalFrames(), 1);
        return GameKeyframes().Select(k =>
        {
            var p = k.bdmf; var r = k.bdmg;
            return new SavedCam
            {
                Frame = (int)Math.Round(k.bdme / (double)total * 10000),
                Pos = new[] { p.X, p.Y, p.Z }, Rot = new[] { r.X, r.Y, r.Z, r.W },
                F = new[] { k.bdmh, k.bdml, k.bdmn },
                B = new[] { k.bdmi, k.bdmj, k.bdmk, k.bdmm, k.bdmo, k.bdmq },
                Command = k.bdmp ?? "",
                Modes = new[] { k.bdmr, k.bdms, k.bdmt, k.bdmu, k.bdmv, k.bdmw },
            };
        }).ToList();
    }

    // ---- presets live in Replay Editor Keyframes\Presets\<map>\<name>.json ----
    static string PresetsRoot => Path.Combine(Dir, "Presets");

    /// <summary>The map being replayed: the map file loaded by the game's map importer (for example "Hollow Peak"), else the scene or clip name, else "Unknown map". Looked up again every few seconds, because the map changes between replays.</summary>
    string MapName()
    {
        var now = Environment.TickCount64;
        if (mapName.Length > 0 && now < mapNameUntil) return mapName;
        string name = ""; mapFileSeen = "";
        try
        {
            foreach (var imp in Jibbers.Interop.Jibbers.MapTools.MapImporter.Live())
            {
                var file = imp.mapFileName; mapFileSeen = file ?? "";
                if (!string.IsNullOrWhiteSpace(file)) { name = Path.GetFileNameWithoutExtension(file.Trim()); break; }
            }
        }
        catch (Exception e) { LogOnce("mapimporter", e); }
        if (string.IsNullOrWhiteSpace(name))
        {
            try
            {
                var scene = Jibbers.Interop.UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (scene != 0) { var p = Unity.Call(scene, "get_name"); if (p != 0) name = Il2Cpp.ReadString(p); }
            }
            catch (Exception e) { LogOnce("mapname", e); }
        }
        string clipA = "", clipB = "", fingerprint = "";
        try { clipA = Recorder.Instance.Clip.Raw.bdks ?? ""; clipB = Recorder.Instance.Clip.Raw.bdkp ?? ""; } catch { }
        if (string.IsNullOrWhiteSpace(name)) name = clipA;
        if (string.IsNullOrWhiteSpace(name)) name = clipB;
        // The game gives no readable map name here: the map is recognised by the shape of its terrain (size and position of every Terrain), so each map keeps its own presets.
        if (string.IsNullOrWhiteSpace(name))
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                var terrains = Unity.FindObjects(Unity.Class("UnityEngine.Terrain"));
                foreach (var tr in terrains.Take(24))
                {
                    var size = Unity.Call<Vector3>(Unity.Call(tr, "get_terrainData"), "get_size");
                    var pos = Unity.Call<Vector3>(Unity.Transform(tr), "get_position");
                    sb.Append($"{size.X:0.#},{size.Y:0.#},{size.Z:0.#}@{pos.X:0.#},{pos.Y:0.#},{pos.Z:0.#};");
                }
                if (sb.Length > 0)
                {
                    uint h = 2166136261; foreach (var c in sb.ToString()) { h ^= c; h *= 16777619; }
                    fingerprint = h.ToString("x8")[..6];
                    name = "Map-" + fingerprint;
                }
            }
            catch (Exception e) { LogOnce("mapfinger", e); }
        }
        if (string.IsNullOrWhiteSpace(name)) name = "Unknown map";
        if (name != mapName) Log($"TLFX: map name: {name} (map file '{(mapFileSeen)}', clip '{clipA}' / '{clipB}', terrain fingerprint '{fingerprint}')");
        mapName = name;
        mapNameUntil = now + (name == "Unknown map" ? 1000 : 3000);
        return name;
    }
    string mapName = "", mapFileSeen = ""; long mapNameUntil;

    static string MapFolder(string map) => Path.Combine(PresetsRoot, Sanitize(map));

    /// <summary>The presets of one map, newest first.</summary>
    static List<string> PresetNames(string map)
    {
        try
        {
            var dir = MapFolder(map);
            if (!Directory.Exists(dir)) return new();
            return new DirectoryInfo(dir).GetFiles("*.json").OrderByDescending(x => x.LastWriteTimeUtc).Select(x => Path.GetFileNameWithoutExtension(x.Name)).ToList();
        }
        catch { return new(); }
    }

    /// <summary>Every preset of every map, as "Map / name".</summary>
    static List<(string Map, string Name)> AllPresets()
    {
        var all = new List<(string, string)>();
        try
        {
            if (Directory.Exists(PresetsRoot))
                foreach (var d in new DirectoryInfo(PresetsRoot).GetDirectories().OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                    foreach (var file in d.GetFiles("*.json").OrderByDescending(x => x.LastWriteTimeUtc))
                        all.Add((d.Name, Path.GetFileNameWithoutExtension(file.Name)));
        }
        catch { }
        return all;
    }

    // State of the Save / Load / Delete rows of the keyframe panel.
    string saveWhat = "Both", saveName = "";
    List<string> kfList = new(); float kfListAt;
    int loadIndex, deleteIndex;

    string DefaultPresetName() => $"{MapName()} {DateTime.Now:yyyy-MM-dd HH-mm}";

    /// <summary>Saves the chosen keyframes ("Game", "FX" or "Both") under this map's folder, with the given name.</summary>
    void SavePresetNamed(string what, string name)
    {
        try
        {
            var total = Math.Max(TotalFrames(), 1);
            var map = MapName();
            name = Sanitize(string.IsNullOrWhiteSpace(name) ? DefaultPresetName() : name.Trim());
            var data = new PresetData { Map = map, Name = name };
            var saved = new List<string>();
            if (what != "Game")
            {
                data.Effects = keys.Select(o => new Saved { Frame = (int)Math.Round(o.Frame / (double)total * 10000), ShakeOn = o.D.ShakeOn, Tod = o.D.Tod, TodVal = o.D.TodVal, Shake = o.D.Shake, Hz = o.D.Hz, RotPct = o.D.RotPct, PosPct = o.D.PosPct, RollPct = o.D.RollPct, Smoothness = o.D.Smoothness, Fx = new Dictionary<string, float>(o.D.Fx) }).ToList();
                saved.Add($"{data.Effects.Count} FX keyframes");
            }
            if (what != "FX")
            {
                data.Game = CaptureGame();
                saved.Add($"{data.Game.Count} game keyframes");
            }
            var dir = MapFolder(map);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, name + ".json"), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            Log($"TLFX: saved '{name}' for map '{map}' ({string.Join(", ", saved)}) in {dir}");
            Log($"TLFX: save detail: clip length {total} frames; FX keyframes at [{string.Join(", ", keys.Select(o => (int)o.Frame))}]; game keyframes at [{string.Join(", ", GameKeyframes().Select(g => (int)g.bdme))}]; stored positions [{string.Join(", ", (data.Effects ?? new()).Select(e => e.Frame))}] / [{string.Join(", ", (data.Game ?? new()).Select(g => g.Frame))}]");
        }
        catch (Exception e) { Log($"TLFX: could not save the keyframes: {e.Message}"); }
    }

    static string WhatFromOption(string option) => option switch { "Effects" => "FX", "Game keyframes" => "Game", _ => "Both" };

    PresetData? ReadPreset(string map, string name)
    {
        try
        {
            var file = Path.Combine(MapFolder(map), name + ".json");
            return File.Exists(file) ? JsonSerializer.Deserialize<PresetData>(File.ReadAllText(file)) : null;
        }
        catch (Exception e) { Log($"TLFX: could not read '{name}': {e.Message}"); return null; }
    }

    void LoadPresetNamed(string name)
    {
        var data = ReadPreset(MapName(), name);
        if (data is null) { Log($"TLFX: no preset '{name}' for this map"); return; }
        ApplyPreset(data, true);
    }

    /// <summary>Renames a preset of this map (the file keeps living in the map's folder).</summary>
    void RenamePreset(string oldName, string newName)
    {
        try
        {
            newName = Sanitize(newName.Trim());
            if (newName.Length == 0 || newName == oldName) return;
            var dir = MapFolder(MapName());
            var from = Path.Combine(dir, oldName + ".json"); var to = Path.Combine(dir, newName + ".json");
            if (!File.Exists(from)) return;
            if (File.Exists(to)) { Log($"TLFX: could not rename: '{newName}' already exists"); return; }
            File.Move(from, to);
            Log($"TLFX: renamed '{oldName}' to '{newName}' ({MapName()})");
        }
        catch (Exception e) { Log($"TLFX: could not rename '{oldName}': {e.Message}"); }
    }
    string renameTo = "";

    void DeletePresetNamed(string map, string name)
    {
        try
        {
            var file = Path.Combine(MapFolder(map), name + ".json");
            if (File.Exists(file)) { File.Delete(file); Log($"TLFX: deleted '{name}' ({map})"); }
            var dir = MapFolder(map);
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch (Exception e) { Log($"TLFX: could not delete '{name}': {e.Message}"); }
    }

    /// <summary>
    /// Applies a preset to this replay (stretched to its length): the FX keyframes are replaced, and the game's camera keyframes are applied,
    /// in time order, to the keyframes the replay already has (new ones cannot be created from here).
    /// </summary>
    bool makeKeyframeFailed;
    bool ApplyPreset(PresetData data, bool log, bool effectsOnly = false)
    {
        try
        {
            var total = Math.Max(TotalFrames(), 1);
            var done = new List<string>();
            if (data.Effects is not null)
            {
                keys.Clear();
                foreach (var p in data.Effects)
                    keys.Add(new FxKey { Frame = (int)Math.Round(p.Frame / 10000.0 * total), D = new KfData { Tod = p.Tod, TodVal = p.TodVal, ShakeOn = p.ShakeOn || p.Shake > 0, Shake = p.Shake, Hz = p.Hz, RotPct = p.RotPct, PosPct = p.PosPct, RollPct = p.RollPct, Smoothness = p.Smoothness, Fx = p.Fx ?? new() } });
                SyncKeyframes(); dirty = true; previewTod = -1; previewShake = null;
                done.Add($"{keys.Count} FX keyframes");
            }
            if (!effectsOnly && data.Game is not null)
            {
                var mine = GameKeyframes();
                // Game keyframes cannot be created safely from here (it crashed the game): the preset is applied to the keyframes the replay already has.
                // Missing keyframes are made by the game itself (Recorder.fpz(frame), the same call as its own add-keyframe), never by editing its list.
                // Each call is checked (the list must grow by one) and the first surprise stops the attempts.
                if (mine.Count > 0 && mine.Count < data.Game.Count && !makeKeyframeFailed)
                {
                    try
                    {
                        var rec = Recorder.Instance.Raw;
                        for (var i = mine.Count; i < data.Game.Count; i++)
                        {
                            var frame = (int)Math.Round(data.Game[i].Frame / 10000.0 * total);
                            var before = mine.Count;
                            var made = rec.gvs(frame);
                            mine = GameKeyframes();
                            if (made.IsNull || mine.Count != before + 1)
                            {
                                makeKeyframeFailed = true;
                                Log($"TLFX: the game did not add a keyframe at frame {frame} (keyframes before {before}, after {mine.Count}); not trying again this session.");
                                break;
                            }
                        }
                        Log($"TLFX: the replay now has {mine.Count} game keyframes (preset has {data.Game.Count})");
                    }
                    catch (Exception e) { makeKeyframeFailed = true; LogOnce("makekf", e); }
                }
                var n = Math.Min(mine.Count, data.Game.Count);
                for (var i = 0; i < n; i++)
                {
                    var c = data.Game[i]; var k = mine[i];
                    k.bdme = (int)Math.Round(c.Frame / 10000.0 * total);
                    k.bdmf = new Vector3(c.Pos[0], c.Pos[1], c.Pos[2]);
                    k.bdmg = new Quaternion(c.Rot[0], c.Rot[1], c.Rot[2], c.Rot[3]);
                    k.bdmh = c.F[0]; k.bdml = c.F[1]; k.bdmn = c.F[2];
                    k.bdmi = c.B[0]; k.bdmj = c.B[1]; k.bdmk = c.B[2]; k.bdmm = c.B[3]; k.bdmo = c.B[4]; k.bdmq = c.B[5];
                    k.bdmp = c.Command;
                    k.bdmr = c.Modes[0]; k.bdms = c.Modes[1]; k.bdmt = c.Modes[2]; k.bdmu = c.Modes[3]; k.bdmv = c.Modes[4]; k.bdmw = c.Modes[5];
                }
                done.Add($"{n} game keyframes");
                if (mine.Count != data.Game.Count)
                    Log($"TLFX: the preset has {data.Game.Count} game keyframes, this replay has {mine.Count}: only the first {n} were applied (add keyframes in the replay first, then load again).");
            }
            if (log) Log($"TLFX: loaded '{data.Name}' ({string.Join(", ", done)})");
            return done.Count > 0;
        }
        catch (Exception e) { Log($"TLFX: could not apply the preset: {e}"); return false; }
    }

    /// <summary>The newest preset of this map, for "apply automatically".</summary>
    PresetData? LatestPreset()
    {
        var names = PresetNames(MapName());
        return names.Count == 0 ? null : ReadPreset(MapName(), names[0]);
    }

    void Save()
    {
        if (clipKey.Length == 0) return;
        try
        {
            var list = keys.Select(o => new Saved { Frame = o.Frame, ShakeOn = o.D.ShakeOn, Tod = o.D.Tod, TodVal = o.D.TodVal, Shake = o.D.Shake, Hz = o.D.Hz, RotPct = o.D.RotPct, PosPct = o.D.PosPct, RollPct = o.D.RollPct, Smoothness = o.D.Smoothness, Fx = o.D.Fx }).ToList();
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, clipKey + ".fx.json"), JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Log($"TLFX: could not save the clip's effects: {e.Message}"); }
    }

    /// <summary>Re-sorts the effect keyframes after any change.</summary>
    void SyncKeyframes()
    {
        keys.Sort((a, b) => a.Frame.CompareTo(b.Frame));
        ordered = keys.Select(k => (k.Frame, k.D)).ToArray();
    }

    float fullFrames, lastFullLogged;

    /// <summary>
    /// The game's bar always shows the whole recording; the trim handles only mark the kept part (clip end = rvt). So the bar's length is
    /// rvt divided by where the end handle sits on the bar.
    /// </summary>
    void ReadFullFrames(TrimHandleRef end)
    {
        var rvt = (float)Math.Max(TotalFrames(), 1);
        fullFrames = rvt;
        try
        {
            if (end.Circle == 0 || Unity.IsNull(end.Circle)) return;
            var x = Unity.Call<Vector3>(Unity.Transform(end.Circle), "get_position").X;
            var frac = (x - (gCenterX - gWidthPx / 2)) / Math.Max(gWidthPx, 1f);
            if (frac > 0.02f && frac < 1.5f) fullFrames = rvt / Math.Min(frac, 1f);
            if (Math.Abs(fullFrames - lastFullLogged) > 3f) { lastFullLogged = fullFrames; Log($"TLFX: bar length {fullFrames:0} frames (clip end rvt={rvt:0}, end handle at {frac:0.###} of the bar)"); }
        }
        catch (Exception e) { LogOnce("fullframes", e); }
    }
    readonly record struct TrimHandleRef(nint Circle);

    /// <summary>Position of a frame on the game's bar, 0..1.</summary>
    float Frac(float frame) => Math.Clamp(frame / Math.Max(fullFrames, 1f), 0f, 1f);

    int TotalFrames()
    {
        var clip = Recorder.Instance.Clip;
        return clip.IsNull ? 0 : clip.Raw.bdlf;
    }

    int trimWant = -1; float trimUntil; int trimFixes; int trimLaterFrame = -1; float trimLaterAt;
    int pendingFxFrame = -1; float pendingFxAt; int lastGameCount = -1; float nextGameWatch; List<int> lastGameFrames = new();

    /// <summary>The first keyframe of the game's own timeline (when the clip has no keyframe at all yet) also moves the trim start onto it.</summary>
    void WatchGameKeys()
    {
        if (Unity.Time < nextGameWatch) return;
        nextGameWatch = Unity.Time + 0.25f;
        try
        {
            var g = GameKeyframes();
            if (lastGameCount < 0) { lastGameCount = g.Count; lastGameFrames = g.Select(x => (int)x.bdme).ToList(); return; }
            if (lastGameCount == 0 && g.Count > 0 && keys.Count == 0)
            {
                var frame = g.Min(x => x.bdme);
                Log($"TLFX: first game keyframe at frame {frame}");
                trimLaterFrame = frame; trimLaterAt = Unity.Time + 1.0f;   // not in the very moment the game builds its keyframe (the logs of two crashes ended right there)
            }
            // A keyframe added on the game's timeline (one more than before) also adds an effect keyframe there (empty; Triangle on the FX timeline deletes it).
            var frames = g.Select(x => (int)x.bdme).ToList();
            if (inReplay && Enabled && lastGameCount >= 0 && g.Count == lastGameCount + 1 && lastGameFrames.Count == lastGameCount)
            {
                var added = frames.Where(f => !lastGameFrames.Contains(f)).ToList();
                // Not in the same moment as the game builds its own keyframe (the log of a crash ended right there): half a second later.
                if (added.Count == 1 && !keys.Any(o => Math.Abs(o.Frame - added[0]) <= 1)) { pendingFxFrame = added[0]; pendingFxAt = Unity.Time + 1.5f; }
            }
            if (trimLaterFrame >= 0 && Unity.Time >= trimLaterAt) { var tf = trimLaterFrame; trimLaterFrame = -1; TrimStartTo(tf); }
            if (pendingFxFrame >= 0 && Unity.Time >= pendingFxAt + (trimLaterFrame >= 0 ? 1f : 0f))
            {
                var pf = pendingFxFrame; pendingFxFrame = -1;
                if (frames.Contains(pf) && !keys.Any(o => Math.Abs(o.Frame - pf) <= 1))
                {
                    keys.Add(new FxKey { Frame = pf });
                    SyncKeyframes(); dirty = true;
                    Log($"TLFX: game keyframe added at frame {pf}: effect keyframe added too");
                }
            }
            lastGameFrames = frames;
            lastGameCount = g.Count;
        }
        catch (Exception e) { LogOnce("gamewatch", e); }
    }

    /// <summary>The first effect keyframe of a clip moves the game's trim start there (only the start; the end is left alone).</summary>
    void TrimStartTo(int frame)
    {
        try
        {
            var clip = Recorder.Instance.Clip;
            if (clip.IsNull) { Log("TLFX: trim start: no clip"); return; }
            var raw = clip.Raw;
            var before = raw.bdle;
            if (frame <= before || frame >= raw.bdlf - 1) { Log($"TLFX: trim start left at {before} (keyframe at {frame}, clip end {raw.bdlf})"); return; }
            trimWant = frame; trimUntil = Unity.Time + 2f; trimFixes = 0;
            Log($"TLFX: trim start: moving from {before} to frame {frame} (first effect keyframe)");
            ApplyTrimStart();
        }
        catch (Exception e) { LogOnce("trimstart", e); }
    }

    void ApplyTrimStart()
    {
        var raw = Recorder.Instance.Clip.Raw;
        if (raw.bdle != trimWant) raw.bdle = trimWant;
        var handle = Recorder.Instance.Raw.trimStartHandle;
        if (handle.Ptr == 0 || handle.circle == 0 || Unity.IsNull(handle.circle)) return;
        var tr = Unity.Transform(handle.circle);
        var pos = Unity.Call<Vector3>(tr, "get_position");
        var x = gCenterX - gWidthPx / 2 + Frac(trimWant) * gWidthPx;
        if (Math.Abs(pos.X - x) > 1f) { pos.X = x; Unity.Call(tr, "set_position", (nint)(&pos)); }
    }

    /// <summary>For two seconds after the first keyframe, puts the trim start back if the game's own refresh moves it away again.</summary>
    void MaintainTrim()
    {
        if (trimWant < 0) return;
        try
        {
            if (Unity.Time > trimUntil) { Log($"TLFX: trim start: now {Recorder.Instance.Clip.Raw.bdle} (wanted {trimWant}, put back {trimFixes} time(s))"); trimWant = -1; return; }
            var raw = Recorder.Instance.Clip.Raw;
            if (raw.bdle != trimWant) { trimFixes++; if (trimFixes <= 3) Log($"TLFX: trim start was reset to {raw.bdle} by the game, putting {trimWant} back"); }
            ApplyTrimStart();
        }
        catch (Exception e) { LogOnce("trimmaintain", e); trimWant = -1; }
    }

    /// <summary>The effect keyframe at (or very near) the playhead, if any.</summary>
    FxKey? Selected()
    {
        if (keys.Count == 0) return null;
        const float tol = 1.6f;   // the frame under the playhead, give or take rounding (a keyframe placed from the game's own keyframe could sit one frame away from the playhead's rounded frame and never showed as selected); before: exactly this frame: keyframes can sit on every frame (the old tolerance, 0.2 % of the clip, took a keyframe up to ~100 frames away for the one under the playhead)
        FxKey? best = null; var bd = float.MaxValue;
        foreach (var k in keys)
        {
            var d = Math.Abs(k.Frame - curFrame);
            if (d <= tol && d < bd) { bd = d; best = k; }
        }
        return best;
    }

    // ---------------------------------------------------------------- Pad focus on the FX timeline
    // L1 + R1 together puts the pad on the FX timeline (the game's own cursor cannot reach it): D-pad left / right scrub, L1 / R1 jump to the previous / next
    // effect keyframe, Square adds an effect keyframe at the playhead (and opens the window), Cross opens it on the keyframe under the playhead, Triangle deletes it, Circle / D-pad up leave.
    string? fxWantTab, fxWantSub; int padLevel; bool aMovedFocus; bool padFocus, focusMuted; PadButton focusPrev; long focusSince, focusNextRep, focusLastScrub; float scrubAcc; JoinSpawn.RewiredMute? focusMute;

    void SetFocusMute(bool on)
    {
        if (on == focusMuted) return;
        Log("TLFX: pad focus: " + (on ? "muting" : "giving back") + " the game's input...");   // crash trail: the last line of a log that ends here shows where the game stopped
        try { focusMute ??= new JoinSpawn.RewiredMute { IncludeUi = true }; if (on) focusMute.Mute(false); else focusMute.Restore(); } catch (Exception e) { LogOnce("focusmute", e); }
        focusMuted = on;
        Log("TLFX: pad focus: input " + (on ? "muted" : "given back"));
    }

    /// <summary>The game's export (video render) screen is open: the effects window and the pad focus stay out of its way and give its controls back.</summary>
    bool ExportUiOpen()
    {
        foreach (var (m, t) in menuTitle)
        {
            if (Unity.IsNull(m) || t.IndexOf("xport", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("render", StringComparison.OrdinalIgnoreCase) < 0) continue;
            try { if (Unity.Call<bool>(m, "get_isActiveAndEnabled")) return true; } catch { return true; }
        }
        return false;
    }

    void PadFocusTick(bool panelOpen)
    {
        PadButton b = 0; float lt = 0;
        for (var slot = 0; slot < 4; slot++) { var pad = Gamepad.Read(slot); if (pad.Connected) { b |= pad.Buttons; lt = Math.Max(lt, pad.LeftTrigger); } }
        var prevB = focusPrev; var press = b & ~prevB; var rel = prevB & ~b; focusPrev = b;
        var ok = inReplay && Enabled && FxWindowOn && StripOn && strip.Count > 0;
        if (!ok || panelOpen || fxOpen || fxStandaloneReq || ExportUiOpen()) { padFocus = false; padLevel = 0; SetFocusMute(false); return; }
        var both = b.HasFlag(PadButton.LeftShoulder) && b.HasFlag(PadButton.RightShoulder);
        if (both && (press.HasFlag(PadButton.LeftShoulder) || press.HasFlag(PadButton.RightShoulder))) { padFocus = !padFocus; padLevel = 0; Log("TLFX: pad focus on the FX timeline: " + padFocus); }
        if (!padFocus) { SetFocusMute(false); return; }
        SetFocusMute(true);
        if (both) return;
        var now = Environment.TickCount64;
        if (press.HasFlag(PadButton.B)) { padFocus = false; padLevel = 0; SetFocusMute(false); return; }
        if (press.HasFlag(PadButton.LeftShoulder)) { JumpKeyframe(-1); padLevel = 0; }
        else if (press.HasFlag(PadButton.RightShoulder)) { JumpKeyframe(1); padLevel = 0; }
        var k = Selected();
        var effs = k != null ? EffectsOf(k.D) : new List<Eff>();
        var n = k == null ? 0 : Math.Max(effs.Count, 1);
        // Up / down: from the track up through the effects of the keyframe (the first one of the list on top), down to come back to the track.
        if (k != null && press.HasFlag(PadButton.DpadUp)) padLevel = Math.Min(padLevel + 1, n);
        if (press.HasFlag(PadButton.DpadDown)) padLevel = Math.Max(padLevel - 1, 0);
        padLevel = Math.Clamp(padLevel, 0, n);
        Eff? cur = padLevel > 0 && effs.Count > 0 ? effs[effs.Count - padLevel] : null;
        if (press.HasFlag(PadButton.A)) aMovedFocus = false;
        var aHeld = b.HasFlag(PadButton.A);
        var dir = b.HasFlag(PadButton.DpadRight) ? 1 : b.HasFlag(PadButton.DpadLeft) ? -1 : 0;
        if (dir != 0)
        {
            var edge = press.HasFlag(PadButton.DpadRight) || press.HasFlag(PadButton.DpadLeft);
            if (edge) { focusSince = now; focusNextRep = now + 350; }
            if (edge || now >= focusNextRep)
            {
                if (aHeld && k != null)
                {
                    if (!edge) focusNextRep = now + 45;
                    // Cross held + left / right: the keyframe (all its effects) or, on an effect, only that one moves.
                    aMovedFocus = true;
                    if (cur == null) MoveKey(k, k.Frame + dir);
                    else
                    {
                        MoveEffect(k, cur, k.Frame + dir);
                        if (Selected() is { } nk) { var l2 = EffectsOf(nk.D); var ix = l2.FindIndex(x => x.Id == cur.Id); if (ix >= 0) padLevel = l2.Count - ix; }
                    }
                }
                else
                {
                    // a tap = one frame; held, the playhead speeds up from half the replay's speed to 1.6x (x4 with L2), by the time that went by: smooth, and the same both ways
                    // every game frame (the clock is a high resolution one, so the steps are even) the playhead moves by the time that went by
                    var tsNow = System.Diagnostics.Stopwatch.GetTimestamp();
                    var held = (now - focusSince) / 1000f;
                    var mult = Math.Min(0.5f + held * 0.7f, 1.6f) * (lt > 0.5f ? 4f : 1f);
                    if (edge) { scrubAcc = 0; focusLastScrub = tsNow; SeekFrame(Math.Clamp(curFrame + dir, 0, Math.Max(TotalFrames() - 1, 0))); }
                    else
                    {
                        var dtS = Math.Clamp((float)((tsNow - focusLastScrub) / (double)System.Diagnostics.Stopwatch.Frequency), 0f, 0.1f); focusLastScrub = tsNow;
                        scrubAcc += Math.Max(framesPerUnit, 1f) * dtS * mult;
                        var whole = (int)scrubAcc; scrubAcc -= whole;
                        if (whole > 0) SeekFrame(Math.Clamp(curFrame + whole * dir, 0, Math.Max(TotalFrames() - 1, 0)));
                    }
                }
            }
        }
        // Cross (let go without having moved anything): opens the effects window on the selected effect (or on the keyframe settings).
        if (rel.HasFlag(PadButton.A) && !aMovedFocus && k != null)
        {
            fxWantTab = cur?.Tab ?? "Keyframes settings"; fxWantSub = cur?.Sub; if (fxWantTab == "Lights" && fxWantSub == "Drone Light") { fxWantTab = "Drone"; fxWantSub = ""; }
            fxStandaloneReq = true; padFocus = false; padLevel = 0; SetFocusMute(false); return;
        }
        if (press.HasFlag(PadButton.X)) { SelOrCreate(); padLevel = 0; Log("TLFX: Square on the FX timeline: effect keyframe at frame " + (int)curFrame); }   // an empty effect keyframe: Cross opens it, Triangle deletes it
        else if (press.HasFlag(PadButton.Y)) { if (cur != null && k != null) ClearEffect(k, cur); else DeleteHere(); padLevel = 0; }
    }

    FxKey? lastAutoKey; float lastAutoAt;
    FxKey SelOrCreate()
    {
        var k = Selected();
        if (k != null) { if (ReferenceEquals(k, lastAutoKey)) lastAutoAt = Unity.Time; return k; }
        // an option that keeps being changed while the replay plays (the playhead moves on at every change) must not leave a new keyframe every few frames: the keyframe made a moment ago takes the changes
        if (lastAutoKey != null && keys.Contains(lastAutoKey) && Unity.Time - lastAutoAt < 1.5f) { lastAutoAt = Unity.Time; return lastAutoKey; }
        Log($"TLFX: creating an effect keyframe at frame {(int)curFrame} (have {keys.Count})");
        var first = keys.Count == 0;
        k = new FxKey { Frame = (int)curFrame };
        keys.Add(k);
        if (first && lastGameCount <= 0) TrimStartTo(k.Frame);
        SyncKeyframes();
        dirty = true;
        Log($"TLFX: effect keyframe created at frame {k.Frame}");
        lastAutoKey = k; lastAutoAt = Unity.Time;
        return k;
    }

    /// <summary>The sub-tab open in the effects window (Weather / Lights): its options are the only ones a keyframe action touches. Null = the whole tab.</summary>
    Func<string, bool>? SubScope(string tab)
    {
        var sub = fxEdit ? fxScope : "";
        if (sub == "") return null;
        if (tab == "Weather")
        {
            if (sub == "Time") return _ => false;
            return l => GroupOfFx(l) == "Weather" && (l.StartsWith(sub + "/") || l.StartsWith("Env/" + sub) || l.StartsWith(sub + " "));
        }
        if (tab == "Lights")
        {
            if (sub == "Free Light" || sub == "Drone Light") return l => l.StartsWith("Free/");
            if (sub == "Cam Lamp") return l => l.StartsWith("Lamp/") || l.StartsWith("Env/Cam Lamp");
            return l => l.StartsWith("Env/" + sub);
        }
        return null;
    }
    string CbSub(string tab) => SubScope(tab) != null ? ":" + fxScope : "";
    bool SubIsTime(string tab) => tab == "Weather" && fxEdit && fxScope == "Time";
    /// <summary>The sub tab the keyframe actions apply to: the open one, or the highlighted row of the sub tab list.</summary>
    string fxScope = "";
    bool HasScope(KfData d, string tab, Func<string, bool> own) => SubIsTime(tab) ? d.Tod : d.Fx.Keys.Any(own);

    /// <summary>"Add keyframe" of a tab: creates the effect keyframe at the playhead (or reuses the one there) and switches this tab on, with the current values.</summary>
    void AddTab(string tab, IEnumerable<FxParam>? members)
    {
        if (fxEdit && fxScope == "?" && (tab == "Weather" || tab == "Lights")) { Log($"TLFX: '{tab}': pick a sub tab first"); return; }
        var k = SelOrCreate();
        if (SubScope(tab) is { } own)
        {
            if (SubIsTime(tab)) { k.D.Tod = true; k.D.TodVal = CurrentEnvTime(); }
            else
            {
                var tmp = new KfData();
                if (tab == "Weather")
                {
                    if (fxScope == "Sun" && EnvManager.First() is { } es) { var r = es.Raw; tmp.Fx[SunDir] = r.sunYAngle; tmp.Fx[SunHeight] = r.sunPeakAngle; }
                    if (fxScope == "Moon" && EnvManager.First() is { } em) tmp.Fx[MoonPh] = em.Raw.moonPhase;
                    CaptureEnv(tmp, false);
                }
                else
                {
                    CaptureEnv(tmp, true);
                    if (fxScope is "Free Light" or "Drone Light") foreach (var fl in freeLights) { try { var fv = FreeValues(fl); for (var i = 0; i < FreeFields.Length; i++) tmp.Fx[FreeLabel(fl.Id, FreeFields[i])] = fv[i]; } catch { } }
                }
                foreach (var (l, v) in tmp.Fx) if (own(l) && !k.D.Fx.ContainsKey(l)) k.D.Fx[l] = v;
            }
            SyncKeyframes(); dirty = true;
            Log($"TLFX: '{tab}/{fxScope}' keyframe added at frame {k.Frame}");
            return;
        }
        switch (tab)
        {
            case "Weather":
                k.D.Tod = true; k.D.TodVal = CurrentEnvTime();
                if (EnvManager.First() is { } e0) { var r = e0.Raw; k.D.Fx[SunDir] = r.sunYAngle; k.D.Fx[SunHeight] = r.sunPeakAngle; k.D.Fx[MoonPh] = r.moonPhase; }
                CaptureEnv(k.D, false);
                break;
            case "Lights": CaptureEnv(k.D, true); break;
            case "Camera Shake": k.D.ShakeOn = true; if (k.D.Shake <= 0) k.D.Shake = 0.3f; break;
            case "Follow cam": case "POV": EnsureCam(k, tab); break;
            case "Input Visualizer": foreach (var (l, v) in PadSnapshot()) if (!k.D.Fx.ContainsKey(l)) k.D.Fx[l] = v; break;
            case "Photo camera": foreach (var (l, v) in PhotoSnapshot()) if (!k.D.Fx.ContainsKey(l)) k.D.Fx[l] = v; break;
            default:
                foreach (var m in members ?? Enumerable.Empty<FxParam>())
                    if (!k.D.Fx.ContainsKey(m.Label)) { try { k.D.Fx[m.Label] = FxRead(m); } catch { } }
                if (tab == "Blur")
                {
                    // A blur keyframe must actually blur: type Off shows nothing, so start with Radial and visible values.
                    foreach (var m in members ?? Enumerable.Empty<FxParam>())
                    {
                        var n = m.Label.Split('/').Last();
                        if (m.IsInt && n == "Blur" && k.D.Fx[m.Label] < 1) k.D.Fx[m.Label] = 1;
                        else if (n == "Blur Intensity" && k.D.Fx[m.Label] < 1) k.D.Fx[m.Label] = 4;
                        else if (n == "Radius" && k.D.Fx[m.Label] > 0.6f) k.D.Fx[m.Label] = 0.25f;
                        else if (n == "blur-radial-falloff" && k.D.Fx[m.Label] < 0.1f) k.D.Fx[m.Label] = 0.6f;
                    }
                }
                break;
        }
        SyncKeyframes();
        dirty = true;
        Log($"TLFX: '{tab}' keyframe added at frame {k.Frame}");
    }

    // ---- copy / paste / duplicate of one tab's options ----
    sealed class TabCopy { public bool Tod = true; public float TodVal, Shake, Hz, RotPct, PosPct, RollPct, Smoothness; public Dictionary<string, float> Fx = new(); }
    readonly Dictionary<string, TabCopy> clipboard = new();
    readonly Dictionary<string, float> clipFrom = new();

    static bool HasTab(KfData d, string tab) => tab switch
    {
        "Weather" => d.Tod || d.Fx.Keys.Any(l => InTab(l, tab)),
        "Camera Shake" => d.ShakeOn,
        _ => d.Fx.Keys.Any(l => InTab(l, tab)),
    };

    bool HasTabHere(KfData d, string tab) => SubScope(tab) is { } own ? HasScope(d, tab, own) : HasTab(d, tab);

    TabCopy Capture(KfData d, string tab)
    {
        var own = SubScope(tab);
        var c = new TabCopy { Tod = own == null || SubIsTime(tab), TodVal = d.TodVal, Shake = d.Shake, Hz = d.Hz, RotPct = d.RotPct, PosPct = d.PosPct, RollPct = d.RollPct, Smoothness = d.Smoothness };
        foreach (var (l, v) in d.Fx) if (own != null ? own(l) : InTab(l, tab)) c.Fx[l] = v;
        return c;
    }

    static void Paste(KfData d, string tab, TabCopy c)
    {
        switch (tab)
        {
            case "Weather": if (c.Tod) { d.Tod = true; d.TodVal = c.TodVal; } foreach (var (l, v) in c.Fx) d.Fx[l] = v; break;
            case "Camera Shake":
                d.ShakeOn = true; d.Shake = c.Shake; d.Hz = c.Hz; d.RotPct = c.RotPct; d.PosPct = c.PosPct; d.RollPct = c.RollPct; d.Smoothness = c.Smoothness; break;
            default: foreach (var (l, v) in c.Fx) d.Fx[l] = v; break;
        }
    }

    /// <summary>What a tab looks like at the playhead when there is no effect keyframe on it: the values currently in effect.</summary>
    KfData LiveData(string tab)
    {
        var d = new KfData();
        switch (tab)
        {
            case "Weather":
                d.Tod = true; d.TodVal = EvalTod() ?? CurrentEnvTime();
                if (EnvManager.First() is { } e)
                {
                    var r = e.Raw;
                    d.Fx[SunDir] = EvalSky(SunDir) ?? r.sunYAngle; d.Fx[SunHeight] = EvalSky(SunHeight) ?? r.sunPeakAngle; d.Fx[MoonPh] = EvalSky(MoonPh) ?? r.moonPhase;
                }
                CaptureEnv(d, false);
                break;
            case "Lights": CaptureEnv(d, true); break;
            case "Camera Shake":
                var sh = EvalShake();
                d.ShakeOn = true; d.Shake = sh.Amp > 0 ? sh.Amp : 0.3f; d.Hz = sh.Hz > 0 ? sh.Hz : 3;
                d.RotPct = sh.Amp > 0 ? sh.Rot * 100 : 100; d.PosPct = sh.Amp > 0 ? sh.Pos * 100 : 100; d.RollPct = sh.Amp > 0 ? sh.Roll * 100 : 20; d.Smoothness = sh.Amp > 0 ? sh.Smooth * 100 : 80;
                break;
            case "Follow cam": case "POV":
                if (HankModPack.ReplayCameraMod.Instance is { } rc0)
                    foreach (var (l, v) in rc0.CameraSnapshot()) if (InTab(l, tab)) d.Fx[l] = EvalSky(l) ?? v;
                break;
            case "Input Visualizer": foreach (var (l, v) in PadSnapshot()) d.Fx[l] = EvalSky(l) ?? v; break;
            case "Photo camera": foreach (var (l, v) in PhotoSnapshot()) d.Fx[l] = EvalSky(l) ?? v; break;
            default:
                foreach (var p in fx.Where(p => GroupOfFx(p.Label) == tab)) { try { d.Fx[p.Label] = FxRead(p); } catch { } }
                break;
        }
        return d;
    }

    void CopyTab(string tab)
    {
        var k = Selected();
        var src = k != null && HasTabHere(k.D, tab) ? k.D : LiveData(tab);
        clipboard[tab + CbSub(tab)] = Capture(src, tab); clipFrom[tab + CbSub(tab)] = k != null && ReferenceEquals(src, k.D) ? k.Frame : curFrame;
        Log($"TLFX: copy pressed on '{tab}', playhead {curFrame:0}, {clipboard[tab + CbSub(tab)].Fx.Count} effect value(s) stored");
        Log($"TLFX: '{tab}' copied ({(k != null && ReferenceEquals(src, k.D) ? $"keyframe at frame {k.Frame}" : "values at the playhead")})");
    }

    void PasteTab(string tab)
    {
        if (!clipboard.TryGetValue(tab + CbSub(tab), out var c)) { Log($"TLFX: nothing copied for '{tab}' yet"); return; }
        var k = SelOrCreate();
        Paste(k.D, tab, c);
        SyncKeyframes(); dirty = true; previewTod = -1; previewShake = null;
        Log($"TLFX: paste '{tab}': {c.Fx.Count} effect value(s), keyframe at frame {k.Frame}, playhead {curFrame:0}");
        if (tab != "Weather" && tab != "Camera Shake") { fxPreviewUntil = 0; foreach (var (l, v) in c.Fx) { var q = fx.FirstOrDefault(x => x.Label == l); if (q != null) { try { FxWrite(q, v); } catch { } } } PushFx(true); }
        Log($"TLFX: '{tab}' pasted at frame {k.Frame}");
    }

    /// <summary>
    /// Copies this tab of the keyframe at the playhead to the next game keyframe ("Next Frame", or a little later when there is none),
    /// or to every game keyframe created after it ("All").
    /// </summary>
    void DuplicateTab(string tab, bool all)
    {
        var src = Selected();
        var copy = Capture(src != null && HasTabHere(src.D, tab) ? src.D : LiveData(tab), tab);
        var from = src?.Frame ?? (int)curFrame;
        var total = Math.Max(TotalFrames(), 1);
        var tol = Math.Max(2f, total * 0.008f);
        // The keyframes that already exist after this one: the game's camera keyframes and the effect keyframes (those two lists are separate).
        var later = new List<int>();
        foreach (var f in GameKeyframes().Select(g => g.bdme).Concat(keys.Where(o => !ReferenceEquals(o, src)).Select(o => o.Frame)).Where(f => f > from + tol).OrderBy(f => f))
            if (later.Count == 0 || f - later[^1] > tol) later.Add(f);
        Log($"TLFX: duplicate '{tab}' ({(all ? "all" : "next")}) from frame {from}: {later.Count} existing keyframe(s) after it ({string.Join(", ", later)})");
        var targets = new List<int>();
        if (all && later.Count > 0) targets.AddRange(later);
        else targets.Add(later.Count > 0 ? later[0] : (int)Math.Min(from + Math.Max(10f, total * 0.05f), total));
        foreach (var target in targets)
        {
            var k = keys.FirstOrDefault(o => !ReferenceEquals(o, src) && Math.Abs(o.Frame - target) <= tol);
            if (k == null) { k = new FxKey { Frame = target }; keys.Add(k); }
            Paste(k.D, tab, copy);
        }
        SyncKeyframes(); dirty = true;
        Log($"TLFX: '{tab}' duplicated from frame {from} to {targets.Count} keyframe(s) ({(all ? "all" : "next frame")}): {string.Join(", ", targets)}");
    }

    /// <summary>Puts the tab's values of the keyframe under the playhead back to their defaults (the keyframe stays).</summary>
    void ResetTab(string tab, IEnumerable<FxParam>? members)
    {
        var k = Selected();
        if (k == null) { Log($"TLFX: no effect keyframe at the playhead to reset ('{tab}')"); return; }
        switch (tab)
        {
            case "Weather": k.D.TodVal = 0.5f; foreach (var label in k.D.Fx.Keys.Where(l => InTab(l, tab)).ToList()) k.D.Fx.Remove(label); break;
            case "Camera Shake": k.D.Shake = 0.3f; k.D.Hz = 6; k.D.RotPct = 100; k.D.PosPct = 100; k.D.RollPct = 30; k.D.Smoothness = 60; break;
            case "Follow cam": case "POV":
                foreach (var label in k.D.Fx.Keys.Where(l => InTab(l, tab)).ToList()) k.D.Fx.Remove(label);
                EnsureCam(k, tab);
                break;
            case "Input Visualizer": foreach (var (l, v) in PadSnapshot()) k.D.Fx[l] = v; break;
            case "Photo camera": foreach (var (l, v) in PhotoSnapshot()) k.D.Fx[l] = v; break;
            default:
                foreach (var m in members ?? Enumerable.Empty<FxParam>())
                    if (k.D.Fx.ContainsKey(m.Label)) { k.D.Fx[m.Label] = m.Default; try { FxWrite(m, m.Default); } catch { } }
                fxPreviewUntil = Unity.Time + 1.5f; PushFx();
                break;
        }
        previewTod = -1; previewShake = null;
        SyncKeyframes(); dirty = true;
        Log($"TLFX: '{tab}' values reset at frame {k.Frame}");
    }

    /// <summary>Removes every effect keyframe of the clip and gives the image effects back to the game.</summary>
    void RemoveAllEffectKeyframes()
    {
        keys.Clear();
        SyncKeyframes();
        RestoreFx();
        previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        dirty = true;
        Log("TLFX: all effect keyframes removed");
    }

    /// <summary>Tints a tab's header with the colour of its keyframe icon, so tabs and timeline icons match.</summary>
    /// <summary>The Save / Load / Delete drop-downs of the keyframe panel.</summary>
    void SaveLoadRows(RawFormMenu menu, Func<Action, nint> AC, Func<Func<string>, nint> GS, Func<Action<string>, nint> SS)
    {
        string Cycle(List<string> list, ref int index, int step)
        {
            if (list.Count == 0) { index = 0; return ""; }
            index = ((index + step) % list.Count + list.Count) % list.Count;
            return list[index];
        }
        string WhatLabel() => saveWhat switch { "Game" => "Game keyframes", "FX" => "FX keyframes", _ => "Game + FX keyframes" };

        menu.Accordion("Save keyframes", AC(() =>
        {
            menu.Info(GS(() => $"1. What to save: {WhatLabel()}"), false, null, 0f);
            menu.Horizontal(AC(() =>
            {
                menu.Button("Game", AC(() => saveWhat = "Game"));
                menu.Button("FX", AC(() => saveWhat = "FX"));
                menu.Button("Both", AC(() => saveWhat = "Both"));
            }));
            menu.Info(GS(() => $"2. Name (map: {MapName()})"), false, null, 0f);
            menu.TextInput("Name", GS(() => saveName.Length == 0 ? DefaultPresetName() : saveName), SS(v => saveName = v), "Preset name");
            menu.Button("3. Save", AC(() => { SavePresetNamed(saveWhat, saveName); saveName = ""; }));
        }), false);

        // Load / Delete are real drop-downs: one button per saved preset (the lists are read when the panel opens).
        var mine = PresetNames(MapName());
        menu.Accordion("Load keyframes", AC(() =>
        {
            if (mine.Count == 0) menu.Info(GS(() => $"No saved keyframes for {MapName()} yet."), false, null, 0f);
            foreach (var name in mine)
            {
                var n = name;
                menu.Button(n, AC(() => LoadPresetNamed(n)));
            }
        }), false);

        menu.Accordion("Rename keyframes", AC(() =>
        {
            menu.Info(GS(() => $"1. New name, 2. click the preset to rename (map: {MapName()})"), false, null, 0f);
            menu.TextInput("New name", GS(() => renameTo.Length == 0 ? "(type the new name)" : renameTo), SS(v => renameTo = v), "New name");
            foreach (var name in mine)
            {
                var n = name;
                menu.Button(n, AC(() => { RenamePreset(n, renameTo); renameTo = ""; }));
            }
        }), false);

        var all = AllPresets();
        menu.Accordion("Delete keyframes (all maps)", AC(() =>
        {
            menu.Info(GS(() => armedDelete is { } a ? $"Click again to delete: {a.Map} / {a.Name}" : "Click a preset to delete it (twice to confirm)."), false, null, 0f);
            foreach (var (map, name) in all)
            {
                var m = map; var n = name;
                menu.Button($"{m} / {n}", AC(() =>
                {
                    if (armedDelete is { } a && a.Map == m && a.Name == n) { DeletePresetNamed(m, n); armedDelete = null; }
                    else armedDelete = (m, n);
                }));
            }
        }), false);
    }
    (string Map, string Name)? armedDelete;

    /// <summary>The tab's buttons, laid out like the game's own: Add, then Copy | Paste and Duplicate | Delete.</summary>
    void TabToggle(RawFormMenu menu, Func<Func<bool>, nint> GB, Func<Action<bool>, nint> SB, string tab, IEnumerable<FxParam>? members)
    {
        var bit = Array.FindIndex(TabColors, t => t.Tab == tab);
        menu.mfh("Use at this keyframe", GB(() => Selected() is { } k && bit >= 0 && (TabMask(k.D) & (1 << bit)) != 0),
            SB(v => { if (v) AddTab(tab, members); else ClearTab(tab); }), false);
    }

    void EditButtons(RawFormMenu menu, Func<Action, nint> AC, Func<Func<string>, nint> GS, string tab, IEnumerable<FxParam>? members)
    {
        menu.Button("Add Keyframe", AC(() => AddTab(tab, members)));
        menu.Button("Copy", AC(() => CopyTab(tab)));
        menu.Button("Paste", AC(() => PasteTab(tab)));
        menu.Accordion("Duplicate", AC(() =>
        {
            menu.Button("Next Frame", AC(() => DuplicateTab(tab, false)));
            menu.Button("All", AC(() => DuplicateTab(tab, true)));
        }), false);
        menu.Button("Delete", AC(() => ClearTab(tab)));
        menu.Button("Reset values", AC(() => ResetTab(tab, members)));
    }

    /// <summary>Removes only one tab's options from the keyframe under the playhead; the keyframe disappears once it has none left.</summary>
    void ClearTab(string tab)
    {
        var k = Selected();
        if (k == null) return;
        if (SubScope(tab) is { } own)
        {
            if (SubIsTime(tab)) k.D.Tod = false;
            foreach (var label in k.D.Fx.Keys.Where(own).ToList()) k.D.Fx.Remove(label);
            previewTod = -1; previewShake = null; fxPreviewUntil = 0;
            if (TabMask(k.D) == 0) keys.Remove(k);
            SyncKeyframes(); dirty = true;
            Log($"TLFX: '{tab}/{fxScope}' removed from the effect keyframe at frame {k.Frame}");
            return;
        }
        switch (tab)
        {
            case "Weather": k.D.Tod = false; foreach (var label in k.D.Fx.Keys.Where(l => InTab(l, tab)).ToList()) k.D.Fx.Remove(label); break;
            case "Camera Shake": k.D.ShakeOn = false; k.D.Shake = 0; break;
            default:
                foreach (var label in k.D.Fx.Keys.Where(l => InTab(l, tab)).ToList()) k.D.Fx.Remove(label);
                break;
        }
        previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        if (TabMask(k.D) == 0) keys.Remove(k);
        SyncKeyframes();
        dirty = true;
        Log($"TLFX: '{tab}' removed from the effect keyframe at frame {k.Frame}");
    }

    static readonly Dictionary<string, string> CamKeyMap = new Dictionary<string, string> { ["cam_angle"] = "Angle", ["cam_dist"] = "Distance", ["cam_height"] = "Height", ["cam_aim"] = "Aim", ["cam_roll"] = "Roll", ["cam_focus"] = "Focus",
["cam_sweep"] = "Sweep", ["cam_react"] = "React", ["cam_lead"] = "Lead", ["cam_pull"] = "Pull", ["cam_shake"] = "Shake", ["cam_shakespd"] = "ShakeSpd", ["cam_shakepos"] = "ShakePos", ["cam_shakeaim"] = "ShakeAim", ["cam_shakeroll"] = "ShakeRoll", ["cam_drift"] = "Drift", ["pov_smooth"] = "PovSmooth", ["pov_stab"] = "PovStab", ["pov_boost"] = "PovBoost", ["pov_shake"] = "PovShake", ["pov_fwd"] = "PovFwd", ["pov_up"] = "PovUp", ["pov_maxpitch"] = "PovMaxPitch", ["pov_slope"] = "PovSlope", ["pov_headpitch"] = "PovHeadPitch", ["pov_headyaw"] = "PovHeadYaw", ["pov_shoulder"] = "PovShoulder", ["pov_neck"] = "PovNeck", ["pov_airstab"] = "PovAirStab" };

    /// <summary>A Follow cam / POV preset was picked: every effect keyframe that holds one of its camera numbers takes the preset's value (otherwise the keyframes' own values hide the preset).</summary>
    void OnCamPreset(Dictionary<string, float> vals)
    {
        if (!inReplay || keys.Count == 0) return;
        var n = 0;
        // On an effect keyframe (the playhead is on it): only that keyframe takes the preset, so each keyframe can have its own shot.
        // Off any keyframe: all the keyframes that hold camera values take it.
        var only = Selected();
        foreach (var k in only != null ? new[] { only } : keys.ToArray())
            foreach (var (setting, v) in vals)
                if (CamKeyMap.TryGetValue(setting, out var ck) && k.D.Fx.ContainsKey("Cam/" + ck)) { k.D.Fx["Cam/" + ck] = v; n++; }
        if (n == 0) return;
        dirty = true; SyncKeyframes();
        Log($"TLFX: camera preset written into {n} keyframe values" + (only != null ? $" (the keyframe at frame {only.Frame} only)" : " (all keyframes)"));
    }

    (long Until, bool Armed) armedClearFx;
    void DeleteAllFxKeyframes()
    {
        if (keys.Count == 0) return;
        if (!(armedClearFx.Armed && Environment.TickCount64 < armedClearFx.Until))
        {
            armedClearFx = (Environment.TickCount64 + 6000, true);
            Log($"TLFX: press again within 6 s to delete all {keys.Count} effect keyframes");
            return;
        }
        armedClearFx = (0, false);
        keys.Clear(); SyncKeyframes();
        dirty = true; previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        Log("TLFX: all effect keyframes deleted");
    }

    void DeleteHere()
    {
        var k = Selected();
        if (k == null && keys.Count > 0)   // the playhead is not exactly on it: the nearest effects keyframe
            k = keys.OrderBy(o => Math.Abs(o.Frame - curFrame)).First();
        if (k == null) { Log("TLFX: no effects keyframe to delete"); return; }
        keys.Remove(k);
        SyncKeyframes();
        dirty = true; previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        Log($"TLFX: effect keyframe at frame {k.Frame} deleted");
    }

    // ================= evaluation =================

    float curFrame;
    float CurFrame => curFrame;

    /// <summary>Value of a sky option (sun direction / height, moon phase) at the playhead, blended between the keyframes that have it.</summary>
    float? EvalSky(string label)
    {
        var k = ordered.Where(o => o.D.Fx.ContainsKey(label)).ToArray();
        if (k.Length == 0) return null;
        var f = CurFrame;
        if (f < k[0].Frame) return null;
        if (label is "Cam/FollowOn" or "Cam/PovOn" or "Cam/DroneOn" or "Cam/Mode" or "Pad/Show" or "Pad/Theme" or "Pad/Pos" || label.StartsWith("Photo/"))
        {
            // The on / off switches of the cameras are not blended: the value holds from a keyframe until the next one.
            // (Every other camera value, FOV, distance, angle... is blended smoothly between keyframes, like the effects.)
            var held = k[0].D.Fx[label];
            foreach (var kk in k) { if (kk.Frame <= f) held = kk.D.Fx[label]; else break; }
            return held;
        }
        if (k.Length == 1 || f >= k[^1].Frame) return k[^1].D.Fx[label];
        for (var i = 0; i < k.Length - 1; i++)
        {
            if (f > k[i + 1].Frame) continue;
            var span = k[i + 1].Frame - k[i].Frame;
            var u = span <= 0 ? 1 : (f - k[i].Frame) / span;
            if (Smooth) u = u * u * (3 - 2 * u);
            return k[i].D.Fx[label] + (k[i + 1].D.Fx[label] - k[i].D.Fx[label]) * u;
        }
        return k[^1].D.Fx[label];
    }

    // ================= replay camera as keyframes =================

    /// <summary>Gives the keyframe the full set of camera values (so they blend with the neighbouring keyframes).</summary>
    void EnsureCam(FxKey k, string tab)
    {
        if (HankModPack.ReplayCameraMod.Instance is not { } rc) return;
        foreach (var (l, v) in rc.CameraSnapshot())
        {
            if (!InTab(l, tab) || k.D.Fx.ContainsKey(l)) continue;
            k.D.Fx[l] = l is "Cam/FollowOn" or "Cam/PovOn" ? 1 : EvalSky(l) ?? v;
        }
        dirty = true;
    }

    /// <summary>A camera value at the playhead: blended between the keyframes that have it, null when the clip has none (then the setting applies).</summary>
    public static float? CameraKey(string label) => current is { Enabled: true, inReplay: true } ? current.EvalSky(label) : null;

    /// <summary>The camera mode at the playhead (0 off, 1 follow cam, 2 POV): the last keyframe before the playhead, no blending.</summary>
    public static int? CameraModeKey() => current is { Enabled: true, inReplay: true } ? current.EvalCamMode() : null;

    /// <summary>The Time Scale keyed in the replay's own (game) keyframes at the playhead: null when none is keyed (before the first one too), the last value after the last one.</summary>
    public static float? GameTimeScaleKey() => current is { Enabled: true, inReplay: true } ? current.EvalGameTimeScale() : null;

    List<(float F, float V)>? tsPts; long tsScanAt;
    float? EvalGameTimeScale()
    {
        var now = Environment.TickCount64;
        if (tsPts == null || now - tsScanAt > 250)
        {
            tsScanAt = now;
            try { tsPts = GameKeyframes().Where(k => (k.bdmo || MathF.Abs(k.bdmn - 1f) > 0.001f) && k.bdmn > 0.001f).Select(k => ((float)k.bdme, k.bdmn)).OrderBy(t => t.Item1).ToList(); }
            catch { tsPts = new(); }
        }
        if (tsPts.Count == 0) return null;
        var f = CurFrame;
        if (f < tsPts[0].F) return null;
        for (var i = 0; i < tsPts.Count - 1; i++)
        {
            var (f0, v0) = tsPts[i]; var (f1, v1) = tsPts[i + 1];
            if (f >= f0 && f <= f1) return f1 > f0 ? v0 + (v1 - v0) * (f - f0) / (f1 - f0) : v1;
        }
        return tsPts[^1].V;
    }

    int? EvalCamMode()
    {
        // Each tab has its own on/off value (Cam/FollowOn, Cam/PovOn); "Cam/Mode" is the old shared value of earlier saves.
        var ks = ordered.Where(o => o.D.Fx.ContainsKey("Cam/FollowOn") || o.D.Fx.ContainsKey("Cam/PovOn") || o.D.Fx.ContainsKey("Cam/DroneOn") || o.D.Fx.ContainsKey("Cam/Mode")).ToArray();
        if (ks.Length == 0) return null;
        var f = CurFrame;
        if (f < ks[0].Frame) return null;
        KfData? last = null;
        foreach (var k in ks) { if (k.Frame <= f) last = k.D; else break; }
        if (last == null) return null;
        var hasP = last.Fx.TryGetValue("Cam/PovOn", out var p);
        var hasF = last.Fx.TryGetValue("Cam/FollowOn", out var fo);
        var hasD = last.Fx.TryGetValue("Cam/DroneOn", out var dro);
        if (hasP && p > 0.5f) return 2;
        if (hasF && fo > 0.5f) return 1;
        if (hasD && dro > 0.5f) return 3;
        if (hasP || hasF || hasD) return 0;   // an explicit Off wins over the old shared value
        return last.Fx.TryGetValue("Cam/Mode", out var m) ? (int)Math.Round(m) : 0;
    }

    bool skySaved; float savedSunDir, savedSunHeight, savedMoon;

    void ApplySky(Jibbers.Interop.Game.EnvironmentManager env)
    {
        var d = EvalSky(SunDir); var h = EvalSky(SunHeight); var m = EvalSky(MoonPh);
        if (d == null && h == null && m == null) { RestoreSky(env); return; }
        if (!skySaved) { skySaved = true; savedSunDir = env.sunYAngle; savedSunHeight = env.sunPeakAngle; savedMoon = env.moonPhase; Log("TLFX: taking over the sun / moon"); }
        if (d is { } dv) env.sunYAngle = dv;
        if (h is { } hv) env.sunPeakAngle = hv;
        if (m is { } mv) env.moonPhase = mv;
    }

    void RestoreSky(Jibbers.Interop.Game.EnvironmentManager env)
    {
        if (!skySaved) return;
        skySaved = false;
        env.sunYAngle = savedSunDir; env.sunPeakAngle = savedSunHeight; env.moonPhase = savedMoon;
        Log("TLFX: gave the sun / moon back");
    }

    float? EvalTod()
    {
        var k = ordered.Where(o => o.D.Tod).ToArray();
        if (k.Length == 0) return null;
        var f = CurFrame;
        if (f < k[0].Frame) return null;                       // like the game's keyframes: nothing happens before the first one
        if (k.Length == 1 || f >= k[^1].Frame) return k[^1].D.TodVal;
        for (var i = 0; i < k.Length - 1; i++)
        {
            if (f > k[i + 1].Frame) continue;
            var span = k[i + 1].Frame - k[i].Frame;
            var u = span <= 0 ? 1 : (f - k[i].Frame) / span;
            if (Smooth) u = u * u * (3 - 2 * u);
            return k[i].D.TodVal + (k[i + 1].D.TodVal - k[i].D.TodVal) * u;
        }
        return k[^1].D.TodVal;
    }

    struct Shk { public float Amp, Hz, Rot, Pos, Roll, Smooth; }

    static Shk FromData(KfData d) => new() { Amp = d.Shake, Hz = d.Hz, Rot = d.RotPct / 100f, Pos = d.PosPct / 100f, Roll = d.RollPct / 100f, Smooth = d.Smoothness / 100f };

    static Shk Lerp(Shk a, Shk b, float u) => new()
    {
        Amp = a.Amp + (b.Amp - a.Amp) * u, Hz = a.Hz + (b.Hz - a.Hz) * u, Rot = a.Rot + (b.Rot - a.Rot) * u,
        Pos = a.Pos + (b.Pos - a.Pos) * u, Roll = a.Roll + (b.Roll - a.Roll) * u, Smooth = a.Smooth + (b.Smooth - a.Smooth) * u,
    };

    Shk EvalShake()
    {
        if (previewShake != null && Unity.Time < previewUntil) return FromData(previewShake);
        var k = ordered.Where(o => o.D.ShakeOn).ToArray();
        if (k.Length == 0) return default;
        var f = CurFrame;
        if (f < k[0].Frame) return default;
        if (k.Length == 1 || f >= k[^1].Frame) return FromData(k[^1].D);
        for (var i = 0; i < k.Length - 1; i++)
        {
            if (f > k[i + 1].Frame) continue;
            var span = k[i + 1].Frame - k[i].Frame;
            var u = span <= 0 ? 1 : (f - k[i].Frame) / span;
            return Lerp(FromData(k[i].D), FromData(k[i + 1].D), u);
        }
        return default;
    }



    float nextSunLog;

    /// <summary>
    /// The game positions the sun from time of day every frame, so the sun light itself is turned after the game's update:
    /// its yaw becomes the keyed Sun direction, its elevation is scaled by keyed height / original peak height.
    /// </summary>
    unsafe void ApplySunLight()
    {
        if (!inReplay || !Enabled) return;
        var d = EvalSky(SunDir); var h = EvalSky(SunHeight);
        if (d == null && h == null) return;
        if (EnvManager.First() is not { } e) return;
        var env = e.Raw;
        var light = env.bail.Ptr;
        if (light == 0 || Unity.IsNull(light)) return;
        var tr = Unity.Transform(light);
        var euler = Unity.Call<Vector3>(tr, "get_eulerAngles");
        var before = euler;
        if (d is { } dv) euler.Y = dv;
        if (h is { } hv && skySaved && Math.Abs(savedSunHeight) > 0.5f)
        {
            var x = euler.X > 180f ? euler.X - 360f : euler.X;
            x *= hv / savedSunHeight;
            euler.X = x < 0 ? x + 360f : x;
        }
        Unity.Call(tr, "set_eulerAngles", (nint)(&euler));
        if (Unity.Time > nextSunLog)
        {
            nextSunLog = Unity.Time + 3f;
            Log($"TLFX: sun: fields yaw={env.sunYAngle:0.#} peak={env.sunPeakAngle:0.#} (original {savedSunDir:0.#}/{savedSunHeight:0.#}); light euler {before.X:0.#},{before.Y:0.#} -> {euler.X:0.#},{euler.Y:0.#}");
        }
    }



    // ================= the play cameras, in the in-game camera menu (F3) =================

    readonly HashSet<string> playTitlesLogged = new();
    readonly Dictionary<nint, float> playInjectedAt = new();

    /// <summary>
    /// Outside the replay: only writes the title of each menu the game opens to the log (so the F3 camera menu can be identified).
    /// It does NOT touch the menus: their pointers can outlive the scene, and reading one crashed the game while a map was loading.
    /// The play camera tabs (<see cref="AddPlayCameraRows"/>) stay switched off until the menu to put them in is known; the camera editor
    /// (D-pad down + Share) replaces them.
    /// </summary>
    void InjectPlayMenus()
    {
        if (inReplay || menuTitle.Count == 0) return;
        foreach (var title in menuTitle.Values.ToList())
            if (playTitlesLogged.Add(title)) Log($"TLFX: menu '{title}' opened while playing");
    }



    void AddPlayCameraRows(nint menuPtr, string where)
    {
        InitDelegateClasses();
        var pc = HankModPack.PlayCamerasMod.Instance!;
        var menu = new RawFormMenu(menuPtr);
        var getF = (nint)(delegate* unmanaged<nint, nint, float>)&GetF;
        var getB = (nint)(delegate* unmanaged<nint, nint, byte>)&GetB;
        var getS = (nint)(delegate* unmanaged<nint, nint, nint>)&GetS;
        var setF = (nint)(delegate* unmanaged<nint, float, nint, void>)&SetF;
        var setB = (nint)(delegate* unmanaged<nint, byte, nint, void>)&SetB;
        var runAct = (nint)(delegate* unmanaged<nint, nint, void>)&RunAct;
        nint GF(Func<float> g) => MakeDelegate(funcFloat!.Value, getF, new Binding { GetF = g });
        nint SF(Action<float> s) => MakeDelegate(actionFloat!.Value, setF, new Binding { SetF = s });
        nint GB(Func<bool> g) => MakeDelegate(funcBool!.Value, getB, new Binding { GetB = g });
        nint SB(Action<bool> s) => MakeDelegate(actionBool!.Value, setB, new Binding { SetB = s });
        nint GS(Func<string> g) => MakeDelegate(funcString!.Value, getS, new Binding { GetS = g });
        nint AC(Action a) => MakeDelegate(actionPlain!.Value, runAct, new Binding { Act = a });
        void Put(string key, System.Text.Json.Nodes.JsonNode v) { try { pc.SetSetting(key, v); } catch (Exception e) { LogOnce("play-set", e); } }

        menu.Header("Hank Mod Pack: play cameras");
        menu.Info(GS(() => $"Camera in use: {pc.CurrentName}. Opening a tab switches to that camera; every change is live."), false, null, 0f);
        menu.mfh("Game camera (no play camera)", GB(() => pc.CurrentName == "Game camera"), SB(v => { if (v) pc.Select("Game camera"); }), false);

        foreach (var (cam, section) in new[] { ("POV", "POV"), ("Follow cam", "Follow cam"), ("Drone", "Drone") })
        {
            menu.Accordion($"Camera: {cam}", AC(() =>
            {
                // Opening the tab shows this camera in the game while its settings are edited (not while the menu is still being built).
                if (playInjectedAt.TryGetValue(menuPtr, out var at) && Unity.Time - at > 0.5f && pc.CurrentName != cam)
                {
                    pc.Select(cam);
                    Log($"TLFX: play camera tab opened: {cam}");
                }
                menu.mfh($"Use the {cam} camera", GB(() => pc.CurrentName == cam), SB(v => pc.Select(v ? cam : "Game camera")), false);
                foreach (var st in pc.Settings.Where(x => x.Section == section).ToList())
                {
                    var s = st;
                    switch (s.Kind)
                    {
                        case SettingKind.Toggle:
                            menu.mfh(s.Label, GB(() => pc.GetBool(s.Key)), SB(v => Put(s.Key, System.Text.Json.Nodes.JsonValue.Create(v)!)), false);
                            break;
                        case SettingKind.Slider:
                            var dec = s.Step >= 1 ? 0 : s.Step >= 0.1 ? 1 : 2;
                            menu.Slider(s.Label, (float)s.Min, (float)s.Max, GF(() => (float)pc.GetDouble(s.Key)), SF(v => Put(s.Key, System.Text.Json.Nodes.JsonValue.Create((double)v)!)), (float)Math.Max(s.Step, 0.0001), dec);
                            break;
                    }
                }
            }), false);
        }
        Log($"TLFX: play camera tabs added to the menu '{where}'");
    }

    // ================= Alpine Vision: live controls for the other mod =================

    // Alpine Vision settings changed during a replay (window or keyframe panel): the value it had before, put back when the replay ends.
    readonly Dictionary<string, System.Text.Json.Nodes.JsonNode> alpOrig = new();
    JibbersMod? alpMod;
    readonly HankModPack.BackgroundActions alpineChanges = new();

    void RememberAlp(JibbersMod mod, string key)
    {
        try
        {
            if (alpOrig.ContainsKey(key)) return;
            var s = mod.Settings.FirstOrDefault(x => x.Key == key);
            if (s == null) return;
            alpMod = mod;
            alpOrig[key] = s.Kind switch
            {
                SettingKind.Toggle => System.Text.Json.Nodes.JsonValue.Create(mod.GetBool(key))!,
                SettingKind.Slider => System.Text.Json.Nodes.JsonValue.Create(mod.GetDouble(key))!,
                _ => System.Text.Json.Nodes.JsonValue.Create(mod.GetString(key))!,
            };
        }
        catch (Exception e) { LogOnce("alpine-remember", e); }
    }

    void RestoreAlp()
    {
        if (alpOrig.Count == 0 || alpMod == null) return;
        var mod = alpMod; var list = alpOrig.ToList(); alpOrig.Clear();
        // SetSetting waits for the main thread, which is this one: sent from another thread.
        alpineChanges.Enqueue(() => { foreach (var (k, v) in list) { try { mod.SetSetting(k, v); } catch (Exception e) { LogOnce("alpine-restore", e); } } });
    }

    /// <summary>The Alpine Vision mod, if the player has it (found through the loader's list of mods).</summary>
    static JibbersMod? FindMod(string id)
    {
        try
        {
            var ctx = typeof(JibbersMod).Assembly.GetType("Jibbers.Sdk.ModContext");
            var all = ctx?.GetMethod("All", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null) as IEnumerable<JibbersMod>;
            return all?.FirstOrDefault(m => m.Id == id);
        }
        catch { return null; }
    }

    /// <summary>One tab with every setting of Alpine Vision, as sliders, switches and lists, changed live.</summary>
    void AlpineRows(RawFormMenu menu, Func<Action, nint> AC, Func<Func<float>, nint> GF, Func<Action<float>, nint> SF, Func<Func<bool>, nint> GB, Func<Action<bool>, nint> SB, Func<Func<string>, nint> GS)
    {
        var mod = FindMod("alpinevision");
        if (mod == null) { menu.Info(GS(() => "Alpine Vision is not loaded."), false, null, 0f); return; }
        void Put(string key, System.Text.Json.Nodes.JsonNode v) { RememberAlp(mod, key); alpineChanges.Enqueue(() => { try { mod.SetSetting(key, v); } catch (Exception e) { LogOnce("alpine-set", e); } }); }
        foreach (var st in mod.Settings.ToList())
        {
            var s = st;
            switch (s.Kind)
            {
                case SettingKind.Toggle:
                    menu.mfh(s.Label, GB(() => mod.GetBool(s.Key)), SB(v => Put(s.Key, System.Text.Json.Nodes.JsonValue.Create(v)!)), false);
                    break;
                case SettingKind.Slider:
                    var dec = s.Step >= 1 ? 0 : s.Step >= 0.1 ? 1 : 2;
                    menu.Slider(s.Label, (float)s.Min, (float)s.Max, GF(() => (float)mod.GetDouble(s.Key)), SF(v => Put(s.Key, System.Text.Json.Nodes.JsonValue.Create((double)v)!)), (float)Math.Max(s.Step, 0.0001), dec);
                    break;
                case SettingKind.Choice:
                    menu.Accordion(s.Label, AC(() =>
                    {
                        menu.Info(GS(() => $"Now: {mod.GetString(s.Key)}"), false, null, 0f);
                        foreach (var o in s.Options)
                        {
                            var opt = o;
                            menu.Button(opt, AC(() => Put(s.Key, System.Text.Json.Nodes.JsonValue.Create(opt)!)));
                        }
                    }), false);
                    break;
            }
        }
    }

    // ================= lights: the rider's headlamp and a light on the camera =================

    string lightMode = "Off";
    string LightLabel() => lightMode == "CamLight" ? "Cam lamp on" : "Off (the game decides)";

    void SetLights(string mode)
    {
        lightMode = mode;
        nextLampPass = 0;
        Log($"TLFX: lights set to {mode}");
    }

    // ---- The game's three lamps (F3 menu > Map Lights / Head Lamp / Cam Lamp): colour, and the cam lamp switch.
    static readonly string[] LampNames = { "Map Lights", "Head Lamp", "Cam Lamp" };
    sealed class Lamp
    {
        public string Name = ""; public float R = 1, G = 1, B = 1;   // the colour shown (from the F3 menu, then ours)
        public float R0 = 1, G0 = 1, B0 = 1;                          // the colour the game had
        public bool Tinted, SwitchedOn, Was;
        public readonly List<(GameRef Ref, Color Orig)> Found = new(); public float NextScan;
        public bool Off;   // the lamp's lights are switched off (button in the Lights tab)
        public readonly Dictionary<nint, bool> OrigEn = new(), LastEn = new();
        public bool OffPending => Off || LastEn.ContainsValue(false);
        public int TintSig, ScaleSig;   // what was last written, so nothing is written (and no shadow redrawn) when nothing changed
        public readonly Dictionary<nint, (float I, float R)> OrigIR = new(); public bool Scaled;   // intensity and range each light had before the Intensity / Range options moved them
        public readonly Dictionary<nint, Color> Origs = new();   // the colour each light had before we touched it (kept when the lights are looked up again)
    }
    readonly Dictionary<string, Lamp> lamps = new();
    float nextLampPass;

    static string LightPath(nint li)
    {
        var tr = Unity.Transform(li); var path = Unity.Name(tr);
        var par = Unity.Call(tr, "get_parent");
        for (var depth = 0; depth < 4 && !Unity.IsNull(par); depth++) { path = Unity.Name(par) + "/" + path; par = Unity.Call(Unity.Transform(par), "get_parent"); }
        return path;
    }

    /// <summary>The game's lights of a lamp. Map Lights: every light of the map's objects. Head Lamp / Cam Lamp: the one light outside the map whose colour is the one the F3 menu shows.</summary>
    List<nint> LampLights(Lamp l)
    {
        if (l.Found.Count > 0 && l.Found.All(f => !Unity.IsNull(f.Ref.Target))) return l.Found.Select(f => f.Ref.Target).ToList();
        if (Unity.Time < l.NextScan) return l.Found.Where(f => !Unity.IsNull(f.Ref.Target)).Select(f => f.Ref.Target).ToList();
        l.NextScan = Unity.Time + 1.5f;
        foreach (var f in l.Found) { try { f.Ref.Dispose(); } catch { } }
        l.Found.Clear();
        var map = l.Name == "Map Lights";
        var lines = new List<string>();
        foreach (var li in Unity.FindObjects(Unity.Class("UnityEngine.Light")))
        {
            if (Unity.IsNull(li)) continue;
            Color c; string path;
            try { c = Unity.Call<Color>(li, "get_color"); path = LightPath(li); } catch { continue; }
            // Map lights: the lights of the map's objects (custom objects, or any other lamp of the scene: street lamps, mesh spots...). Never the sun, never the mod's own lamp.
            var isDirectional = false; try { isDirectional = Unity.Call<int>(li, "get_type") == 1; } catch { }
            var isMap = path.Contains("CustomObject") || (!isDirectional && !path.Contains("Hank.CamLamp") && l.Name == "Map Lights");
            // A light is never taken by colour alone for the cam lamp (the game has none in a replay: the mod makes it), and the sun (a directional light) is never a lamp.
            if (!map)
            {
                if (l.Name == "Cam Lamp") continue;
                try { if (Unity.Call<int>(li, "get_type") == 1) continue; } catch { }
            }
            if (!isMap) lines.Add($"{path} C=({c.R:0.##},{c.G:0.##},{c.B:0.##})");
            if (map ? isMap : !isMap && Math.Abs(c.R - l.R0) < 0.03f && Math.Abs(c.G - l.G0) < 0.03f && Math.Abs(c.B - l.B0) < 0.03f)
            {
                if (!l.Origs.TryGetValue(li, out var orig)) l.Origs[li] = orig = c;
                l.Found.Add((new GameRef(li), orig));
            }
        }
        if (l.Found.Count == 0) l.NextScan = Unity.Time + 8f;   // a lamp that is not in the scene is not searched for again every second (the search walks every light of the map)
        if (l.Found.Count > 0) { if (logged.Add("lamp-ok-" + l.Name + l.Found.Count)) Log($"TLFX: {l.Name}: {l.Found.Count} game light(s) found"); }
        else if (logged.Add("lamplist-" + l.Name)) Log($"TLFX: {l.Name}: no game light found; lights outside the map: " + string.Join(" || ", lines.Take(60)));
        return l.Found.Select(f => f.Ref.Target).ToList();
    }


    // ---- Input Visualizer keyframes (Pad/Show, Pad/Theme, Pad/Size, Pad/Pos): the controller overlay changes along the replay
    static IEnumerable<(string, float)> PadSnapshot()
    {
        if (HankModPack.PadOverlayMod.Instance is not { } po) yield break;
        yield return ("Pad/Show", po.ReplayShown ? 1f : 0f);
        yield return ("Pad/Theme", Math.Max(0, Array.IndexOf(HankModPack.PadOverlayMod.ColourChoices, po.ReplayColorsNow)));
        yield return ("Pad/Size", po.ReplayScaleNow);
        yield return ("Pad/Pos", Math.Max(0, Array.IndexOf(HankModPack.PadOverlayMod.PositionChoices, po.ReplayPositionNow)));
    }
    void PadWrite(string label, float v)
    {
        if (!inReplay) return;
        var k = SelOrCreate(); foreach (var (l, x) in PadSnapshot()) if (!k.D.Fx.ContainsKey(l)) k.D.Fx[l] = x;
        k.D.Fx[label] = v; dirty = true; SyncKeyframes();
    }
    // ---- Photo camera keyframes (Photo/Yaw, Pitch, Track, Focal, Side Bars, Top Bars): the camera on its tripod and the black bars change along the replay
    static IEnumerable<(string, float)> PhotoSnapshot()
    {
        var c = HankModPack.PhotoCam.Current;
        yield return ("Photo/Yaw", c?.HeadYaw ?? 0f); yield return ("Photo/Pitch", c?.HeadPitch ?? 0f); yield return ("Photo/Track", c is { CamTrack: true } ? 1f : 0f);
        yield return ("Photo/View", HankModPack.PhotoCam.Viewing ? 1f : 0f); yield return ("Photo/Cam", HankModPack.PhotoCam.Index);
        if (c != null) { yield return ("Photo/X", c.Pos.X); yield return ("Photo/Y", c.Pos.Y); yield return ("Photo/Z", c.Pos.Z); yield return ("Photo/Body", c.Yaw); }
        yield return ("Photo/Focal", HankModPack.PhotoCam.Focal); yield return ("Photo/Vig", HankModPack.PhotoCam.Vig); yield return ("Photo/VigSize", HankModPack.PhotoCam.VigSize); yield return ("Photo/VigSoft", HankModPack.PhotoCam.VigSoft); yield return ("Photo/Circle", HankModPack.PhotoCam.Circle); yield return ("Photo/CircleSoft", HankModPack.PhotoCam.CircleSoft);
        yield return ("Photo/Round", HankModPack.PhotoCam.Round); yield return ("Photo/Inset", HankModPack.PhotoCam.Inset); yield return ("Photo/Soft", HankModPack.PhotoCam.Soft); yield return ("Photo/Side Bars", HankModPack.PhotoCam.SideBars); yield return ("Photo/Top Bars", HankModPack.PhotoCam.TopBars);
    }
    void PhotoWrite(string label, float v)
    {
        if (!inReplay) return;
        var k = SelOrCreate(); foreach (var (l, x) in PhotoSnapshot()) if (!k.D.Fx.ContainsKey(l)) k.D.Fx[l] = x;
        k.D.Fx[label] = v; dirty = true; SyncKeyframes();
        if (label is "Photo/Side Bars" or "Photo/Top Bars" or "Photo/Vig" or "Photo/VigSize" or "Photo/VigSoft" or "Photo/Circle" or "Photo/CircleSoft") { try { MirrorFisheyeToGame(); } catch (Exception e) { LogOnce("fishmirror", e); } }
    }
    /// <summary>The exported video is drawn by the game, which does not see the mod's own overlays: the bars, the vignette and the round contour are also put on the game's own effects (Stylize), as keyframe values, so the export has them.</summary>
    void MirrorFisheyeToGame()
    {
        if (!HankModPack.PhotoCam.MirrorGame) return;
        var pc = HankModPack.PhotoCam.Vig; void G(string label, float v) { if (FxBy(label) is { } q) { var vv = Math.Clamp(v, q.Min, q.Max); if (q.IsInt) vv = MathF.Round(vv); FxSetKey(q, vv); } }
        var sb = HankModPack.PhotoCam.SideBars; var tb = HankModPack.PhotoCam.TopBars;
        G("Stylize/Vertical Bands", sb); G("Stylize/Horizontal Bands", tb); G("Stylize/Frame Bars", sb + tb > 0.001f ? 1f : 0f);
        var c = HankModPack.PhotoCam.Circle; var outer = Math.Clamp(c / 160f, 0.05f, 1f);
        G("Stylize/Circular", c > 0.1f ? 1f : 0f); if (c > 0.1f) { G("Stylize/Outer Ring", outer); G("Stylize/Inner Ring", outer * (1f - Math.Clamp(HankModPack.PhotoCam.CircleSoft / 100f, 0f, 1f) * 0.9f)); }
        G("Stylize/Vignette", pc > 0.1f ? 1f : 0f); if (pc > 0.1f) G("Stylize/Vignette Fade", pc / 100f);
    }
    int photoViewKey = -1, photoSeg = int.MinValue;
    void PhotoEval()
    {
        if (!inReplay) return;
        // the keyed values are applied when the playhead enters a keyframe's stretch, not every frame: between two keyframes the camera can be turned by hand
        var f0 = CurFrame; var seg = -1; foreach (var o in ordered) if (o.Frame <= f0 && o.D.Fx.Keys.Any(l => l.StartsWith("Photo/"))) seg = o.Frame;
         var enter = seg != photoSeg; photoSeg = seg;
        if (enter && EvalSky("Photo/Cam") is { } ci) HankModPack.PhotoCam.Index = (int)Math.Round(ci);
        var c = HankModPack.PhotoCam.Current;
        if (enter && c != null && EvalSky("Photo/X") is { } px && EvalSky("Photo/Y") is { } py && EvalSky("Photo/Z") is { } pz)
        {
            var by = EvalSky("Photo/Body") ?? c.Yaw;
            if (Math.Abs(c.Pos.X - px) + Math.Abs(c.Pos.Y - py) + Math.Abs(c.Pos.Z - pz) + Math.Abs(c.Yaw - by) > 0.001f)
            { c.Pos = new Vector3(px, py, pz); c.Yaw = by; try { HankModPack.CustomObjectsStore.Update(c); } catch (Exception e) { LogOnce("photopos", e); } }
        }
        // the view: from a keyframe to the next one the value is held, and it changes at once (a cut) at the next keyframe that has another
        if (EvalSky("Photo/View") is { } vw)
        {
            var want = vw > 0.5f;
            if (photoViewKey != (want ? 1 : 0))
            {
                photoViewKey = want ? 1 : 0;
                if (HankModPack.ReplayCameraMod.Instance is { } rc && want != HankModPack.PhotoCam.Viewing) { if (want && c == null) { } else rc.SetMode(want ? "Camera view" : "Off"); }
            }
        }
        else photoViewKey = -1;
        if (enter && c != null && EvalSky("Photo/Track") is { } tr) c.CamTrack = tr > 0.5f;
        if (enter && c != null && !c.CamTrack)
        {
            if (EvalSky("Photo/Yaw") is { } yw) c.HeadYaw = yw;
            if (EvalSky("Photo/Pitch") is { } pt) c.HeadPitch = pt;
        }
        if (enter && EvalSky("Photo/Focal") is { } fo) HankModPack.PhotoCam.Focal = fo;
        if (enter && EvalSky("Photo/Vig") is { } vg) HankModPack.PhotoCam.Vig = vg;
        if (enter && EvalSky("Photo/VigSize") is { } vz) HankModPack.PhotoCam.VigSize = vz;
        if (enter && EvalSky("Photo/VigSoft") is { } vs) HankModPack.PhotoCam.VigSoft = vs;
        if (enter && EvalSky("Photo/Circle") is { } ci2) HankModPack.PhotoCam.Circle = ci2;
        if (enter && EvalSky("Photo/CircleSoft") is { } cs2) HankModPack.PhotoCam.CircleSoft = cs2;
        if (enter && EvalSky("Photo/Round") is { } rd) HankModPack.PhotoCam.Round = rd;
        if (enter && EvalSky("Photo/Inset") is { } ins) HankModPack.PhotoCam.Inset = ins;
        if (enter && EvalSky("Photo/Soft") is { } sf) HankModPack.PhotoCam.Soft = sf;
        if (enter && EvalSky("Photo/Side Bars") is { } sb) HankModPack.PhotoCam.SideBars = sb;
        if (enter && EvalSky("Photo/Top Bars") is { } tb) HankModPack.PhotoCam.TopBars = tb;
    }
    void PadEval()
    {
        if (!inReplay || HankModPack.PadOverlayMod.Instance is not { } po) return;
        if (EvalSky("Pad/Show") is { } sh && (sh > 0.5f) != po.ReplayShown) po.SetReplayShown(sh > 0.5f);
        var cols = HankModPack.PadOverlayMod.ColourChoices; var pos = HankModPack.PadOverlayMod.PositionChoices;
        if (EvalSky("Pad/Theme") is { } th) { var c = cols[Math.Clamp((int)Math.Round(th), 0, cols.Length - 1)]; if (c != po.ReplayColorsNow) po.SetReplayColors(c); }
        if (EvalSky("Pad/Size") is { } sz && Math.Abs(sz - po.ReplayScaleNow) > 0.01f) po.SetReplayScale(sz);
        if (EvalSky("Pad/Pos") is { } ps) { var c = pos[Math.Clamp((int)Math.Round(ps), 0, pos.Length - 1)]; if (c != po.ReplayPositionNow) po.SetReplayPosition(c); }
    }
    unsafe void ApplyLights()
    {
        try { ApplyLampValues(); } catch (Exception e) { LogOnce("lampvalues", e); }
        try { PadEval(); } catch (Exception e) { LogOnce("padeval", e); }
        try { PhotoEval(); } catch (Exception e) { LogOnce("photoeval", e); }
        try { FreeReconcile(); FreeAimTick(); } catch (Exception e) { LogOnce("freereconcile", e); }
        if (Unity.Time < nextLampPass) return;
        nextLampPass = Unity.Time + 0.25f;
        var wantCam = lightMode == "CamLight";
        EnvEnsure();
        var lampOptionMoved = envOpts.Any(e => LampNames.Contains(e.Group) && e.Group != "Cam Lamp" && (e.Label.EndsWith(" Intensity") || e.Label.EndsWith(" Range")) && LampOptionMoved(e));
        if (!wantCam && ownLamp == null && !lampOptionMoved && !lamps.Values.Any(l => l.Tinted || l.SwitchedOn || l.Scaled || l.OffPending)) return;
        foreach (var l in lamps.Values)
        {
            if (!wantCam && !l.Tinted && !l.Scaled && !l.OffPending && !lampOptionMoved && !(l.SwitchedOn && l.Name == "Cam Lamp") && !(ownLamp != null && l.Name == "Cam Lamp")) continue;
            var lights = LampLights(l);
            if (l.Name == "Cam Lamp" && lights.Count == 0)
            {
                // The game has no Cam Lamp light in the scene (it only keeps its settings): the lamp is made here, with the F3 menu's colour, intensity and range.
                if (wantCam) OwnCamLamp(l); else DropOwnCamLamp();
                continue;
            }
            if (lights.Count == 0) continue;
            if (l.Name == "Cam Lamp")
            {
                var li = lights[0];
                if (wantCam) { if (!l.SwitchedOn) { l.Was = Unity.Call<byte>(li, "get_enabled") != 0; l.SwitchedOn = true; } var on = (byte)1; Unity.Call(li, "set_enabled", (nint)(&on)); }
                else if (l.SwitchedOn) { var was = (byte)(l.Was ? 1 : 0); Unity.Call(li, "set_enabled", (nint)(&was)); l.SwitchedOn = false; }
            }
            ApplyLampOff(l);
            ScaleLampLights(l);
            if (!l.Tinted) continue;
            // Map lights keep their own differences: each one is scaled by (chosen colour / the colour the game showed).
            var tintSig = HashCode.Combine(l.R, l.G, l.B, l.Found.Count, lights.Count);
            if (tintSig == l.TintSig) continue;
            l.TintSig = tintSig;
            var fr = l.R0 > 0.001f ? l.R / l.R0 : l.R; var fg = l.G0 > 0.001f ? l.G / l.G0 : l.G; var fb = l.B0 > 0.001f ? l.B / l.B0 : l.B;
            foreach (var f in l.Found)
            {
                var t = f.Ref.Target; if (Unity.IsNull(t)) continue;
                var c = l.Name == "Map Lights"
                    ? new Color(Math.Clamp(f.Orig.R * fr, 0, 1), Math.Clamp(f.Orig.G * fg, 0, 1), Math.Clamp(f.Orig.B * fb, 0, 1), f.Orig.A)
                    : new Color(l.R, l.G, l.B, f.Orig.A <= 0 ? 1f : f.Orig.A);
                Unity.Call(t, "set_color", (nint)(&c));
            }
        }
    }

    /// <summary>Switch of a lamp's game lights: lights are only written when the state changes.</summary>
    unsafe void ApplyLampOff(Lamp l)
    {
        foreach (var f in l.Found)
        {
            var li = f.Ref.Target; if (Unity.IsNull(li)) continue;
            try
            {
                if (!l.OrigEn.TryGetValue(li, out var orig)) l.OrigEn[li] = orig = Unity.Call<byte>(li, "get_enabled") != 0;
                var want = l.Off ? false : orig;
                if (l.LastEn.TryGetValue(li, out var last) && last == want) continue;
                if (!l.LastEn.ContainsKey(li) && !l.Off) { l.LastEn[li] = want; continue; }
                var b = (byte)(want ? 1 : 0); Unity.Call(li, "set_enabled", (nint)(&b)); l.LastEn[li] = want;
            }
            catch (Exception ex) { LogOnce("lampoff", ex); }
        }
    }
    void SetLampOff(string name, bool off)
    {
        if (!lamps.TryGetValue(name, out var l)) return;
        l.Off = off; nextLampPass = 0; Log($"TLFX: {name} switched {(off ? "off" : "on")}");
    }

    bool LampOptionMoved(EnvParam e) { try { return Math.Abs(EnvRead(e) - e.Def) > 1e-3f; } catch { return false; } }

    /// <summary>The Intensity / Range options of a lamp: the game's lights follow them even when the game only applies them in its own camera (each light = what it had x chosen value / value the game had).</summary>
    unsafe void ScaleLampLights(Lamp l)
    {
        var ei = envOpts.FirstOrDefault(x => x.Label == l.Name + " Intensity");
        var er = envOpts.FirstOrDefault(x => x.Label == l.Name + " Range");
        if (ei == null && er == null) return;
        float ci = 0, cr = 0;
        try { if (ei != null) ci = EnvRead(ei); if (er != null) cr = EnvRead(er); } catch { return; }
        var moved = (ei != null && Math.Abs(ci - ei.Def) > 1e-3f) || (er != null && Math.Abs(cr - er.Def) > 1e-3f);
        if (!moved && !l.Scaled) return;
        var scaleSig = HashCode.Combine(ci, cr, l.Found.Count);
        if (scaleSig == l.ScaleSig) return;
        l.ScaleSig = scaleSig;
        foreach (var f in l.Found)
        {
            var li = f.Ref.Target; if (Unity.IsNull(li)) continue;
            try
            {
                if (!l.OrigIR.TryGetValue(li, out var o)) l.OrigIR[li] = o = (Unity.Call<float>(li, "get_intensity"), Unity.Call<float>(li, "get_range"));
                if (ei != null && ei.Def > 1e-3f) { var v = o.I * ci / ei.Def; Unity.Call(li, "set_intensity", (nint)(&v)); }
                if (er != null && er.Def > 1e-3f && l.Name != "Map Lights") { var v = o.R * cr / er.Def; Unity.Call(li, "set_range", (nint)(&v)); }
            }
            catch (Exception ex) { LogOnce("lampscale", ex); }
        }
        if (logged.Add($"lampscale-{l.Name}")) Log($"TLFX: {l.Name}: intensity {ci:0.##} (game had {ei?.Def:0.##}), range {cr:0.##} (game had {er?.Def:0.##}) applied to {l.Found.Count} light(s)");
        l.Scaled = moved;
    }

    float EnvValue(string label) { var e = envOpts.FirstOrDefault(x => x.Label == label); if (e == null) return float.NaN; try { return EnvRead(e); } catch { return float.NaN; } }

    // ---- The cam lamp made by the mod is a spotlight with its own settings, all keyframable ("Lamp/<name>"): intensity, range, beam width and edge softness.
    static readonly (string Key, string Name, float Min, float Max, float Def, float Step, int Dec)[] LampParams =
    {
        ("Intensity", "Intensity", 0f, 500f, 4f, 0.5f, 1),
        ("Range", "Range (m)", 5f, 3000f, 80f, 5f, 0),
        ("Beam", "Beam width (deg)", 3f, 170f, 100f, 1f, 0),
        ("Soft", "Edge softness", 0f, 1f, 0.2f, 0.02f, 2),
        ("OffX", "Side offset (m)", -20f, 20f, 0.6f, 0.1f, 1),
        ("OffY", "Height offset (m)", -20f, 40f, 0.8f, 0.1f, 1),
        ("Aim", "Aim distance (m, 0 = auto: what is at the screen centre)", 0f, 2000f, 0f, 5f, 0),
        ("Lag", "Follow lag (0 = rigid)", 0f, 1f, 0.4f, 0.05f, 2),
        ("Sway", "Hand sway (deg)", 0f, 30f, 0.6f, 0.1f, 1),
        ("SwaySpd", "Sway speed", 0.2f, 5f, 1f, 0.1f, 1),
        ("OffZ", "Forward offset (m)", -20f, 40f, 0f, 0.1f, 1),
        ("AimYaw", "Aim left / right (deg)", -90f, 90f, 0f, 1f, 0),
        ("AimPitch", "Aim up / down (deg)", -90f, 90f, 0f, 1f, 0),
        ("Blink", "Blink rate (Hz, 0 = steady)", 0f, 20f, 0f, 0.1f, 1),
        ("BlinkOn", "Blink: on-time (%)", 5f, 95f, 50f, 5f, 0),
    };
    // Lenses / lamp types: optical type (0 spot, 2 point), intensity, range, beam width, softness, colour.
    internal static readonly (string Name, int Type, float I, float R, float B, float S, float Cr, float Cg, float Cb, float Ox, float Oy)[] LampPresets =
    {
        ("Work lamp (wide)", 0, 4f, 80f, 100f, 0.2f, 1f, 1f, 1f, 0.6f, 0.8f),
        ("Flashlight", 0, 8f, 60f, 35f, 0.3f, 1f, 0.95f, 0.8f, 0.35f, -0.25f),
        ("Car headlight", 0, 10f, 120f, 55f, 0.35f, 1f, 0.97f, 0.85f, 0.8f, -0.6f),
        ("Spotlight", 0, 20f, 250f, 20f, 0.15f, 1f, 1f, 1f, 1.5f, 1.5f),
        ("Stage spot (cool)", 0, 25f, 300f, 14f, 0.1f, 0.8f, 0.9f, 1f, 3f, 4f),
        ("Helicopter searchlight", 0, 60f, 800f, 10f, 0.1f, 0.95f, 0.97f, 1f, 2f, 6f),
        ("Long-range spot", 0, 150f, 2000f, 5f, 0.05f, 1f, 1f, 1f, 1f, 2f),
        ("Flood (stadium)", 0, 40f, 400f, 150f, 0.5f, 1f, 1f, 0.95f, 0f, 8f),
        ("Bulb (all around)", 2, 4f, 40f, 100f, 0f, 1f, 0.9f, 0.7f, 0f, 1.5f),
        ("Lantern (warm, all around)", 2, 2.5f, 25f, 100f, 0f, 1f, 0.7f, 0.35f, 0.5f, 0.3f),
    };
    int lampType, lampShadows = 2;   // 0 spot / 2 point; shadows 0 off, 1 hard, 2 soft
    static readonly string[] ShadowNames = { "Off", "Hard", "Soft" };
    readonly Dictionary<string, float> lampBase = new();
    int lampPresetIdx;
    static string LampLabel(string key) => "Lamp/" + key;
    float LampLive(string key)
    {
        var p = LampParams.First(x => x.Key == key);
        return EvalSky(LampLabel(key)) ?? (lampBase.TryGetValue(key, out var b) ? b : p.Def);
    }
    float LampShown(string key) => Selected() is { } k && k.D.Fx.TryGetValue(LampLabel(key), out var kv) ? kv : LampLive(key);
    void LampSet(string key, float v)
    {
        var p = LampParams.First(x => x.Key == key);
        v = Math.Clamp(v, p.Min, p.Max);
        lampBase[key] = v;
        var k = SelOrCreate(); k.D.Fx[LampLabel(key)] = v; dirty = true; SyncKeyframes();
        nextLampPass = 0;
    }
    void LampPreset(int i)
    {
        lampPresetIdx = ((i % LampPresets.Length) + LampPresets.Length) % LampPresets.Length;
        var pr = LampPresets[lampPresetIdx];
        lampType = pr.Type;
        LampSet("Intensity", pr.I); LampSet("Range", pr.R); LampSet("Beam", pr.B); LampSet("Soft", pr.S); LampSet("OffX", pr.Ox); LampSet("OffY", pr.Oy);
        if (lamps.ContainsKey("Cam Lamp")) { SetLampColor("Cam Lamp", 0, pr.Cr); SetLampColor("Cam Lamp", 1, pr.Cg); SetLampColor("Cam Lamp", 2, pr.Cb); }
        Log($"TLFX: Cam Lamp preset: {pr.Name}");
    }

    // ---- Lenses: the pattern of the beam (a light cookie), independent of the light itself. Only spot lights show it.
    internal static readonly string[] LensNames =
    {
        "Clear (no pattern)", "Flashlight (dark centre, rings)", "Hot spot", "Rings", "Dark centre", "Window panes", "Blinds", "Star (gobo)", "Foliage (leaves)", "Barn doors (rectangle)",
    };
    int lampLens;
    static readonly Dictionary<int, nint> lensTex = new();
    static float Sm(float a, float b, float x) { var t = Math.Clamp((x - a) / (b - a), 0f, 1f); return t * t * (3 - 2 * t); }
    static float Hash2(int x, int y) { var h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
    static float VNoise(float x, float y)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y); float fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return (Hash2(xi, yi) * (1 - fx) + Hash2(xi + 1, yi) * fx) * (1 - fy) + (Hash2(xi, yi + 1) * (1 - fx) + Hash2(xi + 1, yi + 1) * fx) * fy;
    }
    static float LensValue(int lens, float u, float v)
    {
        var r = (float)Math.Sqrt(u * u + v * v); var th = (float)Math.Atan2(v, u);
        float edge = 1f - Sm(0.86f, 1f, r), val;
        switch (lens)
        {
            case 1: val = 0.22f + 0.78f * (float)Math.Exp(-Math.Pow((r - 0.42f) / 0.2f, 2)) + 0.3f * (float)Math.Exp(-Math.Pow((r - 0.8f) / 0.09f, 2)); break;
            case 2: val = (float)Math.Exp(-r * r * 3.2f); edge = 1f - Sm(0.92f, 1f, r); break;
            case 3: val = 0.12f + 0.88f * (0.5f + 0.5f * (float)Math.Cos(r * Math.PI * 8)); break;
            case 4: val = 0.15f + 0.85f * Sm(0.12f, 0.55f, r); break;
            case 5: { var bar = Math.Min(Math.Abs(u), Math.Abs(v)); val = Sm(0.05f, 0.1f, bar); edge = (1f - Sm(0.8f, 0.9f, Math.Max(Math.Abs(u), Math.Abs(v)))) * (1f - Sm(0.95f, 1f, r)); break; }
            case 6: val = 0.04f + 0.96f * Sm(0.1f, 0.35f, 0.5f + 0.5f * (float)Math.Sin(v * Math.PI * 7)); break;
            case 7: val = 0.08f + 0.92f * (float)Math.Pow(0.5f + 0.5f * Math.Cos(8 * th), 3) + 0.4f * (float)Math.Exp(-r * r * 12); val = Math.Min(val, 1f); break;
            case 8: { var n = 0.6f * VNoise(u * 4 + 9, v * 4 + 3) + 0.4f * VNoise(u * 9 + 1, v * 9 + 7); val = 0.05f + 0.95f * Sm(0.38f, 0.58f, n); break; }
            case 9: { val = 1f; edge = (1f - Sm(0.82f, 0.92f, Math.Abs(u))) * (1f - Sm(0.5f, 0.6f, Math.Abs(v))); break; }
            default: return 1f;
        }
        return Math.Clamp(val * edge, 0f, 1f);
    }
    internal static nint LensTexture(int lens)
    {
        if (lens <= 0) return 0;
        if (lensTex.TryGetValue(lens, out var t) && t != 0 && !Unity.IsNull(t)) return t;
        const int N = 128; var px = new byte[N * N * 4];
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
            {
                var u = (x + 0.5f) / N * 2 - 1; var v = (y + 0.5f) / N * 2 - 1;
                var g = (byte)(LensValue(lens, u, v) * 255 + 0.5f); var i = (y * N + x) * 4;
                px[i] = g; px[i + 1] = g; px[i + 2] = g; px[i + 3] = g;
            }
        return lensTex[lens] = global::HankModPack.HudArt.MakeTexture(px, N, N);
    }
    static Il2CppMethod setCookieM; static bool setCookieReady;
    /// <summary>Puts a lens (beam pattern) on a Light component; returns an error text or null. The method is looked up with its argument type (the name alone is not found in this build).</summary>
    static string cookieIcallLog = "", cookieReadback = "";
    static unsafe nint cookieNative; static int cookieMode = -1;   // 0: (managed light, managed texture), 1: (native light pointer, managed texture), 2: both native
    /// <summary>The engine's own function behind Light.cookie (the managed method is stripped from this game): several names and calling styles are tried once.</summary>
    static unsafe bool CookieIcall(nint lightComp, nint tex)
    {
        if (cookieMode < 0)
        {
            cookieMode = -2;
            var names = new[] { "UnityEngine.Light::set_cookie", "UnityEngine.Light::set_cookie_Injected", "UnityEngine.Light::SetCookie", "UnityEngine.Light::set_cookie(UnityEngine.Texture)" };
            foreach (var n in names)
            {
                var f = Il2Cpp.ICall(n); cookieIcallLog += n + "=" + (f != 0 ? "yes" : "no") + "; ";
                if (f != 0 && cookieNative == 0) { cookieNative = f; cookieMode = n.EndsWith("_Injected") ? 1 : 0; }
            }
        }
        if (cookieNative == 0) return false;
        // "_Injected" functions take the native pointers (right after the object header) of both the light and the texture
        var self = cookieMode == 1 ? *(nint*)(lightComp + 0x10) : lightComp;
        var t = cookieMode == 1 && tex != 0 ? *(nint*)(tex + 0x10) : tex;
        ((delegate* unmanaged<nint, nint, void>)cookieNative)(self, t);
        try
        {   // read it back: is the texture really on the light?
            var g = Il2Cpp.ICall("UnityEngine.Light::get_cookie_Injected");
            if (g != 0 && cookieMode == 1) { var back = ((delegate* unmanaged<nint, nint>)g)(self); cookieReadback = $"readback {(back == t ? "same texture" : back == 0 ? "NULL" : "other texture")}"; }
            else cookieReadback = g == 0 ? "no getter" : "";
        }
        catch (Exception e) { cookieReadback = "readback failed: " + e.Message; }
        return true;
    }
    internal static string CookieModeText => setCookieM.IsNull ? "icall " + cookieMode + " " + cookieReadback + " [" + cookieIcallLog + "]" : "managed";
    internal static string? CookieSet(nint lightComp, int lens)
    {
        try
        {
            var tex = LensTexture(lens);
            if (!setCookieReady) { var lk = Il2Cpp.RequireClass("UnityEngine.CoreModule.dll", "UnityEngine.Light"); setCookieM = lk.Method("set_cookie", 1); if (setCookieM.IsNull) setCookieM = lk.Method("set_cookie", "UnityEngine.Texture"); setCookieReady = true; }
            if (!setCookieM.IsNull) { setCookieM.Invoke(lightComp, tex); return null; }
            if (CookieIcall(lightComp, tex)) return null;
            return "Light.set_cookie is not available in this build (internal calls tried: " + cookieIcallLog + ")";
        }
        catch (Exception e) { return e.ToString(); }
    }
    unsafe void ApplyCookie(nint lightComp, int lens)
    {
        var err = CookieSet(lightComp, lens);
        if (err != null) { if (logged.Add("cookie")) Log("TLFX error in cookie: " + err); }
        else if (lens > 0 && logged.Add("cookie-ok")) Log("TLFX: lens (light cookie) applied to a light (" + CookieModeText + ")");
    }

    /// <summary>The mod's cam lamp follows its settings every frame (so keyframes blend smoothly).</summary>
    float lampAppliedAim = float.NaN; int lampAppliedType = -1, lampAppliedShadows = -1, lampAppliedLens = -1; Vector3 lampAppliedPos = new(float.NaN, float.NaN, 0);
    unsafe void ApplyLampValues()
    {
        if (ownLamp == null || ownLampComp == 0 || Unity.IsNull(ownLampComp)) return;
        {   // blinking (keyframed like the other lamp settings), from the replay's clock
            var bk = LampLive("Blink"); var bon = (byte)(bk <= 0.01f || (SwayClock() * bk) % 1f < Math.Clamp(LampLive("BlinkOn"), 1f, 99f) / 100f ? 1 : 0);
            Unity.Call(ownLampComp, "set_enabled", (nint)(&bon));
        }
        var inten = LampLive("Intensity"); var range = LampLive("Range"); var beam = LampLive("Beam"); var soft = LampLive("Soft");
        var inner = beam * (1f - Math.Clamp(soft, 0f, 1f));
        // The game draws lights with the physical inverse-square law, so the range alone only cuts the light off at its end. The intensity is raised with the range
        // (relative to the 80 m reference lamp) so that a longer range really lights farther: the light at the end of the reach stays as strong as for the reference lamp.
        var unityIntensity = inten * Math.Max(0.05f, (range / 80f) * (range / 80f));
        if (lampType != lampAppliedType) { var ty = lampType; Unity.Call(ownLampComp, "set_type", (nint)(&ty)); lampAppliedType = lampType; }
        if (lampLens != lampAppliedLens || (lampType != 0 && lampAppliedLens != 0)) { ApplyCookie(ownLampComp, lampType == 0 ? lampLens : 0); lampAppliedLens = lampType == 0 ? lampLens : 0; }
        if (lampShadows != lampAppliedShadows)
        {
            var sh = lampShadows; var strength = 1f; var bias = 0.03f; var nb = 0.3f;
            Unity.Call(ownLampComp, "set_shadows", (nint)(&sh));
            try { Unity.Call(ownLampComp, "set_shadowStrength", (nint)(&strength)); } catch (Exception e) { LogOnce("lampshadow1", e); }
            try { Unity.Call(ownLampComp, "set_shadowNormalBias", (nint)(&nb)); } catch (Exception e) { LogOnce("lampshadow2", e); }
            lampAppliedShadows = lampShadows;
            LogRenderPipelineShadows();
        }
        // Away from the camera, so the shadows it casts can be seen (a light at the camera itself hides its own shadows).
        var lampPos = new Vector3(LampLive("OffX"), LampLive("OffY"), LampLive("OffZ"));
        // The lamp always aims at the centre of the screen: wherever it sits (side / height offset), it is turned toward the point straight ahead of the camera.
        var aim = LampLive("Aim"); if (aim < 1f) aim = AutoAimDistance(range);
        if (lampPos.X != lampAppliedPos.X || lampPos.Y != lampAppliedPos.Y || lampPos.Z != lampAppliedPos.Z)
        { Unity.Call(ownLamp.Transform, "set_localPosition", (nint)(&lampPos)); lampAppliedPos = lampPos; }
        // Natural movement, like the follow cam: the beam trails behind the camera's turns (Follow lag) and drifts a little like a hand-held lamp (Hand sway).
        {
            var toTarget = Math.Max(aim - lampPos.Z, 0.5f);
            var deg = (float)Math.PI / 180f;
            var aimRot = YawPitchQuat((float)Math.Atan2(-lampPos.X, toTarget) + LampLive("AimYaw") * deg, (float)Math.Atan2(lampPos.Y, Math.Sqrt(lampPos.X * lampPos.X + toTarget * toTarget)) + LampLive("AimPitch") * deg);
            var lag = Math.Clamp(LampLive("Lag"), 0f, 1f); var sway = LampLive("Sway") * (float)Math.PI / 180f;
            var local = aimRot;
            var camTr = Unity.Call(ownLamp.Transform, "get_parent");
            if (camTr != 0 && !Unity.IsNull(camTr))
            {
                var camRot = Unity.Call<Quaternion>(camTr, "get_rotation");
                var dt = Math.Clamp(Il2Cpp.Unbox<float>(Unity.CallStatic(Unity.Class("UnityEngine.Time"), "get_unscaledDeltaTime")), 0.0001f, 0.1f);
                var dot = lampSmooth.X * camRot.X + lampSmooth.Y * camRot.Y + lampSmooth.Z * camRot.Z + lampSmooth.W * camRot.W;
                if (!lampSmoothOk || Math.Abs(dot) < 0.8f) { lampSmooth = camRot; lampSmoothOk = true; }   // first frame or a cut: no lag
                else
                {
                    var speed = 60f + (2.2f - 60f) * lag;                 // fast when rigid, slow and floaty when heavy
                    var k = 1f - (float)Math.Exp(-dt * speed);
                    var sg = dot < 0 ? -1f : 1f;
                    var q = new Quaternion(lampSmooth.X + (camRot.X * sg - lampSmooth.X) * k, lampSmooth.Y + (camRot.Y * sg - lampSmooth.Y) * k,
                                           lampSmooth.Z + (camRot.Z * sg - lampSmooth.Z) * k, lampSmooth.W + (camRot.W * sg - lampSmooth.W) * k);
                    var n = (float)Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
                    lampSmooth = new Quaternion(q.X / n, q.Y / n, q.Z / n, q.W / n);
                }
                local = Mul(Inv(camRot), lampSmooth); local = Mul(local, aimRot);
            }
            if (sway > 0.0001f)
            {
                var t = (float)(Environment.TickCount64 % 600000) / 1000f * LampLive("SwaySpd");
                var sy = sway * (0.6f * (float)Math.Sin(t * 1.3f) + 0.4f * (float)Math.Sin(t * 2.9f + 1f));
                var sp = sway * (0.6f * (float)Math.Sin(t * 1.7f + 2f) + 0.4f * (float)Math.Sin(t * 3.3f));
                local = Mul(local, YawPitchQuat(sy, sp));
            }
            Unity.Call(ownLamp.Transform, "set_localRotation", (nint)(&local));
            lampAppliedAim = aim;
        }
        Unity.Call(ownLampComp, "set_intensity", (nint)(&unityIntensity));
        Unity.Call(ownLampComp, "set_range", (nint)(&range));
        Unity.Call(ownLampComp, "set_spotAngle", (nint)(&beam));
        try { Unity.Call(ownLampComp, "set_innerSpotAngle", (nint)(&inner)); } catch (Exception e) { LogOnce("lampinner", e); }
        var state = $"{inten:0.#}/{range:0}/{beam:0}/{soft:0.##}/{lampType}/{lampShadows}/{lampPos.X:0.#}/{lampPos.Y:0.#}";
        if (state != ownLampState) { ownLampState = state; Log($"TLFX: Cam Lamp (made by the mod): {(lampType == 2 ? "point" : "spot")}, intensity {inten:0.#} (x{unityIntensity / Math.Max(inten, 0.001f):0.##} for the range = {unityIntensity:0.#}), range {range:0}, beam {beam:0} deg, softness {soft:0.##}, offset side {lampPos.X:0.#} m / up {lampPos.Y:0.#} m, shadows {ShadowNames[Math.Clamp(lampShadows, 0, 2)]}"); }
    }

    // Auto aim: how far the thing at the centre of the screen is (a ray from the camera along its view), so the lamp, wherever it sits, points exactly at it.
    Il2CppMethod aimRay; bool aimRayInit; float aimSmooth = float.NaN; int aimFrame;
    unsafe float AutoAimDistance(float range)
    {
        var fallback = Math.Clamp(range * 0.5f, 8f, 400f);
        if (++aimFrame % 2 != 0 && !float.IsNaN(aimSmooth)) return aimSmooth;
        float hitD = fallback;
        try
        {
            var camTr = Unity.Call(ownLamp!.Transform, "get_parent");
            if (!aimRayInit) { aimRay = Il2Cpp.RequireClass("UnityEngine.PhysicsModule.dll", "UnityEngine.Physics").Method("Raycast", "UnityEngine.Vector3", "UnityEngine.Vector3", "UnityEngine.RaycastHit&", "System.Single", "System.Int32", "UnityEngine.QueryTriggerInteraction"); aimRayInit = true; }
            var hitCls = Il2Cpp.RequireClass("UnityEngine.PhysicsModule.dll", "UnityEngine.RaycastHit");
            if (camTr != 0 && !aimRay.IsNull && hitCls.ValueSize is > 0 and <= 512)
            {
                var o = Unity.Call<Vector3>(camTr, "get_position"); var d = Unity.Call<Vector3>(camTr, "get_forward");
                var buf = stackalloc byte[512]; new Span<byte>(buf, 512).Clear();
                var len = 1500f; var mask = -5; var trig = 1;
                var r = aimRay.Invoke(0, (nint)(&o), (nint)(&d), (nint)buf, (nint)(&len), (nint)(&mask), (nint)(&trig));
                if (r != 0 && Il2Cpp.Unbox<bool>(r))
                {
                    var dm = hitCls.Method("get_distance", 0);
                    var dist = dm.Invoke<float>((nint)buf);
                    if (float.IsFinite(dist) && dist > 0.3f) hitD = Math.Min(dist, 1500f);
                }
            }
        }
        catch (Exception e) { LogOnce("autoaim", e); }
        if (float.IsNaN(aimSmooth)) aimSmooth = hitD;
        else aimSmooth += (hitD - aimSmooth) * 0.25f;   // no jumps when the ray crosses an edge
        return Math.Max(aimSmooth, 1f);
    }

    Quaternion lampSmooth; bool lampSmoothOk;
    static Quaternion YawPitchQuat(float yaw, float pitch)
    {
        float cy = (float)Math.Cos(yaw / 2), sy = (float)Math.Sin(yaw / 2), cp = (float)Math.Cos(pitch / 2), sp = (float)Math.Sin(pitch / 2);
        return new Quaternion(cy * sp, sy * cp, -sy * sp, cy * cp);
    }

    // ---- Free lights: lamps placed in the world at the camera's position, aiming where the camera looks. They are not tied to the camera or to the replay frame,
    // so changing frame or moving through the slow motion does not move them.
    sealed class FreeLight { public float Bk, Bd = 50f; public bool Blinking; public bool Sdr; public int Dt, Lm, LBuilt = -1; public float Ls = 1f; public float LTint; public OwnedGameObject? LBody, LStand; public int ModelLayer = -1; public int Id, Frame; public OwnedGameObject? Go; public nint Comp; public int Type, Shadows = 2, Lens, LensApplied = -1; public float I = 4, R = 80, B = 100, S = 0.2f, Cr = 1, Cg = 1, Cb = 1; public bool On = true, AimRider, Keep, Follow; public float Sw, Sv = 0.8f, Sx; public float Dd = 6f, Da = 4f, Dg = 180f, Dm = 0.4f, Dr = 2f, Dl = 70f, Do, Dh = 40f, Db = 12f, Ds = 10f, Dz = 1f; public int Dk = 2; public bool DInit; public float DOrbit; public OwnedGameObject? Model; public List<nint> Rotors = new(); public int ModelKind = -1; public Vector3 Pos; public Quaternion Rot = Quaternion.Identity; public bool Vw; public Quaternion ViewRot = Quaternion.Identity; public bool ViewHave, RotHave; public float RollSm; public double ViewT0; public Vector3 ViewPos; public Vector3 OutP; public Quaternion OutR = Quaternion.Identity; }
    readonly List<FreeLight> freeLights = new(); int freeSel; int freeCount; float nextFreeScan;
    static readonly string[] FreeFields = { "X", "Y", "Z", "Qx", "Qy", "Qz", "Qw", "I", "R", "B", "S", "Cr", "Cg", "Cb", "T", "Sh", "On", "Ar", "Kp", "Ln", "Fw", "Dk", "Sd", "Dt", "Lm", "Ls", "Vw" };
    static string FreeLabel(int id, string f) => $"Free/{id}/{f}";

    unsafe void FreeApply(FreeLight f)
    {
        if (f.Comp == 0 || Unity.IsNull(f.Comp)) return;
        var unityI = f.I * Math.Max(0.05f, (f.R / 80f) * (f.R / 80f)); var inner = f.B * (1f - Math.Clamp(f.S, 0f, 1f));
        var c = new Color(f.Cr, f.Cg, f.Cb, 1f); var ty = f.Type; var sh = f.Shadows; var en = (byte)(f.On ? 1 : 0); var str = 1f; var nb = 0.3f; var rng = f.R; var ang = f.B;
        Unity.Call(f.Comp, "set_type", (nint)(&ty));
        Unity.Call(f.Comp, "set_color", (nint)(&c));
        Unity.Call(f.Comp, "set_intensity", (nint)(&unityI));
        Unity.Call(f.Comp, "set_range", (nint)(&rng));
        Unity.Call(f.Comp, "set_spotAngle", (nint)(&ang));
        try { Unity.Call(f.Comp, "set_innerSpotAngle", (nint)(&inner)); } catch (Exception e) { LogOnce("freeinner", e); }
        Unity.Call(f.Comp, "set_shadows", (nint)(&sh));
        try { Unity.Call(f.Comp, "set_shadowStrength", (nint)(&str)); } catch { }
        try { Unity.Call(f.Comp, "set_shadowNormalBias", (nint)(&nb)); } catch { }
        if (f.Lens != f.LensApplied || f.Type != 0) { ApplyCookie(f.Comp, f.Type == 0 ? f.Lens : 0); f.LensApplied = f.Type == 0 ? f.Lens : 0; }
        Unity.Call(f.Comp, "set_enabled", (nint)(&en));
    }

    unsafe void FreeMoveToCamera(FreeLight f)
    {
        var cam = ResolveCamera(0);
        if (cam == 0 || Unity.IsNull(cam)) return;
        var camTr = Unity.Transform(cam);
        f.Pos = Unity.Call<Vector3>(camTr, "get_position"); f.Rot = Unity.Call<Quaternion>(camTr, "get_rotation");
        FreePlace(f); FreeStore(f);
    }

    // ---- 3D lamp bodies for the placed lights (work lamp, torch, spot...): built from simple shapes, shown or not
    sealed record LampPart(string Shape, int Axis, float X, float Y, float Z, float A, float B, float C, float R, float G, float Bl, int Kind, float Rx, float Ry, float Rz);
    static readonly (string Name, LampPart[] Parts)[] LampModels =
    {
        ("Work lamp", new LampPart[] {
            new("B", 0, 0.0f, 0.0f, 0.0f, 0.5f, 0.38f, 0.12f, 1.0f, 0.78f, 0.1f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.0f, 0.065f, 0.44f, 0.32f, 0.02f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.215f, -0.02f, 0.4f, 0.03f, 0.04f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.2f, 0.0f, 0.025f, 0.12f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.4f, 0.0f, 0.022f, 0.45f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.11f, -0.72f, 0.05f, 0.014f, 1.15f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, -10.0f),
            new("C", 1, -0.11f, -0.72f, 0.05f, 0.014f, 1.15f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, 10.0f),
            new("C", 1, 0.0f, -0.72f, -0.12f, 0.014f, 1.15f, 0f, 0.42f, 0.44f, 0.48f, 1, 10.0f, 0.0f, 0.0f)
        }),
        ("Torch", new LampPart[] {
            new("C", 2, 0.0f, 0.0f, -0.1f, 0.03f, 0.28f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, 0.06f, 0.055f, 0.09f, 0f, 0.78f, 0.8f, 0.84f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, 0.108f, 0.048f, 0.01f, 0f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, -0.28f, 0.034f, 0.03f, 0f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, -0.2f, 0.034f, 0.03f, 0f, 0.75f, 0.18f, 0.12f, 0, 0.0f, 0.0f, 0.0f)
        }),
        ("Stage spot", new LampPart[] {
            new("C", 2, 0.0f, 0.0f, -0.05f, 0.13f, 0.4f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, 0.17f, 0.15f, 0.05f, 0f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, 0.198f, 0.12f, 0.01f, 0f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, 0.0f, -0.28f, 0.1f, 0.06f, 0f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.17f, 0.0f, -0.05f, 0.025f, 0.04f, 0.04f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, -0.17f, 0.0f, -0.05f, 0.025f, 0.04f, 0.04f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.19f, -0.12f, -0.05f, 0.025f, 0.28f, 0.05f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f),
            new("B", 0, -0.19f, -0.12f, -0.05f, 0.025f, 0.28f, 0.05f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, -0.27f, -0.05f, 0.4f, 0.03f, 0.08f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.4f, -0.05f, 0.025f, 0.22f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.52f, -0.05f, 0.13f, 0.02f, 0f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f)
        }),
        ("Lantern", new LampPart[] {
            new("C", 1, 0.0f, 0.0f, 0.0f, 0.09f, 0.28f, 0f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, 0.16f, 0.0f, 0.1f, 0.04f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.16f, 0.0f, 0.1f, 0.04f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("S", 0, 0.0f, 0.2f, 0.0f, 0.05f, 0f, 0f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.085f, 0.0f, 0.0f, 0.01f, 0.28f, 0.01f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, -0.085f, 0.0f, 0.0f, 0.01f, 0.28f, 0.01f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.0f, 0.085f, 0.01f, 0.28f, 0.01f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.0f, -0.085f, 0.01f, 0.28f, 0.01f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, 0.26f, 0.0f, 0.012f, 0.1f, 0f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f)
        }),
        ("Street lamp", new LampPart[] {
            new("B", 0, 0.0f, 0.0f, 0.1f, 0.28f, 0.07f, 0.6f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, -0.04f, 0.12f, 0.24f, 0.015f, 0.5f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("C", 2, 0.0f, -0.0f, -0.25f, 0.03f, 0.5f, 0f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -1.2f, -0.5f, 0.045f, 2.6f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -2.52f, -0.5f, 0.1f, 0.08f, 0f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f)
        }),
        ("Studio panel", new LampPart[] {
            new("B", 0, 0.0f, 0.0f, 0.0f, 0.62f, 0.42f, 0.05f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.0f, 0.03f, 0.56f, 0.36f, 0.01f, 0.95f, 0.95f, 0.95f, 2, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, 0.0f, -0.045f, 0.2f, 0.1f, 0.04f, 0.42f, 0.44f, 0.48f, 0, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.4f, -0.1f, 0.015f, 0.8f, 0f, 0.42f, 0.44f, 0.48f, 1, 0.0f, 0.0f, 0.0f),
            new("C", 1, 0.0f, -0.82f, -0.1f, 0.12f, 0.02f, 0f, 0.1f, 0.1f, 0.11f, 1, 0.0f, 0.0f, 0.0f),
            new("B", 0, 0.0f, -0.2f, -0.07f, 0.04f, 0.03f, 0.07f, 0.1f, 0.1f, 0.11f, 0, 0.0f, 0.0f, 0.0f)
        })
    };
    static string[] LampModelNames => new[] { "None" }.Concat(LampModels.Select(m => m.Name)).ToArray();
    unsafe nint LampPrim(OwnedGameObject root, LampPart p, Color col)
    {
        var prim = p.Shape == "B" ? 3 : p.Shape == "C" ? 2 : 0;
        var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&prim));
        if (go == 0 || Unity.IsNull(go)) return 0;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }
        var tr = Unity.Transform(go); var no = (byte)0;
        Unity.Call(tr, "SetParent", root.Transform, (nint)(&no));
        var pos = new Vector3(p.X, p.Y, p.Z);
        Vector3 sc; Quaternion q = Euler(p.Rx, p.Ry, p.Rz);
        if (p.Shape == "B") sc = new Vector3(p.A, p.B, p.C);
        else if (p.Shape == "C")
        {
            sc = new Vector3(p.A * 2f, p.B / 2f, p.A * 2f);
            if (p.Axis == 2) q = Mul(q, Euler(90f, 0, 0)); else if (p.Axis == 0) q = Mul(q, Euler(0, 0, 90f));
        }
        else sc = new Vector3(p.A, p.A, p.A);
        Unity.Call(tr, "set_localPosition", (nint)(&pos)); Unity.Call(tr, "set_localRotation", (nint)(&q)); Unity.Call(tr, "set_localScale", (nint)(&sc));
        try
        {
            var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
            if (rend != 0)
            {
                var gm = GameLitMaterial(); if (gm != 0) Unity.Call(rend, "set_sharedMaterial", gm);
                var mat = Unity.Call(rend, "get_material"); var cc = col; if (mat != 0) Unity.Call(mat, "set_color", (nint)(&cc));
                var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off));
            }
        }
        catch (Exception e) { LogOnce("lampcolor", e); }
        return tr;
    }
    void LampModelDrop(FreeLight f)
    {
        try { f.LBody?.Dispose(); f.LStand?.Dispose(); } catch { }
        f.LBody = null; f.LStand = null; f.LBuilt = -1;
    }
    unsafe void LampModelUpdate(FreeLight f, Vector3 pos, Quaternion rot)
    {
        try
        {
            if (f.Lm <= 0 || f.Lm > LampModels.Length || ((f.Follow || f.Sdr) && DroneHidden(f))) { if (f.LBody != null) LampModelDrop(f); return; }   // a drone can carry a lamp model too (not in its own view)
            var tint = f.Cr * 1000f + f.Cg * 100f + f.Cb;
            if (f.LBuilt != f.Lm || Math.Abs(f.LTint - tint) > 0.5f || f.LBody == null || Unity.IsNull(f.LBody.Target))
            {
                LampModelDrop(f);
                f.LBody = OwnedGameObject.Create("Hank.LampBody " + f.Id); f.LStand = OwnedGameObject.Create("Hank.LampStand " + f.Id);
                foreach (var p in LampModels[f.Lm - 1].Parts)
                {
                    var col = p.Kind == 2 ? new Color(Math.Min(1f, 0.55f + f.Cr * 0.45f), Math.Min(1f, 0.55f + f.Cg * 0.45f), Math.Min(1f, 0.55f + f.Cb * 0.45f), 1f) : new Color(p.R, p.G, p.Bl, 1f);
                    LampPrim(p.Kind == 1 ? f.LStand : f.LBody, p, col);
                }
                f.LBuilt = f.Lm; f.LTint = tint;
            }
            var fw = Rotate(rot, new Vector3(0, 0, 1)); var yaw = (float)Math.Atan2(fw.X, fw.Z) * 180f / (float)Math.PI;
            var sq = Euler(0, yaw, 0); var sc = new Vector3(f.Ls, f.Ls, f.Ls); var p0 = pos; var r0 = rot;
            Unity.Call(f.LBody!.Transform, "set_position", (nint)(&p0)); Unity.Call(f.LBody.Transform, "set_rotation", (nint)(&r0)); Unity.Call(f.LBody.Transform, "set_localScale", (nint)(&sc));
            Unity.Call(f.LStand!.Transform, "set_position", (nint)(&p0)); Unity.Call(f.LStand.Transform, "set_rotation", (nint)(&sq)); Unity.Call(f.LStand.Transform, "set_localScale", (nint)(&sc));
            var act = (byte)(f.On ? 1 : 0); Unity.Call(f.LBody.Target, "SetActive", (nint)(&act)); Unity.Call(f.LStand.Target, "SetActive", (nint)(&act));
        }
        catch (Exception e) { LogOnce("lampmodel", e); }
    }
    void FreeCycleLamp(FreeLight f, int d)
    {
        var n = LampModelNames.Length; f.Lm = ((f.Lm + d) % n + n) % n; if (f.Lm == 0) LampModelDrop(f); FreeStore(f);
    }
    float swayClockV, swayPh; bool swayHavePh; long swayTicks;
    /// <summary>Seconds for the lamp sway: the replay's time while it plays (frame by frame when the clip is extracted), real time when paused.</summary>
    float SwayClock()
    {
        var tn = Environment.TickCount64;
        if (swayTicks != 0 && tn - swayTicks < 4) return swayClockV;
        var dt = swayTicks == 0 ? 0.016f : Math.Clamp((tn - swayTicks) / 1000f, 0.001f, 0.1f); swayTicks = tn;
        if (inReplay) { try { var ph = ReadPlayhead(); if (swayHavePh && ph != swayPh && Math.Abs(ph - swayPh) < 0.5f) dt = Math.Clamp(Math.Abs(ph - swayPh), 0.0005f, 0.1f); swayPh = ph; swayHavePh = true; } catch { } }
        return swayClockV += dt;
    }
    unsafe void FreePlace(FreeLight f)
    {
        var pos = f.Pos; var rot = f.Rot;
        if ((f.Sw > 0.01f || f.Sx > 0.01f) && !ObjectsBusy)
        {
            var ph = SwayClock() * f.Sv * 2f * (float)Math.PI;
            float Wob(float a, float b) => (float)(Math.Sin(ph * a + b) * 0.6 + Math.Sin(ph * a * 1.73 + b * 2.1) * 0.4);
            if (f.Sw > 0.01f)
            {
                var (yw, pt) = FreeAngles(rot);
                yw += f.Sw * Wob(1f, f.Id); pt = Math.Clamp(pt + f.Sw * 0.7f * Wob(1.31f, 1.7f + f.Id), -89f, 89f);
                rot = YawPitchQuat(yw * (float)Math.PI / 180f, pt * (float)Math.PI / 180f);
            }
            if (f.Sx > 0.01f) pos = new Vector3(pos.X + f.Sx * Wob(0.8f, 0.3f + f.Id), pos.Y + f.Sx * 0.6f * Wob(1.1f, 2.2f), pos.Z + f.Sx * Wob(0.9f, 4.1f + f.Id));
        }
        f.OutP = pos; f.OutR = rot;   // where the drone really is (sway included): the drone view films from here
        if (f.Go == null) return;
        Unity.Call(f.Go.Transform, "set_position", (nint)(&pos));
        Unity.Call(f.Go.Transform, "set_rotation", (nint)(&rot));
        LampModelUpdate(f, pos, rot);
    }

    /// <summary>The free light is kept in an effect keyframe (at the frame where it was placed), so it shows on the FX timeline and is saved with the clip and the presets.</summary>
    static float[] FreeValues(FreeLight f) => new[] { f.Pos.X, f.Pos.Y, f.Pos.Z, f.Rot.X, f.Rot.Y, f.Rot.Z, f.Rot.W, f.I, f.R, f.B, f.S, f.Cr, f.Cg, f.Cb, f.Type, f.Shadows, f.On ? 1f : 0f, f.AimRider ? 1f : 0f, f.Keep ? 1f : 0f, f.Lens, f.Follow ? 1f : 0f, f.Dk, f.Sdr ? 1f : 0f, f.Dt, f.Lm, f.Ls, f.Vw ? 1f : 0f };
    void FreeStore(FreeLight f)
    {
        var k = keys.FirstOrDefault(o => o.Frame == f.Frame);
        if (k == null) { k = new FxKey { Frame = f.Frame }; keys.Add(k); SyncKeyframes(); }
        var v = FreeValues(f);
        for (var i = 0; i < FreeFields.Length; i++) k.D.Fx[FreeLabel(f.Id, FreeFields[i])] = v[i];
        dirty = true;
    }

    /// <summary>The rider's transform (the game camera's target, else the ragdoll spawner's rider), and a point on the chest to aim at.</summary>
    nint lastFollow; bool riderLogged;
    internal static bool InReplayNow => current?.inReplay ?? false;
    /// <summary>Where the rider's body is (the rider object's position).</summary>
    internal static bool RiderRoot(out Vector3 p)
    {
        p = default;
        if (current == null || !current.RiderPoint(out var q)) return false;
        p = new Vector3(q.X, q.Y - 0.6f, q.Z); return true;
    }
    bool RiderPoint(out Vector3 pt)
    {
        pt = default;
        try
        {
            nint tr = 0;
            // In the replay: the rider the replay camera follows (the replayed one), not the game's live rider.
            if (lastFollow != 0 && !Unity.IsNull(lastFollow))   // the rider the game camera follows (as the replay camera does), in the game too
            {
                try { var t = new Follow(lastFollow).Target.Ptr; if (t != 0 && !Unity.IsNull(t)) tr = t; } catch { }
            }
            if (tr == 0 && RagdollSpawner.First() is { } sp && !sp.Rider.IsNull && !Unity.IsNull(sp.Rider.Ptr)) tr = Unity.Transform(sp.Rider.Ptr);
            if (tr == 0 || Unity.IsNull(tr)) return false;
            if (!riderLogged) { riderLogged = true; Log($"TLFX: free lights aim at '{Unity.Name(tr)}' ({(lastFollow != 0 ? (inReplay ? "replay rider" : "followed rider") : "game rider")})"); }
            pt = Unity.Call<Vector3>(tr, "get_position") + new Vector3(0, 0.6f, 0);
            return true;
        }
        catch (Exception e) { LogOnce("riderpt", e); return false; }
    }
    /// <summary>Lights set to "aim at the rider" turn toward the rider every frame (the rotation is not stored: the rider moves).</summary>
    // The drone lights: they fly with the rider, in the game and in the replay, with the same settings as the Drone camera
    // (distance, altitude, angle, reactivity, lead-ahead, orbit, hover drift, bank, shake), and can wear a drone model.
    float followPh; bool followHavePh;
    Vector3 followSm; bool followSmHave; double followT0;
    Vector3 followLastPt; bool followHave; float followHeading, followSpeed, followBank; long followTicks; float followClock;
    void FreeFollowTick(Vector3 pt)
    {
        // a precise clock (the millisecond tick made the steps uneven at a high frame rate: that was the jerkiness)
        var nowS = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        if (followTicks != 0 && nowS - followT0 < 0.0015) return;   // already moved this frame (two hooks can call this)
        var dt = followTicks == 0 ? 0.016f : Math.Clamp((float)(nowS - followT0), 0.0005f, 0.1f); followT0 = nowS; followTicks = 1;   // real time: the drone keeps flying while the replay is paused
        // while the replay plays (and when the clip is extracted, frame by frame) the replay's own time drives the drone: the real time then varies from frame to frame and made it jerky
        if (inReplay) { try { var ph = ReadPlayhead(); if (followHavePh && ph != followPh && Math.Abs(ph - followPh) < 0.5f) dt = Math.Clamp(Math.Abs(ph - followPh), 0.0005f, 0.1f); followPh = ph; followHavePh = true; } catch { } }
        var rawPt = new Vector3(pt.X, pt.Y - 0.6f, pt.Z);
        // the rider's body moves in the physics steps (about 50 per second), the screen in frames: the point is smoothed a little (about 50 ms) so the drone does not follow the steps
        if (!followSmHave || (rawPt - followSm).Magnitude > 4f) { followSm = rawPt; followSmHave = true; }
        else followSm = followSm + (rawPt - followSm) * (1 - (float)Math.Exp(-dt / 0.05f));
        var basePt = followSm;
        var jump = followHave && (basePt - followLastPt).Magnitude > 4f;   // a seek in the replay: no speed to read from it
        if (followHave && !jump)
        {
            var vx = basePt.X - followLastPt.X; var vz = basePt.Z - followLastPt.Z; var flat = (float)Math.Sqrt(vx * vx + vz * vz);
            followSpeed += (flat / dt - followSpeed) * (1 - (float)Math.Exp(-4 * dt));
            if (flat / dt > 1.5f)
            {
                var target = (float)Math.Atan2(vx, vz); var d = target - followHeading;
                while (d > Math.PI) d -= 2 * (float)Math.PI; while (d < -Math.PI) d += 2 * (float)Math.PI;
                followHeading += d * (1 - (float)Math.Exp(-5 * dt));
                followBank += (Math.Clamp(d / dt * 180f / (float)Math.PI, -240f, 240f) - followBank) * (1 - (float)Math.Exp(-4 * dt));
            }
            else followBank *= (float)Math.Exp(-3 * dt);
        }
        else if (jump) { followSpeed = 0; followBank = 0; }
        followLastPt = basePt; followHave = true; followClock += dt;
        var fwd = new Vector3((float)Math.Sin(followHeading), 0, (float)Math.Cos(followHeading));
        var t = followClock;
        foreach (var f in FlyList())
        {
            if (inReplay) DroneEval(f);   // the settings at the playhead, blended between the keyframes
            f.DOrbit += f.Do * dt;
            var yr = followHeading + (f.Dg + f.DOrbit) * (float)Math.PI / 180f;
            var lead = Math.Clamp(followSpeed * 0.18f, 0, 5) * (f.Dl / 100f) * 2f;
            var hov = f.Dh / 100f; var shk = f.Ds / 100f;
            var want = new Vector3(basePt.X + fwd.X * lead + (float)Math.Sin(yr) * f.Dd, basePt.Y + f.Da, basePt.Z + fwd.Z * lead + (float)Math.Cos(yr) * f.Dd);
            // Hover drift (slow floating) and shake (quick small movements), like the Drone camera.
            want = new Vector3(want.X + ((float)Math.Sin(t * 0.53f + f.Id) * 0.45f + (float)Math.Sin(t * 1.31f + 1f) * 0.15f) * hov + ((float)Math.Sin(t * 7.3f + f.Id) + 0.6f * (float)Math.Sin(t * 12.1f)) * 0.04f * shk,
                               want.Y + ((float)Math.Sin(t * 0.91f + f.Id) * 0.35f + (float)Math.Sin(t * 0.37f + 2f) * 0.3f) * hov + ((float)Math.Sin(t * 8.9f) + 0.6f * (float)Math.Sin(t * 14.3f + 1f)) * 0.03f * shk,
                               want.Z + ((float)Math.Sin(t * 0.47f + 2f + f.Id) * 0.45f + (float)Math.Sin(t * 1.17f) * 0.15f) * hov + ((float)Math.Sin(t * 6.7f + 2f) + 0.6f * (float)Math.Sin(t * 11.3f)) * 0.04f * shk);
            if (!f.DInit || jump || (want - f.Pos).Magnitude > 60f) { f.Pos = want; f.DInit = true; }
            else f.Pos = f.Pos + (want - f.Pos) * (1 - (float)Math.Exp(-Math.Max(f.Dr, 0.3f) * dt));
            if (f.AimRider)
            {
                var d = new Vector3(basePt.X - f.Pos.X, basePt.Y + f.Dm - f.Pos.Y, basePt.Z - f.Pos.Z); var flat = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
                if (d.X * d.X + d.Y * d.Y + d.Z * d.Z > 0.01f)
                {
                    var tq = YawPitchQuat((float)Math.Atan2(d.X, d.Z), (float)Math.Atan2(-d.Y, flat));
                    // the drone turns softly towards the rider (a time constant of about 0.35 s), never in one go
                    f.Rot = f.RotHave && !jump ? SlerpQ(f.Rot, tq, 1 - (float)Math.Exp(-dt / 0.35f)) : tq; f.RotHave = true;
                }
            }
            FreePlace(f);
            DroneModelTick(f, dt, t);
        }
    }


    // ---- The game drone: the drone behind the Drone camera of the game. It flies like the drone lights (same settings), is invisible while you play (the camera is
    // on it) and shows in the replay. The replay's "Drone view" films from it (or from any drone light), from the drone's exact position.
    FreeLight? gameDrone; bool gameDroneHidden; float gameDroneSyncAt;
    // in the replay it only exists for the eye when the Drone view films from it or when its light is on: no drone just because the replay opened
    bool GameDroneFlying() => gameDrone != null && ((inReplay && HankModPack.ReplayCameraMod.Instance is { } rcd && (rcd.DroneViewOn || rcd.DvLight)) || HankModPack.ReplayCameraMod.Instance is { PlayProfile: "Drone" });
    IEnumerable<FreeLight> FlyList()
    {
        foreach (var l in freeLights) if (l.Follow && l.Go != null) yield return l;
        if (GameDroneFlying()) yield return gameDrone!;
    }
    void GameDroneEnsure()
    {
        if (gameDrone == null) { gameDrone = new FreeLight { Id = -1, Follow = true, Keep = true, AimRider = true, Dk = 2, On = true, Dz = 1f }; gameDroneSyncAt = 0; Log("TLFX: game drone created"); }
        GameDroneSync();
    }
    /// <summary>The game drone flies with the settings of the Drone camera of the game (Camera editor > Drone).</summary>
    void GameDroneSync()
    {
        if (gameDrone == null || Unity.Time < gameDroneSyncAt) return;
        gameDroneSyncAt = Unity.Time + 0.25f;
        if (inReplay) { GameDroneLight(); return; }   // in the replay the drone has its own settings (Drone tab), keyed on the timeline
        try
        {
            if (HankModPack.PlayCamerasMod.Instance is not { } pc) return;
            var p = pc.LiveParameters("Drone");
            float G(string k, float d) => p.TryGetValue(k, out var o) ? Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture) : d;
            var f = gameDrone;
            f.Dg = G("cam_angle", f.Dg); f.Dd = G("cam_dist", f.Dd); f.Da = G("cam_height", f.Da); f.Dm = G("cam_aim", f.Dm); f.Dr = G("cam_react", f.Dr);
            f.Dl = G("cam_lead", f.Dl); f.Do = G("cam_sweep", f.Do); f.Ds = G("cam_shake", f.Ds); f.Dh = G("x_hover", f.Dh); f.Db = G("x_bank", f.Db);
        }
        catch (Exception e) { LogOnce("gamedronesync", e); }
        GameDroneLight();
    }
    /// <summary>The light carried by the game drone ("Game drone + light" in the Drone tab): made and set from the Drone view settings, off when the drone does not fly.</summary>
    void GameDroneLight()
    {
        try
        {
            var f = gameDrone; if (f == null || HankModPack.ReplayCameraMod.Instance is not { } rc) return;
            var want = rc.DvLight && GameDroneFlying();
            if (!want) { if (f.Go != null) { try { var off = (byte)0; if (f.Comp != 0 && !Unity.IsNull(f.Comp)) Unity.Call(f.Comp, "set_enabled", (nint)(&off)); f.Go.Dispose(); } catch { } f.Go = null; f.Comp = 0; } return; }
            if (f.Go == null || f.Comp == 0 || Unity.IsNull(f.Comp)) { FreeSpawn(f); f.Type = 0; f.Shadows = 2; Log("TLFX: game drone light created"); }
            f.I = rc.DvLi; f.R = rc.DvLr; f.B = rc.DvLb; f.S = rc.DvLs; f.Cr = rc.DvLcr; f.Cg = rc.DvLcg; f.Cb = rc.DvLcb; f.On = true;
            FreeApply(f);
        }
        catch (Exception e) { LogOnce("gamedronesync", e); }
    }
    /// <summary>When the game drone is not flying (another camera in the game), its body is hidden where it stopped.</summary>
    unsafe void GameDroneIdle()
    {
        if (gameDrone == null || GameDroneFlying()) { gameDroneHidden = false; return; }
        if (gameDroneHidden || gameDrone.Model == null || Unity.IsNull(gameDrone.Model.Target)) return;
        try { var off = (byte)0; Unity.Call(gameDrone.Model.Target, "SetActive", (nint)(&off)); } catch { }
        gameDroneHidden = true;
    }
    void GameDroneDrop() { if (gameDrone == null) return; try { DroneModelDrop(gameDrone); } catch { } gameDrone = null; }
    /// <summary>The drone the replay camera films from: the light drone chosen for the view, else the game drone.</summary>
    FreeLight? ViewSource() => (inReplay ? freeLights.FirstOrDefault(l => l.Vw && l.Go != null) : null) ?? gameDrone;
    /// <summary>A drone is not drawn while the camera is on it (in the game: always, the camera is the drone).</summary>
    bool DroneHidden(FreeLight f) => (f == gameDrone && !inReplay) || (HankModPack.ReplayCameraMod.Instance is { DroneViewOn: true } && f == ViewSource());
    /// <summary>The exact position and orientation of the drone the camera films from (looking where the drone looks, leaning like it in turns). False until it has flown once.</summary>
    internal static bool DroneViewPose(out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.Identity;
        if (current == null) return false;
        try { return current.DroneViewPoseNow(out pos, out rot); } catch (Exception e) { current.LogOnce("droneview", e); return false; }
    }
    /// <summary>Spherical interpolation between two rotations (shortest way).</summary>
    static Quaternion SlerpQ(Quaternion a, Quaternion b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        var dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
        if (dot < 0) { b = new Quaternion(-b.X, -b.Y, -b.Z, -b.W); dot = -dot; }
        float ka, kb;
        if (dot > 0.9995f) { ka = 1 - t; kb = t; }
        else { var th = (float)Math.Acos(dot); var sn = (float)Math.Sin(th); ka = (float)Math.Sin((1 - t) * th) / sn; kb = (float)Math.Sin(t * th) / sn; }
        var x = a.X * ka + b.X * kb; var y = a.Y * ka + b.Y * kb; var z = a.Z * ka + b.Z * kb; var w = a.W * ka + b.W * kb;
        var l = (float)Math.Sqrt(x * x + y * y + z * z + w * w); if (l < 1e-6f) return b;
        return new Quaternion(x / l, y / l, z / l, w / l);
    }
    bool DroneViewPoseNow(out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = Quaternion.Identity;
        var src = inReplay ? freeLights.FirstOrDefault(l => l.Vw && l.Go != null) : null;
        if (src == null) { GameDroneEnsure(); src = gameDrone; }
        if (src == null) return false;
        try { FreeAimTick(); } catch (Exception e) { LogOnce("droneview-tick", e); }   // the drone first, then the camera on it
        if (src.Follow && !src.DInit) return false;
        var roll = src.Follow ? -Math.Clamp(followBank / 90f, -1f, 1f) * src.Db : 0f;
        pos = src.OutP; rot = src.OutR;
        // looks at the rider by construction (not through the stored angles): the view never points at the sky
        if (src.AimRider && RiderPoint(out var rp))
        {
            var d = new Vector3(rp.X - pos.X, rp.Y - 0.6f + src.Dm - pos.Y, rp.Z - pos.Z);
            if (d.X * d.X + d.Y * d.Y + d.Z * d.Z > 0.01f) rot = HankModPack.ReplayCameraMod.LookRotation(d, new Vector3(0, 1, 0));
        }
        // the view turns and banks softly: the target is followed with a time constant (Drone view: smoothness), the bank is smoothed on its own
        var nowS = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        var tc = HankModPack.ReplayCameraMod.Instance?.DvSmooth ?? 0.5f;
        if (src.ViewHave && nowS - src.ViewT0 < 0.0015) { rot = src.ViewRot; return true; }   // already computed this frame
        var dtv = src.ViewHave ? Math.Clamp((float)(nowS - src.ViewT0), 0.0005f, 0.1f) : 0.016f; src.ViewT0 = nowS;
        var kv = tc <= 0.01f ? 1f : 1 - (float)Math.Exp(-dtv / tc);
        if (!src.ViewHave || (pos - src.ViewPos).Magnitude > 60f) { src.RollSm = roll; src.ViewRot = Mul(rot, Euler(0, 0, roll)); src.ViewHave = true; }
        else { src.RollSm += (roll - src.RollSm) * kv; src.ViewRot = SlerpQ(src.ViewRot, Mul(rot, Euler(0, 0, src.RollSm)), kv); }
        src.ViewPos = pos; rot = src.ViewRot;
        return true;
    }
    // ---- the Drone tab's "Drone view" choice: Off, the game drone, or one of the drone lights
    bool dv0IsGame() => !freeLights.Any(l => l.Vw);
    List<string> DroneViewNames() { var l = new List<string> { "Off", "Game drone", "Game drone + light" }; foreach (var f in freeLights.Where(x => x.Follow || x.Sdr)) l.Add("Drone " + f.Id); return l; }
    int DroneViewIndex()
    {
        if (HankModPack.ReplayCameraMod.Instance is not { } rc || rc.Mode != "Drone view") return 0;
        var v = freeLights.Where(x => x.Follow || x.Sdr).ToList(); var i = v.FindIndex(x => x.Vw);
        return i < 0 ? (rc.DvLight ? 2 : 1) : 3 + i;
    }
    void DroneViewPick(int i)
    {
        if (HankModPack.ReplayCameraMod.Instance is not { } rc) return;
        var names = DroneViewNames(); i = ((i % names.Count) + names.Count) % names.Count;
        var v = freeLights.Where(x => x.Follow || x.Sdr).ToList();
        foreach (var l in freeLights) if (l.Vw) { l.Vw = false; FreeStore(l); }
        // the choice is also written in the selected keyframe, so the timeline shows the drone icon there (and the view follows the keyframes)
        try { var kk = SelOrCreate(); kk.D.Fx.Remove("Cam/Mode"); kk.D.Fx["Cam/DroneOn"] = i == 0 ? 0 : 1; if (i != 0) { if (kk.D.Fx.ContainsKey("Cam/FollowOn")) kk.D.Fx["Cam/FollowOn"] = 0; if (kk.D.Fx.ContainsKey("Cam/PovOn")) kk.D.Fx["Cam/PovOn"] = 0; } dirty = true; SyncKeyframes(); } catch (Exception e) { Log("TLFX: drone key: " + e.Message); }
        if (i == 0) { if (rc.Mode == "Drone view") rc.SetMode("Off"); }
        else
        {
            if (i <= 2) { rc.Set("dv_light", i == 2); GameDroneEnsure(); } else { var f = v[i - 3]; f.Vw = true; FreeStore(f); }
            rc.SetMode("Drone view");
        }
        Log($"TLFX: drone view: {names[i]}");
    }
    void DroneViewStep(int d) => DroneViewPick(DroneViewIndex() + (d < 0 ? -1 : 1));

    // ---- the drone's body (nothing, a simple drone built from shapes, or a model found in the game)
    static readonly string[] BaseDroneNames = { "None", "Simple drone", "Drone Hank" };
    static string DroneModelsDir => System.IO.Path.Combine(global::HankModPack.PackFiles.Dir, "Drone Models");
    /// <summary>Your own drones: each sub folder of "Hank Mod Pack/Drone Models" holds an .obj and its .png textures.</summary>
    static List<string> CustomDrones()
    {
        try
        {
            Directory.CreateDirectory(DroneModelsDir);
            var rd = System.IO.Path.Combine(DroneModelsDir, "README.txt");
            if (!File.Exists(rd)) File.WriteAllText(rd, "Drone models\r\n\r\nOne folder per drone (the folder name is the model name). \"Drone Hank\" is the game's 3D drone (its .obj and its .png skins).\r\nFor your own drone: make a folder here, put a .obj in it and one or more .png files; every .png of the folder is a skin of that drone.\r\nIn the replay editor, Drone model lists the drones, and Drone texture lists the skins (.png) of the chosen one.\r\nUnits are metres, the origin is the centre of the drone, +Z is the front of the drone.\r\n");
            return Directory.GetDirectories(DroneModelsDir).Select(d => System.IO.Path.GetFileName(d)).Where(n => n != "Drone Hank" && Directory.GetFiles(System.IO.Path.Combine(DroneModelsDir, n), "*.obj").Length > 0).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch { return new(); }
    }
    static string[] DroneModelNames => BaseDroneNames.Concat(CustomDrones()).ToArray();
    static List<string> DroneTextureList(int dk) => dk >= 3 && CustomDrones() is var c && dk - 3 < c.Count
        ? Directory.GetFiles(System.IO.Path.Combine(DroneModelsDir, c[dk - 3]), "*.png").Select(x => System.IO.Path.GetFileNameWithoutExtension(x)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
        : DroneThemes();
    static readonly Dictionary<string, (nint Mesh, nint Tex, DateTime Stamp)> customDroneCache = new();
    static unsafe (nint Mesh, nint Tex)? CustomDroneAssets(int dk, int dt)
    {
        var c = CustomDrones(); if (dk - 3 < 0 || dk - 3 >= c.Count) return null;
        var dir = System.IO.Path.Combine(DroneModelsDir, c[dk - 3]);
        var obj = Directory.GetFiles(dir, "*.obj").OrderBy(x => x).First(); var stamp = File.GetLastWriteTimeUtc(obj);
        if (!customDroneCache.TryGetValue(obj, out var m) || m.Stamp != stamp || m.Mesh == 0 || Unity.IsNull(m.Mesh))
        { var mesh = global::HankModPack.CustomObjectsStore.MeshFromFile(obj); if (mesh == 0) return null; m = (mesh, 0, stamp); customDroneCache[obj] = m; }
        var pngs = Directory.GetFiles(dir, "*.png").OrderBy(x => System.IO.Path.GetFileNameWithoutExtension(x), StringComparer.OrdinalIgnoreCase).ToArray();
        nint tex = 0;
        if (pngs.Length > 0)
        {
            var png = pngs[Math.Clamp(dt, 0, pngs.Length - 1)]; var key = png + "|" + File.GetLastWriteTimeUtc(png).Ticks;
            if (!customDroneTex.TryGetValue(key, out tex) || tex == 0 || Unity.IsNull(tex)) { tex = global::HankModPack.CustomObjectsStore.LoadPng(File.ReadAllBytes(png)); customDroneTex[key] = tex; }
        }
        return (m.Mesh, tex);
    }
    static readonly Dictionary<string, nint> customDroneTex = new();

    static nint litMaterial;
    /// <summary>A copy of a lit material that the game itself uses (the primitives' default material may not exist in the game's build, which would draw nothing).</summary>
    nint SpriteMaterial()
    {
        try
        {
            var find = Unity.Class("UnityEngine.Shader").Method("Find", 1);
            foreach (var nm in new[] { "Sprites/Default", "UI/Default" })
            {
                var sh = find.Invoke(0, Il2Cpp.String(nm));
                if (sh == 0 || Unity.IsNull(sh)) continue;
                var mk = Unity.Class("UnityEngine.Material"); var m = mk.New();
                mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
                if (!droneSprLogged) { droneSprLogged = true; Log("TLFX: drone model material: built-in shader '" + nm + "'"); }
                return m;
            }
        }
        catch (Exception e) { LogOnce("spritemat", e); }
        return 0;
    }
    bool droneSprLogged;
    nint GameLitMaterial()
    {
        { var sp = SpriteMaterial(); if (sp != 0) return sp; }   // plain textured shader: shows exactly the colours of the picture
        try
        {
            if (litMaterial == 0 || Unity.IsNull(litMaterial))
            {
                litMaterial = 0;
                nint best = 0; var bestName = ""; var bestScore = -1;
                foreach (var kind in new[] { "UnityEngine.SkinnedMeshRenderer", "UnityEngine.MeshRenderer" })
                {
                    var n = 0;
                    foreach (var rd in Unity.FindObjects(Unity.Class(kind)))
                    {
                        if (Unity.IsNull(rd) || ++n > 1500) continue;
                        var m = Unity.Call(rd, "get_sharedMaterial"); if (m == 0 || Unity.IsNull(m)) continue;
                        var sh = Unity.Call(m, "get_shader"); if (sh == 0 || Unity.IsNull(sh)) continue;
                        var nm = Unity.Name(sh) ?? "";
                        var l = nm.ToLowerInvariant();
                        if (!l.Contains("lit") || l.Contains("unlit") || new[] { "terrain", "particle", "foliage", "tree", "leaf", "leaves", "grass", "vegetation", "snow", "water", "cutout", "speed", "decal", "billboard", "fur", "hair" }.Any(l.Contains)) continue;
                        var score = l == "universal render pipeline/lit" ? 3 : l.Contains("simple lit") ? 2 : 1;
                        if (score > bestScore) { bestScore = score; best = m; bestName = nm; if (score == 3) break; }
                    }
                    if (bestScore == 3) break;
                }
                if (best != 0) { litMaterial = Unity.Instantiate(best); Log("TLFX: drone model material copied from the game's shader '" + bestName + "'"); }
                if (litMaterial == 0) Log("TLFX: no lit game material found for the drone model: the default one is used");
            }
            return litMaterial == 0 ? 0 : Unity.Instantiate(litMaterial);
        }
        catch (Exception e) { LogOnce("litmat", e); return 0; }
    }
    unsafe nint ModelPrimitive(OwnedGameObject root, int primitive, Vector3 pos, Vector3 scale, Color color)
    {
        var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&primitive));
        if (go == 0 || Unity.IsNull(go)) return 0;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }   // no collision with the rider
        var tr = Unity.Transform(go); var no = (byte)0;
        Unity.Call(tr, "SetParent", root.Transform, (nint)(&no));
        var p = pos; var sc = scale;
        Unity.Call(tr, "set_localPosition", (nint)(&p)); Unity.Call(tr, "set_localScale", (nint)(&sc));
        try
        {
            var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
            if (rend != 0) { var gm = GameLitMaterial(); if (gm != 0) Unity.Call(rend, "set_sharedMaterial", gm); var mat = Unity.Call(rend, "get_material"); var col = color; if (mat != 0) Unity.Call(mat, "set_color", (nint)(&col)); var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off)); }
        }
        catch (Exception e) { LogOnce("dronecolor", e); }
        return tr;
    }

    static (float[] P, float[] N, float[] U, ushort[] I, byte[] Tex, int Ts)? droneAsset;
    static (float[] P, float[] N, float[] U, ushort[] I, byte[] Tex, int Ts)? LoadDroneAsset()
    {
        if (droneAsset != null) return droneAsset;
        using var st = typeof(TimelineFxMod).Assembly.GetManifestResourceStream("HankModPack.drone.bin");
        if (st == null) return null;
        using var ms = new MemoryStream(); st.CopyTo(ms); var b = ms.ToArray();
        int nv = BitConverter.ToInt32(b, 4), ni = BitConverter.ToInt32(b, 8), ts = BitConverter.ToInt32(b, 12), pl = BitConverter.ToInt32(b, 16);
        var raw = new byte[pl];
        using (var z = new System.IO.Compression.ZLibStream(new MemoryStream(b, 20, b.Length - 20), System.IO.Compression.CompressionMode.Decompress)) { var got = 0; while (got < pl) { var n = z.Read(raw, got, pl - got); if (n <= 0) break; got += n; } }
        var P = new float[nv * 3]; var N = new float[nv * 3]; var U = new float[nv * 2]; var I = new ushort[ni]; var tex = new byte[ts * ts * 4];
        var o = 0;
        Buffer.BlockCopy(raw, o, P, 0, nv * 12); o += nv * 12;
        Buffer.BlockCopy(raw, o, N, 0, nv * 12); o += nv * 12;
        Buffer.BlockCopy(raw, o, U, 0, nv * 8); o += nv * 8;
        Buffer.BlockCopy(raw, o, I, 0, ni * 2); o += ni * 2;
        Buffer.BlockCopy(raw, o, tex, 0, tex.Length);
        droneAsset = (P, N, U, I, tex, ts);
        return droneAsset;
    }
    static nint droneMesh, droneTex;
    static unsafe void SetMeshArray<T>(nint mesh, string setter, Il2CppClass element, T[] values) where T : unmanaged
    {
        var arr = Il2Cpp.NewArray(element, values.Length);
        values.AsSpan().CopyTo(new Span<T>((void*)Il2Cpp.ArrayData(arr), values.Length));
        Unity.Call(mesh, setter, arr);
    }

    // ---- Drone textures: PNG files in "Hank Mod Pack/Drone Textures" (Default.png is written there; add your own, they show up as themes)
    static string DroneTexDir => System.IO.Path.Combine(DroneModelsDir, "Drone Hank");
    static string OldDroneTexDir2 => System.IO.Path.Combine(DroneModelsDir, "Hank Drone");
    static string OldDroneTexDir => System.IO.Path.Combine(global::HankModPack.PackFiles.Dir, "Drone Textures");
    static void ExportDroneObj()
    {
        try
        {
            var path = System.IO.Path.Combine(DroneTexDir, "Drone Hank.obj");
            if (File.Exists(path)) return;
            var a = LoadDroneAsset(); if (a == null) return; var d = a.Value;
            var sb = new System.Text.StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture;
            sb.Append("# Drone Hank (the game's drone)\n");
            for (var i = 0; i < d.P.Length / 3; i++) sb.Append("v ").Append((-d.P[i * 3]).ToString("R", ci)).Append(' ').Append(d.P[i * 3 + 1].ToString("R", ci)).Append(' ').Append(d.P[i * 3 + 2].ToString("R", ci)).Append('\n');
            for (var i = 0; i < d.U.Length / 2; i++) sb.Append("vt ").Append(d.U[i * 2].ToString("R", ci)).Append(' ').Append(d.U[i * 2 + 1].ToString("R", ci)).Append('\n');
            for (var i = 0; i < d.N.Length / 3; i++) sb.Append("vn ").Append((-d.N[i * 3]).ToString("R", ci)).Append(' ').Append(d.N[i * 3 + 1].ToString("R", ci)).Append(' ').Append(d.N[i * 3 + 2].ToString("R", ci)).Append('\n');
            for (var i = 0; i + 2 < d.I.Length; i += 3) { var x = d.I[i] + 1; var y = d.I[i + 1] + 1; var z = d.I[i + 2] + 1; sb.Append($"f {x}/{x}/{x} {z}/{z}/{z} {y}/{y}/{y}\n"); }
            File.WriteAllText(path, sb.ToString());
        }
        catch { }
    }
    static List<string> DroneThemes()
    {
        try
        {
            Directory.CreateDirectory(DroneTexDir);
            // the old "Drone Textures" folder moves into "Drone Models/Hank Drone" (once)
            foreach (var od in new[] { OldDroneTexDir, OldDroneTexDir2 })
                if (Directory.Exists(od))
                {
                    foreach (var old in Directory.GetFiles(od, "*.png")) { var dst = System.IO.Path.Combine(DroneTexDir, System.IO.Path.GetFileName(old)); if (!File.Exists(dst)) File.Copy(old, dst); }
                    try { Directory.Delete(od, true); } catch { }
                }
            ExportDroneObj();
            var def = System.IO.Path.Combine(DroneTexDir, "Default.png");
            if (!File.Exists(def))
            {
                using var st = typeof(TimelineFxMod).Assembly.GetManifestResourceStream("HankModPack.drone_texture.png");
                if (st != null) { using var fs = File.Create(def); st.CopyTo(fs); }
            }
            foreach (var res in typeof(TimelineFxMod).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("HankModPack.dronetheme.")))
            {
                var file = System.IO.Path.Combine(DroneTexDir, res.Substring("HankModPack.dronetheme.".Length));
                if (File.Exists(file)) continue;
                using var st2 = typeof(TimelineFxMod).Assembly.GetManifestResourceStream(res);
                if (st2 != null) { using var fs2 = File.Create(file); st2.CopyTo(fs2); }
            }
            try { var oldRd = System.IO.Path.Combine(DroneTexDir, "README.txt"); if (File.Exists(oldRd)) File.Delete(oldRd); } catch { }
            var names = Directory.GetFiles(DroneTexDir, "*.png").Select(f => System.IO.Path.GetFileNameWithoutExtension(f)).OrderBy(n => n == "Default" ? "" : n, StringComparer.OrdinalIgnoreCase).ToList();
            return names;
        }
        catch { return new List<string>(); }
    }
    static readonly Dictionary<string, (nint Tex, DateTime Stamp)> themeTex = new();
    static unsafe nint DroneThemeTexture(int index)
    {
        try
        {
            var names = DroneThemes(); if (names.Count == 0) return 0;
            var name = names[Math.Clamp(index, 0, names.Count - 1)];
            var path = System.IO.Path.Combine(DroneTexDir, name + ".png");
            var stamp = File.GetLastWriteTimeUtc(path);
            if (themeTex.TryGetValue(name, out var c) && c.Stamp == stamp && c.Tex != 0 && !Unity.IsNull(c.Tex)) return c.Tex;
            var png = File.ReadAllBytes(path);
            var k = Unity.Class("UnityEngine.Texture2D"); var tex = k.New(); var two = 2;
            k.Method(".ctor", "System.Int32", "System.Int32").Invoke(tex, (nint)(&two), (nint)(&two));
            var arr = Il2Cpp.NewArray(Il2Cpp.RequireClass("mscorlib.dll", "System.Byte"), png.Length);
            png.CopyTo(new Span<byte>((void*)Il2Cpp.ArrayData(arr), png.Length));
            var conv = Il2Cpp.RequireClass("UnityEngine.ImageConversionModule.dll", "UnityEngine.ImageConversion");
            if (!conv.Method("LoadImage", "UnityEngine.Texture2D", "System.Byte[]").Invoke<bool>(0, tex, arr)) return 0;
            UnityProperties.Set(tex, "set_wrapMode", 0); UnityProperties.Set(tex, "set_filterMode", 1);
            themeTex[name] = (tex, stamp);
            return tex;
        }
        catch { return 0; }
    }
    void FreeCycleTexture(FreeLight f, int d)
    {
        var n = Math.Max(DroneTextureList(f.Dk).Count, 1);
        f.Dt = ((f.Dt + d) % n + n) % n; DroneModelDrop(f); FreeStore(f);
    }
    unsafe bool BuildDroneAsset(FreeLight f)
    {
        var a = LoadDroneAsset(); if (a == null) return false;
        var d = a.Value;
        if (droneMesh == 0 || Unity.IsNull(droneMesh))
        {
            var mk = Unity.Class("UnityEngine.Mesh"); var mesh = mk.New(); mk.Method(".ctor", 0).Invoke(mesh);
            var v3 = new Vector3[d.P.Length / 3]; var n3 = new Vector3[v3.Length]; var u2 = new Vector2[d.U.Length / 2];
            for (var i = 0; i < v3.Length; i++) { v3[i] = new Vector3(d.P[i * 3], d.P[i * 3 + 1], d.P[i * 3 + 2]); n3[i] = new Vector3(d.N[i * 3], d.N[i * 3 + 1], d.N[i * 3 + 2]); }
            for (var i = 0; i < u2.Length; i++) u2[i] = new Vector2(d.U[i * 2], d.U[i * 2 + 1]);
            var tri = new int[d.I.Length]; for (var i = 0; i < tri.Length; i++) tri[i] = d.I[i];
            SetMeshArray(mesh, "set_vertices", Unity.Class("UnityEngine.Vector3"), v3);
            SetMeshArray(mesh, "set_normals", Unity.Class("UnityEngine.Vector3"), n3);
            SetMeshArray(mesh, "set_uv", Unity.Class("UnityEngine.Vector2"), u2);
            SetMeshArray(mesh, "set_triangles", Il2Cpp.RequireClass("mscorlib.dll", "System.Int32"), tri);
            Unity.Call(mesh, "RecalculateBounds");
            droneMesh = mesh;
            droneTex = global::HankModPack.HudArt.MakeTexture(d.Tex, d.Ts, d.Ts);
        }
        var prim = 3;
        var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&prim));
        if (go == 0 || Unity.IsNull(go)) return false;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }
        var tr = Unity.Transform(go); var no = (byte)0; var zero = new Vector3(0, 0, 0); var one = new Vector3(1, 1, 1);
        Unity.Call(tr, "SetParent", f.Model!.Transform, (nint)(&no));
        Unity.Call(tr, "set_localPosition", (nint)(&zero)); Unity.Call(tr, "set_localScale", (nint)(&one));
        var mf = Unity.GetComponent(go, Unity.Class("UnityEngine.MeshFilter"));
        if (mf == 0) return false;
        Unity.Call(mf, "set_sharedMesh", droneMesh);
        var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
        if (rend != 0)
        {
            var gm = GameLitMaterial(); if (gm != 0) Unity.Call(rend, "set_sharedMaterial", gm);
            var mat = Unity.Call(rend, "get_material");
            if (mat != 0 && droneTex != 0)
            {
                Unity.Call(mat, "set_mainTexture", DroneThemeTexture(f.Dt) is var tt && tt != 0 ? tt : droneTex);
                var white = new Color(1f, 1f, 1f, 1f); Unity.Call(mat, "set_color", (nint)(&white));
            }
            var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off));
        }
        return true;
    }
    unsafe bool BuildCustomDrone(FreeLight f)
    {
        var a = CustomDroneAssets(f.Dk, f.Dt); if (a == null) return false;
        var prim = 3;
        var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&prim));
        if (go == 0 || Unity.IsNull(go)) return false;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }
        var tr = Unity.Transform(go); var no = (byte)0; var zero = new Vector3(0, 0, 0); var one = new Vector3(1, 1, 1);
        Unity.Call(tr, "SetParent", f.Model!.Transform, (nint)(&no));
        Unity.Call(tr, "set_localPosition", (nint)(&zero)); Unity.Call(tr, "set_localScale", (nint)(&one));
        var mf = Unity.GetComponent(go, Unity.Class("UnityEngine.MeshFilter")); if (mf == 0) return false;
        Unity.Call(mf, "set_sharedMesh", a.Value.Mesh);
        var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
        if (rend != 0)
        {
            var gm = GameLitMaterial(); if (gm != 0) Unity.Call(rend, "set_sharedMaterial", gm);
            var mat = Unity.Call(rend, "get_material");
            if (mat != 0) { if (a.Value.Tex != 0) Unity.Call(mat, "set_mainTexture", a.Value.Tex); var white = new Color(1f, 1f, 1f, 1f); Unity.Call(mat, "set_color", (nint)(&white)); }
            var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off));
        }
        return true;
    }
    void DroneModelBuild(FreeLight f)
    {
        DroneModelDrop(f);
        f.ModelKind = f.Dk;
        if (f.Dk == 0) return;
        try
        {
            f.Model = OwnedGameObject.Create("Hank.DroneModel " + f.Id);
            if (f.Dk >= 3)
            {
                if (BuildCustomDrone(f)) { Log("TLFX: custom drone model built"); return; }
                Log("TLFX: custom drone model unavailable: the simple drone is used instead");
            }
            else if (f.Dk == 2)
            {
                if (BuildDroneAsset(f)) { Log("TLFX: 3D drone model built"); return; }
                Log("TLFX: 3D drone model unavailable: the simple drone is used instead");
            }
            var body = new Color(0.12f, 0.12f, 0.14f, 1f); var arm = new Color(0.2f, 0.2f, 0.22f, 1f); var rotor = new Color(0.65f, 0.65f, 0.7f, 1f); var led = new Color(1f, 0.9f, 0.6f, 1f);
            ModelPrimitive(f.Model, 3, new Vector3(0, 0, 0), new Vector3(0.34f, 0.09f, 0.34f), body);
            ModelPrimitive(f.Model, 3, new Vector3(0, 0, 0), new Vector3(0.78f, 0.03f, 0.05f), arm);   // the two arms (a cross)
            ModelPrimitive(f.Model, 3, new Vector3(0, 0, 0), new Vector3(0.05f, 0.03f, 0.78f), arm);
            ModelPrimitive(f.Model, 0, new Vector3(0, -0.07f, 0), new Vector3(0.12f, 0.08f, 0.12f), led);   // the lamp under the body
            foreach (var (x, z) in new[] { (0.39f, 0f), (-0.39f, 0f), (0f, 0.39f), (0f, -0.39f) })
            {
                var motor = ModelPrimitive(f.Model, 2, new Vector3(x, 0.04f, z), new Vector3(0.07f, 0.04f, 0.07f), body);
                var prop = ModelPrimitive(f.Model, 2, new Vector3(x, 0.09f, z), new Vector3(0.34f, 0.004f, 0.34f), rotor);
                if (prop != 0) f.Rotors.Add(prop);
            }
            Log("TLFX: simple drone model built");
        }
        catch (Exception e) { LogOnce("dronemodel", e); DroneModelDrop(f); f.ModelKind = f.Dk; }
    }
    void DroneModelDrop(FreeLight f)
    {
        try { f.Model?.Dispose(); } catch { }
        f.Model = null; f.Rotors.Clear(); f.ModelKind = -1;
    }
    float spinAngle, lastModelDiag; static int riderLayer = -2; static float nextRiderTry;
    /// <summary>The layer of the rider (the camera is sure to draw it); the drone model goes on it.</summary>
    static int RiderLayer()
    {
        if (riderLayer != -2) return riderLayer;
        if (Unity.Time < nextRiderTry) return 0;
        nextRiderTry = Unity.Time + 3f;
        try
        {
            foreach (var tr in Unity.FindObjects(Unity.Class("UnityEngine.Transform")))
                if (!Unity.IsNull(tr) && Unity.Name(tr) == "QuickRigCharacter_Hips") { riderLayer = Unity.Call<int>(Unity.Call(tr, "get_gameObject"), "get_layer"); return riderLayer; }
        }
        catch { }
        return 0;
    }
    void DroneModelTick(FreeLight f, float dt, float t)
    {
        try
        {
            if (f.ModelKind != f.Dk || (f.Dk != 0 && (f.Model == null || Unity.IsNull(f.Model.Target)))) DroneModelBuild(f);
            if (f.Model == null || f.Dk == 0) return;
            var yawDeg = followHeading * 180f / (float)Math.PI;
            var roll = -Math.Clamp(followBank / 90f, -1f, 1f) * f.Db;
            var pitch = Math.Clamp(followSpeed / 25f, 0f, 1f) * 12f;   // leans forward when flying fast
            var rot = Euler(pitch, yawDeg, roll);
            var pos = f.Pos + new Vector3(0, 0.05f, 0); var sc = new Vector3(f.Dz, f.Dz, f.Dz);
            var tr = f.Model.Transform;
            Unity.Call(tr, "set_position", (nint)(&pos)); Unity.Call(tr, "set_rotation", (nint)(&rot)); Unity.Call(tr, "set_localScale", (nint)(&sc));
            spinAngle = (spinAngle + 1800f * dt) % 360f;
            foreach (var r in f.Rotors) { if (Unity.IsNull(r)) continue; var q = Euler(0, spinAngle, 0); Unity.Call(r, "set_localRotation", (nint)(&q)); }
            var act = (byte)(f.On && !DroneHidden(f) ? 1 : 0); Unity.Call(f.Model.Target, "SetActive", (nint)(&act));
            if (f.ModelLayer != RiderLayer()) { f.ModelLayer = RiderLayer(); foreach (var ct in Unity.GetComponentsInChildren(f.Model.Target, Unity.Class("UnityEngine.Transform"), true)) { try { var lay = f.ModelLayer; Unity.Call(Unity.Call(ct, "get_gameObject"), "set_layer", (nint)(&lay)); } catch { } } }
            if (t - lastModelDiag > 3f)
            {
                lastModelDiag = t;
                try
                {
                    var cp = new Vector3(0, 0, 0); var camName = "?";
                    try { foreach (var cc in Unity.FindObjects(Unity.Class("UnityEngine.Camera"))) { if (Unity.IsNull(cc) || !Unity.Call<bool>(cc, "get_enabled")) continue; camName = Unity.Name(cc); cp = Unity.Call<Vector3>(Unity.Call(cc, "get_transform"), "get_position"); break; } } catch { }
                    var vis = "?"; var lay = -1; var en = "?";
                    foreach (var rd in Unity.GetComponentsInChildren(f.Model.Target, Unity.Class("UnityEngine.Renderer"), true)) { vis = Unity.Call<bool>(rd, "get_isVisible").ToString(); en = Unity.Call<bool>(rd, "get_enabled").ToString(); lay = Unity.Call<int>(Unity.Call(rd, "get_gameObject"), "get_layer"); break; }
                    Log($"TLFX: drone model diag: pos={f.Pos.X:F1},{f.Pos.Y:F1},{f.Pos.Z:F1} camera[{camName}]={cp.X:F1},{cp.Y:F1},{cp.Z:F1} dist={(cp - f.Pos).Magnitude:F1} scale={f.Dz:F2} on={f.On} renderer enabled={en} visible={vis} layer={lay}");
                }
                catch (Exception e) { LogOnce("dronediag", e); }
            }
        }
        catch (Exception e) { LogOnce("dronetick", e); }
    }
    /// <summary>Blinking lights (rate in Hz and on-time in %): the light is switched on and off from the replay's clock, so a clip shows the same blinking.</summary>
    unsafe void BlinkTick()
    {
        var clk = SwayClock();
        foreach (var l in freeLights)
        {
            if (l.Comp == 0 || Unity.IsNull(l.Comp)) continue;
            if (l.Bk > 0.01f) { var on = (byte)(l.On && (clk * l.Bk) % 1f < Math.Clamp(l.Bd, 1f, 99f) / 100f ? 1 : 0); Unity.Call(l.Comp, "set_enabled", (nint)(&on)); l.Blinking = true; }
            else if (l.Blinking) { l.Blinking = false; FreeApply(l); }
        }
        global::HankModPack.CustomObjectsStore.BlinkTick(clk);
    }
    void FreeAimTick()
    {
        try { BlinkTick(); } catch (Exception e) { LogOnce("blink", e); }
        GameDroneIdle();
        if (ObjectsBusy) { foreach (var sd in freeLights.Where(l => l.Sdr || l.Follow)) DroneModelTick(sd, 0f, Unity.Time); return; }   // objects menu open: placed drones stay perfectly still (their model is still built and shown)
        foreach (var sd in freeLights.Where(l => l.Sdr && !l.Follow)) DroneModelTick(sd, Math.Min(Unity.DeltaTime, 0.1f), Unity.Time);
        var swaying = freeLights.Any(l => l.Go != null && (l.Sw > 0.01f || l.Sx > 0.01f));
        var gd = GameDroneFlying();
        if (!swaying && !gd && !freeLights.Any(l => l.AimRider || l.Follow)) { followHave = false; return; }
        if (inReplay) foreach (var l in freeLights) if (!l.Follow) DroneEval(l);   // sway keyed in the replay (drones evaluate theirs themselves)
        var haveRider = (gd || freeLights.Any(l => l.AimRider || l.Follow)) && RiderPoint(out _);
        Vector3 pt = default;
        if (haveRider) { RiderPoint(out pt); FreeFollowTick(pt); }
        if (swaying) foreach (var l in freeLights.Where(l => l.Go != null && !l.Follow && !(haveRider && l.AimRider) && (l.Sw > 0.01f || l.Sx > 0.01f))) FreePlace(l);
        if (!haveRider || !freeLights.Any(l => l.AimRider)) return;
        foreach (var f in freeLights.Where(l => l.AimRider && !l.Follow && l.Go != null))
        {
            var d = pt - f.Pos; var flat = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
            if (d.X * d.X + d.Y * d.Y + d.Z * d.Z < 0.01f) continue;
            f.Rot = YawPitchQuat((float)Math.Atan2(d.X, d.Z), (float)Math.Atan2(-d.Y, flat));
            FreePlace(f);
        }
    }
    static (float Yaw, float Pitch) FreeAngles(Quaternion q)
    {
        var fx = 2 * (q.X * q.Z + q.W * q.Y); var fy = 2 * (q.Y * q.Z - q.W * q.X); var fz = 1 - 2 * (q.X * q.X + q.Y * q.Y);
        return ((float)(Math.Atan2(fx, fz) * 180 / Math.PI), (float)(Math.Asin(Math.Clamp(-fy, -1f, 1f)) * 180 / Math.PI));
    }
    void FreeSetAngles(FreeLight f, float yaw, float pitch)
    {
        f.Rot = YawPitchQuat(yaw * (float)Math.PI / 180f, pitch * (float)Math.PI / 180f); FreePlace(f); FreeStore(f);
    }
    void FreeNudge(FreeLight f, int axis, float delta)
    {
        f.Pos = new Vector3(f.Pos.X + (axis == 0 ? delta : 0), f.Pos.Y + (axis == 1 ? delta : 0), f.Pos.Z + (axis == 2 ? delta : 0));
        FreePlace(f); FreeStore(f);
    }
    void FreeSetPos(FreeLight f, int axis, float v)
    {
        f.Pos = new Vector3(axis == 0 ? v : f.Pos.X, axis == 1 ? v : f.Pos.Y, axis == 2 ? v : f.Pos.Z); FreePlace(f); FreeStore(f);
    }
    void FreeToggleAim(FreeLight f) { f.AimRider = !f.AimRider; FreeStore(f); }
    // The drone's settings are effect-keyframe values: set one at the playhead and it becomes a keyframe there; between keyframes the drone blends from one setting to the next.
    static readonly string[] DroneKeys = { "Dd", "Da", "Dg", "Dm", "Dr", "Dl", "Do", "Dh", "Db", "Ds", "Dz", "Sw", "Sv", "Sx" };
    void DroneWrite(FreeLight f, int i, float v)
    {
        if (!inReplay) return;
        var k = SelOrCreate(); k.D.Fx[FreeLabel(f.Id, DroneKeys[i])] = v; dirty = true; SyncKeyframes();
    }
    void DroneEval(FreeLight f)
    {
        for (var i = 0; i < DroneKeys.Length; i++)
            if (EvalSky(FreeLabel(f.Id, DroneKeys[i])) is { } v) SetDroneField(f, i, v);
    }
    static void SetDroneField(FreeLight f, int i, float v)
    {
        switch (i) { case 0: f.Dd = v; break; case 1: f.Da = v; break; case 2: f.Dg = v; break; case 3: f.Dm = v; break; case 4: f.Dr = v; break; case 5: f.Dl = v; break; case 6: f.Do = v; break; case 7: f.Dh = v; break; case 8: f.Db = v; break; case 9: f.Ds = v; break; case 10: f.Dz = v; break; case 11: f.Sw = v; break; case 12: f.Sv = v; break; default: f.Sx = v; break; }
    }
    /// <summary>Static / Static but looking at the rider (its camera view, model and light turn to follow the player) / Follows the rider.</summary>
    void FreeCycleMode(FreeLight f, int d)
    {
        var cur = f.Follow ? 2 : f.AimRider ? 1 : 0; var next = ((cur + d) % 3 + 3) % 3;
        if (cur == 2) FreeToggleFollow(f);   // back to static (the drone stays where it is)
        if (next == 2) { if (!f.Follow) FreeToggleFollow(f); return; }
        f.AimRider = next == 1; f.Keep = true; f.DInit = false; FreeStore(f);
    }
    void FreeToggleFollow(FreeLight f)
    {
        f.Follow = !f.Follow; f.DInit = false;
        if (f.Follow) { f.Keep = true; f.AimRider = true; for (var i = 0; i < DroneKeys.Length; i++) DroneWrite(f, i, DroneGet(f, i)); } else DroneModelDrop(f);   // a drone stays in the game too, and looks at the rider
        FreeStore(f);
    }
    void FreeSetDrone(FreeLight f, int i, float v) { SetDroneField(f, i, v); DroneWrite(f, i, v); if (i >= 11) { FreePlace(f); FreeStore(f); } }
    // Sway of the light itself (any free light, drone or not): the beam wanders in angle and the light drifts in position, like a hand-held lamp.
    static readonly (string Name, float Min, float Max, float Step, int Dec)[] SwaySliders =
    {
        ("Sway angle (deg)", 0f, 180f, 1f, 0), ("Sway speed (Hz)", 0.05f, 8f, 0.05f, 2), ("Sway position (m)", 0f, 30f, 0.25f, 2),
    };
    void FreeCycleModel(FreeLight f, int d) { f.Dt = 0; f.Dk = ((f.Dk + d) % DroneModelNames.Length + DroneModelNames.Length) % DroneModelNames.Length; FreeStore(f); }
    // The same settings as the Drone camera, so a drone light and the drone camera are set alike.
    static readonly (string Name, float Min, float Max, float Step, int Dec)[] DroneSliders =
    {
        ("Distance (m)", 1f, 40f, 0.5f, 1), ("Altitude above the rider (m)", -5f, 40f, 0.5f, 1), ("Angle around the rider (deg)", 0f, 360f, 5f, 0), ("Aim height on the rider (m)", -0.5f, 2f, 0.05f, 2),
        ("Reactivity (low = lazy drone)", 0.5f, 8f, 0.5f, 1), ("Lead-ahead %", 0f, 100f, 5f, 0), ("Orbit around the rider (deg / s)", -60f, 60f, 1f, 0), ("Hover drift %", 0f, 100f, 5f, 0),
        ("Bank into turns (deg)", 0f, 30f, 1f, 0), ("Shake %", 0f, 100f, 5f, 0), ("Model size", 0.2f, 5f, 0.1f, 1),
    };
    static float DroneGet(FreeLight f, int i) => i switch { 0 => f.Dd, 1 => f.Da, 2 => f.Dg, 3 => f.Dm, 4 => f.Dr, 5 => f.Dl, 6 => f.Do, 7 => f.Dh, 8 => f.Db, 9 => f.Ds, 10 => f.Dz, 11 => f.Sw, 12 => f.Sv, _ => f.Sx };

    float freeAhead = 10f;
    /// <summary>Moves a free light along the camera's own axes (0 forward, 1 right, 2 up), so it can be put anywhere without moving the camera or making keyframes.</summary>
    void FreeMoveRel(FreeLight f, int axis, float meters)
    {
        var cam = ResolveCamera(0); if (cam == 0 || Unity.IsNull(cam)) return;
        var tr = Unity.Transform(cam);
        var q = Unity.Call<Quaternion>(tr, "get_rotation");
        var dir = Rotate(q, axis == 0 ? new Vector3(0, 0, 1) : axis == 1 ? new Vector3(1, 0, 0) : new Vector3(0, 1, 0));
        f.Pos = new Vector3(f.Pos.X + dir.X * meters, f.Pos.Y + dir.Y * meters, f.Pos.Z + dir.Z * meters);
        FreePlace(f); FreeStore(f);
    }
    /// <summary>A new light straight ahead of the camera at the "place distance", aiming back at the camera's view (so one can be set up anywhere in view).</summary>
    void FreeAddAhead()
    {
        FreeAdd();
        if (FreeCur() is { } f)
        {
            // From the camera's own position, along where it looks (the new light starts at the camera, so ahead = camera + forward * distance).
            var cam = ResolveCamera(0); if (cam == 0 || Unity.IsNull(cam)) return;
            var tr = Unity.Transform(cam);
            var cp = Unity.Call<Vector3>(tr, "get_position"); var cq = Unity.Call<Quaternion>(tr, "get_rotation");
            var fw = Rotate(cq, new Vector3(0, 0, 1));
            f.Pos = new Vector3(cp.X + fw.X * freeAhead, cp.Y + fw.Y * freeAhead, cp.Z + fw.Z * freeAhead);
            f.Rot = cq;
            FreePlace(f); FreeStore(f);
            Log($"TLFX: free light {f.Id} placed {freeAhead} m ahead of the camera");
        }
    }
    void FreeDuplicate(FreeLight f)
    {
        FreeAdd();
        if (FreeCur() is not { } n || ReferenceEquals(n, f)) return;
        n.Type = f.Type; n.I = f.I; n.R = f.R; n.B = f.B; n.S = f.S; n.Cr = f.Cr; n.Cg = f.Cg; n.Cb = f.Cb; n.Shadows = f.Shadows; n.Lens = f.Lens; n.Pos = f.Pos + new Vector3(0.5f, 0, 0); n.Rot = f.Rot; n.On = f.On; n.Follow = f.Follow; n.Sdr = f.Sdr; n.Dt = f.Dt; n.Lm = f.Lm; n.Ls = f.Ls; n.Dd = f.Dd; n.Da = f.Da; n.Dg = (f.Dg + 60f) % 360f; n.Dm = f.Dm; n.Dr = f.Dr; n.Dl = f.Dl; n.Do = f.Do; n.Dh = f.Dh; n.Db = f.Db; n.Ds = f.Ds; n.Dk = f.Dk; n.Dz = f.Dz; n.Keep = f.Keep; n.AimRider = f.AimRider;
        FreePlace(n); FreeApply(n); FreeStore(n);
    }


    // ================= saved sets of free lights (per map) =================
    // A set is every free light of the moment (position, aim, colour, lens, drone settings...) saved under a name for the current map, to be put back later in any replay or game on that map.
    static string LightSetsFile => Path.Combine(RickBackflip.Shared.PackDir, "Light Sets.json");
    string lightSetName = "";
    int lightSetPick;
    JsonObject LightSetsRead()
    {
        try { if (File.Exists(LightSetsFile) && JsonNode.Parse(File.ReadAllText(LightSetsFile)) is JsonObject o) return o; } catch (Exception e) { LogOnce("lsread", e); }
        return new JsonObject();
    }
    void LightSetsWrite(JsonObject root)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(LightSetsFile)!); File.WriteAllText(LightSetsFile, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception e) { LogOnce("lswrite", e); }
    }
    List<string> LightSetNames()
    {
        var map = ""; try { map = MapName(); } catch { }
        return LightSetsRead()[map] is JsonObject m ? m.Select(kv => kv.Key).ToList() : new List<string>();
    }
    string LightSetsInfo() { var n = LightSetNames(); return n.Count == 0 ? "No saved set for this map yet." : $"{n.Count} saved set(s) for this map."; }
    string LightSetsLast = "";
    void LightSetSave(string name)
    {
        try
        {
            if (freeLights.Count == 0) { LightSetsLast = "Nothing to save: no free light."; return; }
            var map = MapName(); name = (name ?? "").Trim();
            var names = LightSetNames();
            if (name.Length == 0) { var i = 1; while (names.Contains("Lights " + i)) i++; name = "Lights " + i; }
            var arr = new JsonArray();
            foreach (var f in freeLights)
            {
                var o = new JsonObject();
                var v = FreeValues(f);
                for (var i = 0; i < FreeFields.Length; i++) o[FreeFields[i]] = v[i];
                for (var i = 0; i < DroneKeys.Length; i++) o[DroneKeys[i]] = DroneGet(f, i);
                arr.Add(o);
            }
            var root = LightSetsRead();
            if (root[map] is not JsonObject m) { m = new JsonObject(); root[map] = m; }
            m[name] = arr;
            LightSetsWrite(root);
            lightSetPick = LightSetNames().IndexOf(name);
            LightSetsLast = $"Saved '{name}' ({freeLights.Count} lights).";
            Log($"TLFX: light set '{name}' saved for map '{map}' ({freeLights.Count} lights)");
        }
        catch (Exception e) { LogOnce("lssave", e); LightSetsLast = "Could not save."; }
    }
    void LightSetLoad(string name, bool replace)
    {
        try
        {
            var map = MapName();
            if (LightSetsRead()[map] is not JsonObject m || m[name] is not JsonArray arr) { LightSetsLast = "Set not found."; return; }
            if (replace) FreeClear();
            var count = 0;
            foreach (var node in arr)
            {
                if (node is not JsonObject o) continue;
                float G(string n, float d) => o[n] is { } x ? (float)x.GetValue<double>() : d;
                var id = ++freeCount;
                foreach (var k in keys) foreach (var l in k.D.Fx.Keys) if (l.StartsWith("Free/") && int.TryParse(l.Split('/')[1], out var oid) && oid >= id) { id = oid + 1; freeCount = id; }
                while (freeLights.Any(x => x.Id == id)) id = ++freeCount;
                var f = new FreeLight
                {
                    Id = id, Frame = (int)curFrame, Pos = new Vector3(G("X", 0), G("Y", 0), G("Z", 0)), Rot = new Quaternion(G("Qx", 0), G("Qy", 0), G("Qz", 0), G("Qw", 1)),
                    I = G("I", 4), R = G("R", 80), B = G("B", 100), S = G("S", 0.2f), Cr = G("Cr", 1), Cg = G("Cg", 1), Cb = G("Cb", 1), Type = (int)G("T", 0), Shadows = (int)G("Sh", 2),
                    On = G("On", 1) > 0.5f, AimRider = G("Ar", 0) > 0.5f, Keep = inReplay ? G("Kp", 0) > 0.5f : true, Lens = (int)G("Ln", 0), Follow = G("Fw", 0) > 0.5f, Sdr = G("Sd", 0) > 0.5f, Dt = (int)G("Dt", 0), Lm = (int)G("Lm", 0), Ls = G("Ls", 1f), Vw = G("Vw", 0) > 0.5f, Dk = (int)G("Dk", 1),
                };
                for (var i = 0; i < DroneKeys.Length; i++) SetDroneField(f, i, G(DroneKeys[i], DroneGet(f, i)));
                FreeSpawn(f); FreePlace(f); FreeApply(f); freeLights.Add(f); freeSel = freeLights.Count - 1; count++;
                if (inReplay)
                {
                    FreeStore(f);   // kept in an effect keyframe at the playhead: it shows on the FX timeline and is saved with the clip
                    if (f.Follow) for (var i = 0; i < DroneKeys.Length; i++) DroneWrite(f, i, DroneGet(f, i));
                }
            }
            LightSetsLast = $"Loaded '{name}' ({count} lights).";
            Log($"TLFX: light set '{name}' loaded ({count} lights, {(replace ? "replacing" : "added to")} the current ones)");
        }
        catch (Exception e) { LogOnce("lsload", e); LightSetsLast = "Could not load."; }
    }
    void LightSetDelete(string name)
    {
        try
        {
            var map = MapName(); var root = LightSetsRead();
            if (root[map] is JsonObject m && m.Remove(name)) { if (m.Count == 0) root.Remove(map); LightSetsWrite(root); LightSetsLast = $"Deleted '{name}'."; lightSetPick = 0; }
        }
        catch (Exception e) { LogOnce("lsdel", e); }
    }
    (string Name, long Until) lightSetArmed;
    void LightSetDeleteArmed(string name)
    {
        if (lightSetArmed.Name == name && Environment.TickCount64 < lightSetArmed.Until) { lightSetArmed = ("", 0); LightSetDelete(name); }
        else { lightSetArmed = (name, Environment.TickCount64 + 5000); LightSetsLast = $"Press again to delete '{name}'."; }
    }
    void LightSetRows(List<WRow> r)
    {
        var names = LightSetNames(); lightSetPick = names.Count == 0 ? 0 : Math.Clamp(lightSetPick, 0, names.Count - 1);
        r.Add(new("Save the lights as a new set", "", -1f, false, null, null, () => LightSetSave("")));
        if (names.Count == 0) { r.Add(new(LightSetsLast.Length > 0 ? LightSetsLast : "No saved set for this map yet", "", -1f, false, null, null, null)); return; }
        var cur = names[lightSetPick];
        r.Add(new("Saved set", $"\u25C4 {cur} ({lightSetPick + 1}/{names.Count}) \u25BA", -1f, false, (d, m) => lightSetPick = ((lightSetPick + Math.Sign(d)) % names.Count + names.Count) % names.Count, null, () => lightSetPick = (lightSetPick + 1) % names.Count));
        r.Add(new("Load this set (replaces the lights)", "", -1f, false, null, null, () => LightSetLoad(cur, true)));
        r.Add(new("Load this set (adds to the lights)", "", -1f, false, null, null, () => LightSetLoad(cur, false)));
        r.Add(new("Overwrite this set with the current lights", "", -1f, false, null, null, () => LightSetSave(cur)));
        r.Add(new(lightSetArmed.Name == cur && Environment.TickCount64 < lightSetArmed.Until ? "Press again to delete this set" : "Delete this set", "", -1f, false, null, null, () => LightSetDeleteArmed(cur)));
        if (LightSetsLast.Length > 0) r.Add(new(LightSetsLast, "", -1f, false, null, null, null));
    }

    // ---- the drone from the object dropper (Custom objects > Tools > Drone): a static drone light, placed / turned in the dropper and set with the same rows as in this editor.
    // It stays still while the objects menu is open (no sway, no aiming at the rider, no spinning rotors) and behaves as usual back in the game.
    static bool ObjectsBusy => HankModPack.CustomObjectsStore.Active;
    FreeLight? DroneObjGet(int id) => freeLights.FirstOrDefault(l => l.Id == id);
    internal static bool DroneObjExists(int id) => current?.DroneObjGet(id) != null;
    internal static int DroneObjCreate(Vector3 pos, Quaternion rot)
    {
        var t = current; if (t == null) return 0;
        try
        {
            var before = t.freeLights.Count; t.FreeAddStaticDrone();
            if (t.freeLights.Count <= before) return 0;
            var f = t.freeLights[^1]; f.Pos = pos; f.Rot = rot; t.FreePlace(f); return f.Id;
        }
        catch (Exception e) { t.LogOnce("droneobj", e); return 0; }
    }
    internal static void DroneObjPlace(int id, Vector3 pos, Quaternion rot) { var t = current; var f = t?.DroneObjGet(id); if (t == null || f == null) return; f.Pos = pos; f.Rot = rot; t.FreePlace(f); }
    internal static void DroneObjRemove(int id) { var t = current; if (t == null) return; var i = t.freeLights.FindIndex(l => l.Id == id); if (i >= 0) t.FreeRemove(i); }
    internal static List<(string L, string V, Action<int, float>? Adj, Action? Press)> DroneObjRows(int id)
    {
        var res = new List<(string, string, Action<int, float>?, Action?)>();
        var t = current; var f = t?.DroneObjGet(id); if (t == null || f == null) return res;
        t.freeSel = t.freeLights.IndexOf(f);
        WRow Sl(string label, float cur, float min, float max, float step, int dec, bool mod, Action<float> set, Action? reset = null)
            => new(label, cur.ToString(dec == 0 ? "0" : "0." + new string('#', dec), System.Globalization.CultureInfo.InvariantCulture), 0, mod, (d, m) => set(Math.Clamp(cur + d * step * m, min, max)), reset, null);
        res.Add(("Drone mode", "\u25C4 " + (f.Follow ? "Follows the rider" : f.AimRider ? "Static, watches the rider" : "Static") + " \u25BA", (d, m) => { if (d != 0) t.FreeCycleMode(f, d > 0 ? 1 : -1); }, () => t.FreeCycleMode(f, 1)));
        foreach (var w in t.FreeRows(Sl, true))
        {
            if (w.L.StartsWith("Place a") || w.L.StartsWith("Game drone") || w.L == "Move to the camera" || w.L == "Remove this light" || w.L.StartsWith("No drone light") || w.L.StartsWith("No free light")) continue;
            if (w.L == "Light" && w.V.Contains(" / ")) continue;   // the selector between several drones
            var adj = w.Adjust; res.Add((w.L, w.V, adj == null ? null : (d, m) => adj(d, m), w.Next ?? w.Reset));
        }
        return res;
    }

    void FreeAddStaticDrone()
    {
        FreeAdd();
        if (FreeCur() is { } f)
        {
            f.Sdr = true; f.Keep = true; f.Dk = 2; f.Dt = 0;   // the Hank drone skin (not the simple one)
            // not inside the camera: 6 m ahead of where it looks (the drone model would fill the screen)
            try { var cam = ResolveCamera(0); if (cam != 0 && !Unity.IsNull(cam)) { var fw = Rotate(f.Rot, new Vector3(0, 0, 1)); f.Pos = new Vector3(f.Pos.X + fw.X * 6f, f.Pos.Y + fw.Y * 6f, f.Pos.Z + fw.Z * 6f); FreePlace(f); } } catch { }
            FreeStore(f);
        }
    }   // a drone that stays where it is (and shows its model)
    void FreeAddStaticRider() { FreeAdd(); if (FreeCur() is { } f) { f.AimRider = true; f.Keep = true; FreeStore(f); } }   // an ordinary light that stays put and always looks at the rider
    void FreeAddDrone() { FreeAdd(); if (FreeCur() is { } f && !f.Follow) FreeToggleFollow(f); }
    void FreeAdd()
    {
        try
        {
            var f = new FreeLight { Id = ++freeCount, Frame = (int)curFrame };
            foreach (var o in keys) foreach (var l in o.D.Fx.Keys) if (l.StartsWith("Free/") && int.TryParse(l.Split('/')[1], out var id) && id >= f.Id) { f.Id = id + 1; freeCount = f.Id; }
            f.I = LampLive("Intensity"); f.R = LampLive("Range"); f.B = LampLive("Beam"); f.S = LampLive("Soft"); f.Type = lampType; f.Shadows = lampShadows;
            if (lamps.TryGetValue("Cam Lamp", out var cl)) { f.Cr = cl.R; f.Cg = cl.G; f.Cb = cl.B; }
            FreeSpawn(f);
            FreeMoveToCamera(f); FreeApply(f);
            freeLights.Add(f); freeSel = freeLights.Count - 1;
            Log($"TLFX: Free light {f.Id} placed at the camera (FX keyframe at frame {f.Frame})");
        }
        catch (Exception e) { LogOnce("freeadd", e); }
    }
    void FreeSpawn(FreeLight f)
    {
        f.Go = OwnedGameObject.Create("Hank.FreeLight " + f.Id);
        f.Comp = f.Go.AddComponent("UnityEngine.Light");
    }

    /// <summary>Destroys the light object only (the keyframe data stays).</summary>
    unsafe void FreeDespawn(FreeLight f)
    {
        try { if (f.Comp != 0 && !Unity.IsNull(f.Comp)) { var off = (byte)0; Unity.Call(f.Comp, "set_enabled", (nint)(&off)); } f.Go?.Dispose(); } catch { }
        DroneModelDrop(f); LampModelDrop(f);
        f.Go = null; f.Comp = 0;
    }
    /// <summary>Removes the light and its keyframe data.</summary>
    void FreeRemove(int i)
    {
        if (i < 0 || i >= freeLights.Count) return;
        var f = freeLights[i];
        FreeDespawn(f); freeLights.RemoveAt(i); freeSel = Math.Clamp(freeSel, 0, Math.Max(0, freeLights.Count - 1));
        var pre = $"Free/{f.Id}/";
        foreach (var o in keys) foreach (var l in o.D.Fx.Keys.Where(x => x.StartsWith(pre)).ToList()) o.D.Fx.Remove(l);
        dirty = true; SyncKeyframes();
    }
    void FreeClear() { while (freeLights.Count > 0) FreeRemove(freeLights.Count - 1); }
    /// <summary>On leaving the replay: lights set to "Leave in game" stay where they are (they keep lighting while playing); the others go.</summary>
    void FreeDespawnAll() { for (var i = freeLights.Count - 1; i >= 0; i--) { var f = freeLights[i]; if (f.Keep && f.Comp != 0 && !Unity.IsNull(f.Comp)) continue; FreeDespawn(f); freeLights.RemoveAt(i); } }
    void FreeToggleKeep(FreeLight f) { f.Keep = !f.Keep; FreeStore(f); }

    /// <summary>Keeps the lights in step with the keyframes: a light appears for each "Free/n" in a keyframe and goes when its keyframe data is gone.</summary>
    void FreeReconcile()
    {
        if (Unity.Time < nextFreeScan) return;
        nextFreeScan = Unity.Time + 0.5f;
        var seen = new Dictionary<int, (FxKey K, Dictionary<string, float> V)>();
        foreach (var o in keys)
            foreach (var kv in o.D.Fx)
            {
                if (!kv.Key.StartsWith("Free/")) continue;
                var parts = kv.Key.Split('/'); if (parts.Length != 3 || !int.TryParse(parts[1], out var id) || id < 0) continue;   // Free/-1 is the game drone's own keyed data: it must not come back as a drone light that flies with the rider
                if (!seen.TryGetValue(id, out var e)) seen[id] = e = (o, new());
                e.V[parts[2]] = kv.Value;
            }
        for (var i = freeLights.Count - 1; i >= 0; i--)
        {
            var f = freeLights[i];
            if (!seen.ContainsKey(f.Id)) { FreeDespawn(f); freeLights.RemoveAt(i); continue; }
            if (f.Comp == 0 || Unity.IsNull(f.Comp)) { try { FreeSpawn(f); FreePlace(f); FreeApply(f); } catch (Exception e) { LogOnce("freerespawn", e); } }
        }
        foreach (var (id, e) in seen)
        {
            if (freeLights.Any(x => x.Id == id)) continue;
            float G(string n, float d) => e.V.TryGetValue(n, out var x) ? x : d;
            var f = new FreeLight
            {
                Id = id, Frame = e.K.Frame, Pos = new Vector3(G("X", 0), G("Y", 0), G("Z", 0)), Rot = new Quaternion(G("Qx", 0), G("Qy", 0), G("Qz", 0), G("Qw", 1)),
                I = G("I", 4), R = G("R", 80), B = G("B", 100), S = G("S", 0.2f), Cr = G("Cr", 1), Cg = G("Cg", 1), Cb = G("Cb", 1), Type = (int)G("T", 0), Shadows = (int)G("Sh", 2), On = G("On", 1) > 0.5f, AimRider = G("Ar", 0) > 0.5f, Keep = G("Kp", 0) > 0.5f, Lens = (int)G("Ln", 0), Follow = G("Fw", 0) > 0.5f, Sdr = G("Sd", 0) > 0.5f, Dt = (int)G("Dt", 0), Lm = (int)G("Lm", 0), Ls = G("Ls", 1f), Vw = G("Vw", 0) > 0.5f, Dd = G("Dd", 6), Da = G("Da", 4), Dg = G("Dg", 180), Dm = G("Dm", 0.4f), Dr = G("Dr", 2), Dl = G("Dl", 70), Do = G("Do", 0), Dh = G("Dh", 40), Db = G("Db", 12), Ds = G("Ds", 10), Dk = (int)G("Dk", 1), Dz = G("Dz", 1),
            };
            try { FreeSpawn(f); FreePlace(f); FreeApply(f); freeLights.Add(f); freeCount = Math.Max(freeCount, id); Log($"TLFX: Free light {id} restored from its keyframe"); }
            catch (Exception ex) { LogOnce("freerestore", ex); }
        }
    }

    /// <summary>Deletes the game's own camera keyframe at the playhead (the effect keyframe with the free light is kept).</summary>
    void DeleteGameKeyframeHere()
    {
        try
        {
            var list = Recorder.Instance.Clip.Raw.bdkr; var gk = GameKeyframes();
            if (list == 0 || gk.Count == 0) { Log("TLFX: no game keyframe to delete"); return; }
            var best = -1; var bd = 1e9f;
            for (var i = 0; i < gk.Count; i++) { var d = Math.Abs(gk[i].bdme - curFrame); if (d < bd) { bd = d; best = i; } }
            if (gk.Count < 2 || bd > Math.Max(8f, fullFrames * 0.02f)) { Log($"TLFX: no game keyframe near the playhead (nearest {bd:0} frames away, {gk.Count} in total); a replay needs at least one"); return; }
            var target = gk[best].Ptr; var n = Unity.Call<int>(list, "get_Count");
            for (var i = 0; i < n; i++)
            {
                var it = Unity.Call(list, "get_Item", (nint)(&i));
                if (it == target) { Unity.Call(list, "RemoveAt", (nint)(&i)); Log($"TLFX: game keyframe at frame {gk[best].bdme} deleted"); return; }
            }
        }
        catch (Exception e) { LogOnce("delgamekf", e); }
    }

    FreeLight? FreeCur() => freeLights.Count == 0 ? null : freeLights[Math.Clamp(freeSel, 0, freeLights.Count - 1)];

    static readonly (string Name, float Min, float Max, float Step, int Dec)[] FreeSliders =
    {
        ("Intensity", 0f, 500f, 0.5f, 1), ("Range (m)", 5f, 3000f, 5f, 0), ("Beam width (deg)", 3f, 170f, 1f, 0), ("Edge softness", 0f, 1f, 0.02f, 2),
        ("Red", 0f, 1f, 0.02f, 2), ("Green", 0f, 1f, 0.02f, 2), ("Blue", 0f, 1f, 0.02f, 2),
    };
    static float FreeGet(FreeLight f, int i) => i switch { 0 => f.I, 1 => f.R, 2 => f.B, 3 => f.S, 4 => f.Cr, 5 => f.Cg, _ => f.Cb };
    void FreeSetV(FreeLight f, int i, float v)
    {
        var q = FreeSliders[i]; v = Math.Clamp(v, q.Min, q.Max);
        switch (i) { case 0: f.I = v; break; case 1: f.R = v; break; case 2: f.B = v; break; case 3: f.S = v; break; case 4: f.Cr = v; break; case 5: f.Cg = v; break; default: f.Cb = v; break; }
        FreeApply(f); FreeStore(f);
    }
    void FreeLens(FreeLight f, int idx)
    {
        idx = ((idx % LampPresets.Length) + LampPresets.Length) % LampPresets.Length; freeLens = idx;
        var pr = LampPresets[idx]; f.Type = pr.Type; f.I = pr.I; f.R = pr.R; f.B = pr.B; f.S = pr.S; f.Cr = pr.Cr; f.Cg = pr.Cg; f.Cb = pr.Cb; FreeApply(f); FreeStore(f);
    }
    int freeLens;

    /// <summary>Rows for the "Free Light" tab of the effects window.</summary>
    /// <summary>The lights of one list: the free lights (drone = false) or the drone lights (drone = true), as indexes into freeLights.</summary>
    List<int> FreeIdx(bool drone) => Enumerable.Range(0, freeLights.Count).Where(i => (freeLights[i].Follow || freeLights[i].Sdr) == drone).ToList();
    /// <summary>Selects the previous / next light of the list (L1 / R1).</summary>
    void FreeStepSel(int step, bool drone)
    {
        var idx = FreeIdx(drone); if (idx.Count == 0) return;
        var pos = idx.IndexOf(freeSel); if (pos < 0) pos = 0;
        freeSel = idx[((pos + step) % idx.Count + idx.Count) % idx.Count];
    }

    List<WRow> FreeRows(Func<string, float, float, float, float, int, bool, Action<float>, Action?, WRow> sl, bool drone = false)
    {
        var r = new List<WRow>();
        if (!drone) LightSetRows(r);
        if (!drone) r.Add(new("Place a light here", "", -1f, false, null, null, FreeAdd));
        if (drone)
        {
            r.Add(new("Place a drone light (follows the rider)", "", -1f, false, null, null, FreeAddDrone));
            r.Add(new("Place a static drone light", "", -1f, false, null, null, FreeAddStaticDrone));
            var vn = DroneViewNames(); var vi = Math.Clamp(DroneViewIndex(), 0, vn.Count - 1);
            r.Add(new("Drone view", "\u25C4 " + vn[vi] + " \u25BA", -1f, false, (d, m) => DroneViewStep(Math.Sign(d)), null, () => DroneViewStep(1)));
            if (HankModPack.ReplayCameraMod.Instance is { } dv && dv.Mode == "Drone view")
            {
                r.Add(sl("Drone view: field of view (0 = the game's)", dv.DvFov, 0f, 150f, 1f, 0, false, v => dv.Set("dv_fov", v), null));
                r.Add(sl("Drone view: tilt up / down (deg)", dv.DvPitch, -60f, 60f, 1f, 0, false, v => dv.Set("dv_pitch", v), null));
                r.Add(sl("Drone view: turn left / right (deg)", dv.DvYaw, -90f, 90f, 1f, 0, false, v => dv.Set("dv_yaw", v), null));
                r.Add(sl("Drone view: horizon tilt (deg)", dv.DvRoll, -45f, 45f, 1f, 0, false, v => dv.Set("dv_roll", v), null));
                r.Add(sl("Drone view: smoothness (s, 0 = instant)", dv.DvSmooth, 0f, 2f, 0.05f, 2, false, v => dv.Set("dv_smooth", v), null));
            }
            if (HankModPack.ReplayCameraMod.Instance is { DvLight: true } dl && dv0IsGame())
            {
                r.Add(sl("Drone light: intensity", dl.DvLi, 0f, 500f, 0.5f, 1, false, v => dl.Set("dv_li", v), null));
                r.Add(sl("Drone light: range (m)", dl.DvLr, 5f, 3000f, 5f, 0, false, v => dl.Set("dv_lr", v), null));
                r.Add(sl("Drone light: beam width (deg)", dl.DvLb, 3f, 170f, 1f, 0, false, v => dl.Set("dv_lb", v), null));
                r.Add(sl("Drone light: edge softness", dl.DvLs, 0f, 1f, 0.02f, 2, false, v => dl.Set("dv_ls", v), null));
                r.Add(sl("Drone light: red", dl.DvLcr, 0f, 1f, 0.02f, 2, false, v => dl.Set("dv_lcr", v), null));
                r.Add(sl("Drone light: green", dl.DvLcg, 0f, 1f, 0.02f, 2, false, v => dl.Set("dv_lcg", v), null));
                r.Add(sl("Drone light: blue", dl.DvLcb, 0f, 1f, 0.02f, 2, false, v => dl.Set("dv_lcb", v), null));
                // the type of light, as for the objects: a lamp model from the Custom objects lights (flood light, lantern...) carried by the drone
                GameDroneEnsure(); var gl = gameDrone!;
                r.Add(new("Drone light: model", "\u25C4 " + LampModelNames[Math.Clamp(gl.Lm, 0, LampModelNames.Length - 1)] + " \u25BA", -1f, false, (d, m) => FreeCycleLamp(gl, Math.Sign(d)), null, () => FreeCycleLamp(gl, 1)));
                if (gl.Lm > 0) r.Add(sl("Drone light: model size", gl.Ls, 0.3f, 4f, 0.1f, 1, false, v => { gl.Ls = v; FreeStore(gl); }, null));
            }
            // the game drone itself (the one the Drone view films from): model and flight settings, keyed like the drone lights
            var selView = DroneViewIndex();   // 0 Off, 1 game drone, 2 game drone + light, 3.. a placed drone: only the settings of the drone that is selected are listed
            var showGame = selView == 1 || selView == 2 || (selView == 0 && FreeIdx(true).Count == 0);
            if (inReplay && showGame && !freeLights.Any(l => l.Vw && l.Go != null))
            {
                GameDroneEnsure(); var g = gameDrone!;
                r.Add(new("Game drone model", "\u25C4 " + DroneModelNames[Math.Clamp(g.Dk, 0, DroneModelNames.Length - 1)] + " \u25BA", -1f, false, (d, m) => { g.Dt = 0; g.Dk = ((g.Dk + Math.Sign(d)) % DroneModelNames.Length + DroneModelNames.Length) % DroneModelNames.Length; }, null, () => { g.Dt = 0; g.Dk = (g.Dk + 1) % DroneModelNames.Length; }));
                if (g.Dk >= 2) { var th = DroneTextureList(g.Dk); r.Add(new("Game drone texture", "\u25C4 " + (th.Count == 0 ? "Default" : th[Math.Clamp(g.Dt, 0, th.Count - 1)]) + " \u25BA", -1f, false, (d, m) => { if (th.Count > 0) g.Dt = ((g.Dt + Math.Sign(d)) % th.Count + th.Count) % th.Count; }, null, () => { if (th.Count > 0) g.Dt = (g.Dt + 1) % th.Count; })); }
                for (var i = 0; i < DroneSliders.Length; i++) { var q = DroneSliders[i]; var k = i; r.Add(sl("Game drone: " + q.Name, DroneGet(g, k), q.Min, q.Max, q.Step, q.Dec, false, v => FreeSetDrone(g, k, v), null)); }
            }
        }
        if (!drone) r.Add(new("Place a static light that follows the rider", "", -1f, false, null, null, FreeAddStaticRider));
        if (!drone) r.Add(new("Place a light ahead", $"{freeAhead:0} m", -1f, false, (d, m) => freeAhead = Math.Clamp(freeAhead + d * 1f * m, 1f, 500f), null, FreeAddAhead));
        if (!drone) r.Add(new("Delete the game keyframe here", "", -1f, false, null, null, DeleteGameKeyframeHere));
        var idxs = FreeIdx(drone);
        var selViewP = drone ? DroneViewIndex() : 0;
        if (drone && (selViewP == 1 || selViewP == 2)) return r;   // the game drone is the selected one: the placed drones are not listed
        if (drone && selViewP >= 3) { var vl = freeLights.Where(x => x.Follow || x.Sdr).ElementAtOrDefault(selViewP - 3); if (vl != null) freeSel = freeLights.IndexOf(vl); }
        if (idxs.Count > 0 && !idxs.Contains(freeSel)) freeSel = idxs[0];
        var f = idxs.Count == 0 ? null : FreeCur();
        if (f == null) { r.Add(new(drone ? "No drone light yet: it flies with the rider" : "No free light yet: it is placed at the camera and stays there", "", -1f, false, null, null, null)); return r; }
        int n = idxs.Count, ci = freeSel, lp = idxs.IndexOf(freeSel);
        if (!(drone && selViewP >= 3)) r.Add(new("Light", $"\u25C4 {lp + 1} / {n} \u25BA", -1f, false, (d, m) => FreeStepSel(Math.Sign(d), drone), null, () => FreeStepSel(1, drone)));
        r.Add(new("Move to the camera", "", -1f, false, null, null, () => FreeMoveToCamera(f)));
        r.Add(new("Light", f.On ? "ON" : "OFF", -1f, f.On, (d, m) => { f.On = d > 0; FreeApply(f); FreeStore(f); }, null, () => { f.On = !f.On; FreeApply(f); FreeStore(f); }));
        if (drone) r.Add(new("Drone model", "\u25C4 " + DroneModelNames[Math.Clamp(f.Dk, 0, DroneModelNames.Length - 1)] + " \u25BA", -1f, false, (d, m) => FreeCycleModel(f, Math.Sign(d)), null, () => FreeCycleModel(f, 1)));
        { r.Add(new(drone ? "Light model" : "Lamp model", "\u25C4 " + LampModelNames[Math.Clamp(f.Lm, 0, LampModelNames.Length - 1)] + " \u25BA", -1f, false, (d, m) => FreeCycleLamp(f, Math.Sign(d)), null, () => FreeCycleLamp(f, 1))); if (f.Lm > 0) r.Add(sl("Lamp size", f.Ls, 0.3f, 4f, 0.1f, 1, false, v => { f.Ls = v; FreeStore(f); FreePlace(f); }, null)); }
        if (drone && f.Dk >= 2) { var th = DroneTextureList(f.Dk); r.Add(new("Drone texture", "\u25C4 " + (th.Count == 0 ? "Default" : th[Math.Clamp(f.Dt, 0, th.Count - 1)]) + " \u25BA", -1f, false, (d, m) => FreeCycleTexture(f, Math.Sign(d)), null, () => FreeCycleTexture(f, 1))); }
        r.Add(new("Shadows", "\u25C4 " + ShadowNames[f.Shadows] + " \u25BA", -1f, false, (d, m) => { f.Shadows = ((f.Shadows + Math.Sign(d)) % 3 + 3) % 3; FreeApply(f); FreeStore(f); }, null, () => { f.Shadows = (f.Shadows + 1) % 3; FreeApply(f); FreeStore(f); }));
        r.Add(new("Lens (beam pattern)", "\u25C4 " + LensNames[Math.Clamp(f.Lens, 0, LensNames.Length - 1)] + " \u25BA", -1f, false, (d, m) => { f.Lens = ((f.Lens + Math.Sign(d)) % LensNames.Length + LensNames.Length) % LensNames.Length; FreeApply(f); FreeStore(f); }, null, () => { f.Lens = (f.Lens + 1) % LensNames.Length; FreeApply(f); FreeStore(f); }));
        r.Add(sl("Blink rate (Hz, 0 = steady)", f.Bk, 0f, 20f, 0.1f, 1, false, v => f.Bk = v, null));
        if (f.Bk > 0.01f) r.Add(sl("Blink: on-time (%)", f.Bd, 5f, 95f, 5f, 0, false, v => f.Bd = v, null));
        r.Add(new("Light preset", "\u25C4 " + LampPresets[freeLens].Name + " \u25BA", -1f, false, (d, m) => FreeLens(f, freeLens + Math.Sign(d)), null, () => FreeLens(f, freeLens + 1)));
        for (var i = 0; i < FreeSliders.Length; i++)
        {
            var q = FreeSliders[i]; var k = i;
            r.Add(sl(q.Name, FreeGet(f, k), q.Min, q.Max, q.Step, q.Dec, false, v => FreeSetV(f, k, v), null));
        }
        r.Add(new("Leave in game", f.Keep ? "ON" : "OFF", -1f, f.Keep, (d, m) => { if (f.Keep != d > 0) FreeToggleKeep(f); }, null, () => FreeToggleKeep(f)));
        r.Add(new("Aim at the rider", f.AimRider ? "ON" : "OFF", -1f, f.AimRider, (d, m) => { if (f.AimRider != d > 0) FreeToggleAim(f); }, null, () => FreeToggleAim(f)));
        if (drone)
        {
            // Only what the chosen drone mode uses: the flight settings (distance, altitude, angle, reactivity, lead, orbit, hover, bank, shake) are for a drone that follows the rider;
            // a static drone only has its model size (and no size when there is no model).
            for (var i = 0; i < DroneSliders.Length; i++)
            {
                if (!f.Follow && i != 10) continue;
                if (i == 10 && f.Dk == 0) continue;
                var q = DroneSliders[i]; var k = i; r.Add(sl("Drone: " + q.Name, DroneGet(f, k), q.Min, q.Max, q.Step, q.Dec, false, v => FreeSetDrone(f, k, v), null));
            }
        }
        for (var i = 0; i < SwaySliders.Length; i++) { var q = SwaySliders[i]; var k = 11 + i; r.Add(sl(q.Name, DroneGet(f, k), q.Min, q.Max, q.Step, q.Dec, false, v => FreeSetDrone(f, k, v), null)); }
        if (drone) { r.Add(new("Remove this light", "", -1f, false, null, null, () => FreeRemove(ci))); return r; }
        var (yaw, pitch) = FreeAngles(f.Rot);
        r.Add(sl("Rotation (yaw)", yaw, -180f, 180f, 1f, 0, false, v => FreeSetAngles(f, v, pitch), null));
        r.Add(sl("Tilt (pitch)", pitch, -90f, 90f, 1f, 0, false, v => FreeSetAngles(f, yaw, v), null));
        var axn = new[] { "Position X", "Position Y (height)", "Position Z" };
        for (var ax = 0; ax < 3; ax++)
        {
            var a2 = ax; var cur = a2 == 0 ? f.Pos.X : a2 == 1 ? f.Pos.Y : f.Pos.Z;
            r.Add(new(axn[a2], cur.ToString("0.0"), -1f, false, (d, m) => FreeNudge(f, a2, d * 0.25f * m), null, null));
        }
        var rel = new[] { "Move forward / back (camera)", "Move right / left (camera)", "Move up / down (camera)" };
        for (var ax = 0; ax < 3; ax++) { var a3 = ax; r.Add(new(rel[a3], "\u25C4 \u25BA", -1f, false, (d, m) => FreeMoveRel(f, a3, d * 0.5f * m), null, null)); }
        r.Add(new("Duplicate this light", "", -1f, false, null, null, () => FreeDuplicate(f)));
        r.Add(new("Remove this light", "", -1f, false, null, null, () => FreeRemove(ci)));
        if (freeLights.Count > 1) r.Add(new("Remove all lights", "", -1f, false, null, null, FreeClear));
        return r;
    }

    void LogRenderPipelineShadows()
    {
        if (!logged.Add("urpshadows")) return;
        try
        {
            var asset = Unity.CallStatic(Unity.Class("UnityEngine.Rendering.GraphicsSettings"), "get_currentRenderPipeline");
            if (asset == 0) { Log("TLFX: render pipeline: none found"); return; }
            string supports = "?";
            try { supports = Il2Cpp.Unbox<byte>(Unity.Call(asset, "get_supportsAdditionalLightShadows")) != 0 ? "yes" : "NO (the game's URP settings turn them off)"; } catch { }
            Log($"TLFX: render pipeline {Il2Cpp.ClassOf(asset).Name}: additional light shadows supported: {supports}");
        }
        catch (Exception e) { LogOnce("urpshadows", e); }
    }

    OwnedGameObject? ownLamp; nint ownLampComp; string ownLampState = "";

    unsafe void OwnCamLamp(Lamp l)
    {
        var cam = ResolveCamera(0);
        if (cam == 0 || Unity.IsNull(cam)) return;
        var camTr = Unity.Transform(cam);
        if (ownLamp == null || ownLampComp == 0 || Unity.IsNull(ownLampComp))
        {
            ownLamp?.Dispose();
            ownLamp = OwnedGameObject.Create("Hank.CamLamp");
            ownLampComp = ownLamp.AddComponent("UnityEngine.Light");
            var type = 0; var angle = 100f;
            Unity.Call(ownLampComp, "set_type", (nint)(&type));
            Unity.Call(ownLampComp, "set_spotAngle", (nint)(&angle));
            Log("TLFX: Cam Lamp: no game light in the scene, lamp made by the mod");
        }
        var myTr = ownLamp.Transform;
        if (Unity.Call(myTr, "get_parent") != camTr)
        {
            ownLamp.AttachTo(camTr);
            var zero = new Vector3(0, 0, 0); var id = Quaternion.Identity;
            Unity.Call(myTr, "set_localPosition", (nint)(&zero)); lampAppliedPos = new(float.NaN, float.NaN, 0); lampAppliedAim = float.NaN; lampSmoothOk = false; aimSmooth = float.NaN;
            Unity.Call(myTr, "set_localRotation", (nint)(&id));
        }
        var c = new Color(l.R, l.G, l.B, 1f); var on = (byte)1;
        Unity.Call(ownLampComp, "set_color", (nint)(&c));
        ApplyLampValues();
        Unity.Call(ownLampComp, "set_enabled", (nint)(&on));
    }

    unsafe void DropOwnCamLamp()
    {
        if (ownLamp == null) return;
        try { if (ownLampComp != 0 && !Unity.IsNull(ownLampComp)) { var off = (byte)0; Unity.Call(ownLampComp, "set_enabled", (nint)(&off)); } } catch { }
        try { ownLamp.Dispose(); } catch { }
        ownLamp = null; ownLampComp = 0;
    }

    unsafe void RestoreHeadLights()
    {
        DropOwnCamLamp();
        foreach (var l in lamps.Values)
        {
            foreach (var f in l.Found)
            {
                try
                {
                    var li = f.Ref.Target;
                    if (li != 0 && !Unity.IsNull(li))
                    {
                        if (l.Tinted) { var c = f.Orig; Unity.Call(li, "set_color", (nint)(&c)); }
                        if (l.OrigEn.TryGetValue(li, out var oen)) { var eb = (byte)(oen ? 1 : 0); Unity.Call(li, "set_enabled", (nint)(&eb)); }
                        if (l.OrigIR.TryGetValue(li, out var oir)) { var vi = oir.I; var vr = oir.R; Unity.Call(li, "set_intensity", (nint)(&vi)); Unity.Call(li, "set_range", (nint)(&vr)); }
                        if (l.SwitchedOn && l.Name == "Cam Lamp") { var was = (byte)(l.Was ? 1 : 0); Unity.Call(li, "set_enabled", (nint)(&was)); }
                    }
                } catch { }
                try { f.Ref.Dispose(); } catch { }
            }
            l.Found.Clear(); l.Origs.Clear(); l.OrigIR.Clear(); l.OrigEn.Clear(); l.LastEn.Clear(); l.Off = false; l.TintSig = 0; l.ScaleSig = 0; l.Scaled = false; l.NextScan = 0;
            l.Tinted = false; l.SwitchedOn = false; l.R = l.R0; l.G = l.G0; l.B = l.B0;
        }
    }

    void SetLampColor(string name, int channel, float v)
    {
        if (!lamps.TryGetValue(name, out var l)) return;
        if (channel == 0) l.R = v; else if (channel == 1) l.G = v; else l.B = v;
        l.Tinted = true; nextLampPass = 0;
        var k = SelOrCreate(); k.D.Fx[$"Env/{name}/{"RGB"[channel]}"] = v; dirty = true; SyncKeyframes();
    }

    // ---- F3 options as effect keyframes: stored as "Env/<option>" (lamp colours "Env/<lamp>/R|G|B"), blended between keyframes like the image effects.
    readonly Dictionary<string, float> envOrig = new();

    /// <summary>A change made in a tab: the keyframe at the playhead takes the value, and the game shows it at once.</summary>
    void EnvSet(EnvParam e, float v)
    {
        v = Math.Clamp(v, Math.Min(e.Min, e.Max), Math.Max(e.Min, e.Max)); if (e.IsInt || e.IsBool) v = MathF.Round(v);
        var label = "Env/" + e.Label;
        if (!envOrig.ContainsKey(label)) { try { envOrig[label] = EnvRead(e); } catch { } }
        var k = SelOrCreate(); k.D.Fx[label] = v; dirty = true; SyncKeyframes();
        try { EnvWrite(e, v); } catch { }
    }

    /// <summary>"Add keyframe" of Weather / Lights: the current values of the F3 options go into the keyframe.</summary>
    void CaptureEnv(KfData d, bool lights)
    {
        EnvEnsure();
        foreach (var e in envOpts.Where(x => LampNames.Contains(x.Group) == lights))
            if (!d.Fx.ContainsKey("Env/" + e.Label)) { try { d.Fx["Env/" + e.Label] = EnvRead(e); } catch { } }
        if (lights) foreach (var pr in LampParams) d.Fx.TryAdd(LampLabel(pr.Key), LampLive(pr.Key));
        if (lights) foreach (var l in lamps.Values) { d.Fx.TryAdd($"Env/{l.Name}/R", l.R); d.Fx.TryAdd($"Env/{l.Name}/G", l.G); d.Fx.TryAdd($"Env/{l.Name}/B", l.B); }
    }

    /// <summary>Every frame of the replay: the F3 options that have keyframes follow them; the ones that lost their keyframes go back to what the game had.</summary>
    void ApplyEnvKeys()
    {
        if (!inReplay || !Enabled) return;
        var labels = new HashSet<string>();
        foreach (var o in ordered) foreach (var l in o.D.Fx.Keys) if (l.StartsWith("Env/")) labels.Add(l);
        if (labels.Count == 0 && envOrig.Count == 0) return;
        if (envOpts.Count == 0 || !EnvIntact()) return;
        foreach (var label in labels)
        {
            var v = EvalSky(label);
            var parts = label.Split('/');
            if (parts.Length == 3 && lamps.TryGetValue(parts[1], out var lamp))
            {
                if (v is not { } lv) continue;
                var ch = parts[2];
                if (ch == "R") lamp.R = lv; else if (ch == "G") lamp.G = lv; else lamp.B = lv;
                if (!lamp.Tinted) { lamp.Tinted = true; }
                nextLampPass = 0;
                continue;
            }
            var e = envOpts.FirstOrDefault(x => "Env/" + x.Label == label);
            if (e == null) continue;
            if (v is not { } val)
            {
                if (envOrig.TryGetValue(label, out var o0)) { try { EnvWrite(e, o0); } catch { } envOrig.Remove(label); }
                continue;
            }
            if (e.IsInt || e.IsBool) val = MathF.Round(val);
            if (!envOrig.ContainsKey(label)) { try { envOrig[label] = EnvRead(e); } catch { } }
            float now; try { now = EnvRead(e); } catch { continue; }
            if (Math.Abs(now - val) > 1e-4f * Math.Max(1f, Math.Abs(e.Max - e.Min))) { try { EnvWrite(e, val); } catch { } }
        }
        foreach (var label in envOrig.Keys.Where(k => !labels.Contains(k)).ToList())
        {
            var e = envOpts.FirstOrDefault(x => "Env/" + x.Label == label);
            if (e != null) { try { EnvWrite(e, envOrig[label]); } catch { } }
            envOrig.Remove(label);
        }
    }

    void RestoreEnvKeys()
    {
        try
        {
            if (envOrig.Count > 0 && envOpts.Count > 0 && EnvIntact())
                foreach (var (label, o) in envOrig) { var e = envOpts.FirstOrDefault(x => "Env/" + x.Label == label); if (e != null) { try { EnvWrite(e, o); } catch { } } }
        }
        catch { }
        envOrig.Clear();
    }

    // ---- The game's F3 environment menu (lights, weather...): its rows are read once and shown in the Lights / Weather tabs.
    sealed class EnvParam { public string Label = "", Group = "Weather"; public nint Get, Set; public bool IsInt, IsBool; public string[]? Options; public float Min, Max, Def; }
    readonly List<EnvParam> envOpts = new();
    readonly List<GameRef> envKeep = new();
    nint envMenu, envList; int envCount = -1; float nextEnvScan;
    static readonly string ToggleRow = Jibbers.Interop.Game.bdz.Class.Name;
    static readonly string ButtonRowF3 = Jibbers.Interop.Game.bef.Class.Name;

    /// <summary>The F3 menu is the FormMenu the game titled "Environment Menu" (seen by the title hook).</summary>
    nint F3Menu()
    {
        foreach (var kv in menuTitle) if (kv.Value == "Environment Menu" && !Unity.IsNull(kv.Key)) return kv.Key;
        // The title was not seen (the menu is built before the mod looks): the menu whose rows talk about the sky, found among all live menus.
        try
        {
            nint camMenu = 0;
            try { var cam = Recorder.Instance.Raw.cameraEffectsMenu; camMenu = cam.Ptr == 0 ? 0 : cam.bevj.Ptr; } catch { }   // the recorder can be missing for a moment: that must not stop the search for the F3 menu
            nint best = 0; var bestScore = 0;
            foreach (var m in RawFormMenu.Live())
            {
                if (m.Ptr == 0 || m.Ptr == camMenu || Unity.IsNull(m.Ptr)) continue;
                if (menuTitle.TryGetValue(m.Ptr, out var t) && (t.StartsWith("Keyframe", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Editing", StringComparison.OrdinalIgnoreCase) || t == "Object Placer")) continue;
                var labels = new List<string>();
                foreach (var list in new[] { m.bemq, m.bemr, m.bemx })
                {
                    if (list == 0) continue;
                    var n = Unity.Call<int>(list, "get_Count");
                    for (var i = 0; i < n && i < 120; i++)
                    {
                        var it = Unity.Call(list, "get_Item", (nint)(&i));
                        if (it == 0) continue;
                        try { labels.Add(new Jibbers.Interop.Game.bdu(it).mif() ?? ""); } catch { }
                    }
                }
                if (labels.Count == 0 || labels.Any(l => l.StartsWith("Edit custom objects") || l.StartsWith("Custom objects"))) continue;
                if (labels.Any(l => l.StartsWith("Face Downhill") || l.StartsWith("Follow Slope") || l.StartsWith("Start Blend") || l.StartsWith("Set Powder"))) continue;   // the game's "Editing curve insert" menu: it is not the environment menu (its Length / Direction / Width rows ended up in the Weather tab)
                if (envSeenMenus.Add(m.Ptr)) Log($"TLFX: menu {m.Ptr:X} title '{(menuTitle.TryGetValue(m.Ptr, out var tt) ? tt : "?")}' rows: {string.Join(" | ", labels.Take(40))}");
                var score = labels.Count(l => { var x = l.ToLowerInvariant(); return x.Contains("time of day") || x.Contains("light") || x.Contains("sun") || x.Contains("moon") || x.Contains("cloud") || x.Contains("fog") || x.Contains("weather") || x.Contains("rain") || x.Contains("snow") || x == "stars"; });
                if (score > bestScore) { bestScore = score; best = m.Ptr; }
            }
            return best;
        }
        catch (Exception e) { LogOnce("f3find", e); return 0; }
    }
    readonly HashSet<nint> envSeenMenus = new();

    float EnvRead(EnvParam p)
    {
        var r = Delegates.Invoke(p.Get);
        if (r == 0) return 0;
        return p.IsBool ? Il2Cpp.Unbox<byte>(r) : p.IsInt ? Il2Cpp.Unbox<int>(r) : Il2Cpp.Unbox<float>(r);
    }

    void EnvWrite(EnvParam p, float v)
    {
        if (p.IsBool) { var b = (byte)(v > 0.5f ? 1 : 0); Delegates.Invoke(p.Set, (nint)(&b)); }
        else if (p.IsInt) { var iv = (int)MathF.Round(v); Delegates.Invoke(p.Set, (nint)(&iv)); }
        else Delegates.Invoke(p.Set, (nint)(&v));
    }

    void DropEnv()
    {
        envOpts.Clear(); foreach (var g in envKeep) { try { g.Dispose(); } catch { } } envKeep.Clear();
        envMenu = 0; envList = 0; envCount = -1;
    }

    bool EnvIntact()
    {
        try
        {
            if (envOpts.Count == 0 || envList == 0) return false;
            return !Unity.IsNull(envMenu) && Unity.Call<int>(envList, "get_Count") == envCount;
        }
        catch { return false; }
    }

    static string EnvGroupOf(string header) => header;
    static string EnvShort(EnvParam e) => e.Label.StartsWith(e.Group + " ") ? e.Label.Substring(e.Group.Length + 1) : e.Label;
    static readonly string[] WeatherSubs = { "Time", "Sun", "Moon", "Clouds", "Snowfall", "Fog", "Powder" };
    string fxSub = "";

    /// <summary>Reads the F3 menu's rows (never more than every 2 s while nothing is found; rebuilt menus are read again).</summary>
    void EnvEnsure()
    {
        try
        {
            if (envOpts.Count > 0) { if (EnvIntact()) return; DropEnv(); }
            if (Unity.Time < nextEnvScan) return;
            nextEnvScan = Unity.Time + 2f;
            var menu = new RawFormMenu(F3Menu());
            if (menu.Ptr == 0) { if (logged.Add("envnone")) Log("TLFX: F3 menu: no environment menu found yet"); return; }
            nint best = 0; var bestN = -1;
            foreach (var list in new[] { menu.bemq, menu.bemr, menu.bemx })
            {
                if (list == 0) continue;
                var n = Unity.Call<int>(list, "get_Count");
                if (n > bestN) { bestN = n; best = list; }
            }
            if (best == 0 || bestN <= 0) { if (logged.Add("envempty")) Log("TLFX: F3 menu: no rows yet (open it once with F3)"); return; }
            var header = "Time"; var names = new HashSet<string>(); var found = new List<EnvParam>(); var pins = new List<GameRef>();
            for (var i = 0; i < bestN; i++)
            {
                var it = Unity.Call(best, "get_Item", (nint)(&i));
                if (it == 0) continue;
                var cls = Il2Cpp.ClassOf(it).Name;
                string rl; try { rl = new Jibbers.Interop.Game.bdu(it).mif() ?? ""; } catch { rl = ""; }
                Log($"TLFX: F3 row {i}: {cls} '{rl}'");
                if (cls == HeaderRow) { header = rl.Trim(); continue; }
                if (cls == ButtonRowF3 && rl.StartsWith("Color") && LampNames.Contains(header))
                {
                    var hm = System.Text.RegularExpressions.Regex.Match(rl, "#([0-9A-Fa-f]{6})");
                    if (hm.Success)
                    {
                        var v = Convert.ToInt32(hm.Groups[1].Value, 16);
                        float r = ((v >> 16) & 255) / 255f, gg = ((v >> 8) & 255) / 255f, b = (v & 255) / 255f;
                        if (!lamps.TryGetValue(header, out var lamp)) lamps[header] = lamp = new Lamp { Name = header };
                        if (!lamp.Tinted) { lamp.R = lamp.R0 = r; lamp.G = lamp.G0 = gg; lamp.B = lamp.B0 = b; }
                    }
                    continue;
                }
                var label = rl.Split(':')[0].Trim();
                if (label.Length == 0) label = $"Option {found.Count + 1}";
                label = header + " " + label;
                if (label == "Sun Direction" || label == "Moon Phase" || label == "Time Current") continue;   // already in the Weather tab, with keyframes
                while (!names.Add(label)) label += "'";
                EnvParam? p = null;
                if (cls == SliderRow)
                {
                    var q = new Jibbers.Interop.Game.bec(it);
                    if (q.beqh == 0 || q.beqi == 0) continue;
                    p = new EnvParam { Label = label, Get = q.beqh, Set = q.beqi, Min = q.beql, Max = q.beqm };
                }
                else if (cls == ChoiceRow)
                {
                    var q = new Jibbers.Interop.Game.bee(it);
                    if (q.bequ == 0 || q.beqv == 0) continue;
                    string[] opts; try { opts = q.beqt == 0 ? Array.Empty<string>() : Il2Cpp.ArrayObjects(q.beqt).Select(o => o == 0 ? "" : Il2Cpp.ReadString(o)).ToArray(); } catch { opts = Array.Empty<string>(); }
                    p = new EnvParam { Label = label, Get = q.bequ, Set = q.beqv, IsInt = true, Options = opts, Min = 0, Max = Math.Max(opts.Length - 1, 1) };
                }
                else if (cls == ToggleRow)
                {
                    var q = new Jibbers.Interop.Game.bdz(it);
                    if (q.beqb == 0 || q.beqc == 0) continue;
                    p = new EnvParam { Label = label, Get = q.beqb, Set = q.beqc, IsBool = true, Min = 0, Max = 1 };
                }
                if (p == null) continue;
                p.Group = EnvGroupOf(header);
                pins.Add(new GameRef(it)); pins.Add(new GameRef(p.Get)); pins.Add(new GameRef(p.Set));
                float cur = 0; try { cur = EnvRead(p); } catch { }
                p.Def = cur;
                if (!(p.Max > p.Min) && !p.IsBool && !p.IsInt) { p.Min = Math.Min(0, cur - 1); p.Max = Math.Max(1, cur + 1); }
                found.Add(p);
            }
            envOpts.AddRange(found); envKeep.AddRange(pins);
            envMenu = menu.Ptr; envList = best; envCount = bestN;
            Log($"TLFX: F3 menu: {envOpts.Count} options found ({envOpts.Count(e => LampNames.Contains(e.Group))} lights, {envOpts.Count(e => !LampNames.Contains(e.Group))} weather)");
        }
        catch (Exception e) { LogOnce("envscan", e); }
    }

    void DropLights()
    {
        RestoreEnvKeys();
        try { RestoreHeadLights(); } catch { }
    }

    // ================= time of day =================

    float CurrentEnvTime()
    {
        var env = EnvManager.First();
        return env is { } e ? e.Raw.dayNightT : 0;
    }

    // The F3 menu is opened and closed by the mod when a replay starts (hidden: fully transparent), so its options are ready without pressing F3.
    int f3State, f3Tries; float f3At, replayStartedAt = -1;

    void AutoLoadF3()
    {
        if (!inReplay || !Enabled) { if (!inReplay) { f3State = 0; f3Tries = 0; replayStartedAt = -1; } return; }
        if (replayStartedAt < 0) replayStartedAt = Unity.Time;
        if (f3State == 0)
        {
            if (envOpts.Count > 0 && EnvIntact()) { f3State = 2; return; }
            if (Unity.Time < 1.5f + replayStartedAt) return;
            if (F3Menu() != 0) { f3State = 2; nextEnvScan = 0; EnvEnsure(); return; }   // already open (the player opened it): just read it
            f3State = 1; f3At = Unity.Time;
            Log("TLFX: F3 menu: opened by the mod to read its options");
            HankModPack.GameConsole.Run("environment_menu", m => Log("TLFX: F3 open: " + m));
            return;
        }
        if (f3State == 2 && envOpts.Count == 0 && f3Tries < 4 && Unity.Time > f3At + 3f) { f3Tries++; f3State = 0; replayStartedAt = Unity.Time - 1.5f; return; }   // nothing was read: try again a few times
        if (f3State != 1) return;
        var menu = F3Menu();
        if (menu != 0) { try { var cg = new RawFormMenu(menu).beni; if (cg.Ptr != 0) { var z = 0f; Unity.Call(cg.Ptr, "set_alpha", (nint)(&z)); } } catch { } }
        if (Unity.Time < f3At + 0.2f) return;
        nextEnvScan = 0; EnvEnsure();
        if (envOpts.Count > 0 || Unity.Time > f3At + 2f)
        {
            f3State = 2;
            HankModPack.GameConsole.Run("environment_menu", m => Log("TLFX: F3 close: " + m));
            Log($"TLFX: F3 menu: closed again ({envOpts.Count} options read)");
        }
    }

    float envScanAt;
    void OnEnvUpdate(nint self)
    {
        frame++;
        // The F3 menu was just opened (outside a replay too): read its rows once it has filled, so they are in the log and ready for the tabs.
        if (envScanAt > 0 && Unity.Time > envScanAt) { envScanAt = 0; nextEnvScan = 0; EnvEnsure(); }
        try { AutoLoadF3(); } catch (Exception e) { LogOnce("autof3", e); }
        if (environmentRoot?.Target != self)
        {
            envSaved = skySaved = false;
            environmentRoot?.Dispose(); environmentRoot = new GameRef(self);
        }
        var env = new EnvManager(self).Raw;

        if (!inReplay || !Enabled) { RestoreEnv(env); RestoreSky(env); if (freeLights.Any(l => !l.Keep || l.Comp == 0)) { try { FreeDespawnAll(); } catch { } } if (ownLamp != null || lightMode != "Off" || lamps.Values.Any(l => l.Tinted || l.SwitchedOn || l.Scaled)) { DropLights(); lightMode = "Off"; } if (freeLights.Count > 0 || gameDrone != null) { try { FreeAimTick(); } catch { } } return; }

        if (needInit)
        {
            needInit = false; maxSeen = 0; clipKey = "";
            Log($"TLFX: replay: dayNightT={env.dayNightT:0.###} fixedTime={env.fixedTime} updateTime={env.updateTime} timeFlowSpeed={env.timeFlowSpeed:0.###} nightStartT={env.nightStartT:0.###}");
        }
        if (frame % 20 == 0 || clipKey.Length == 0) RefreshClip();
        if (frame % 6 == 0) SyncKeyframes();

        playhead = ReadPlayhead();
        curFrame = Recorder.Instance.Raw.zvk;
        if (seekPendingTicks > 0 && --seekPendingTicks == 0 && Math.Abs(curFrame - seekTarget) > 8f)
        {
            seekBarOk = false;   // the bar's action did not move the replay: write the clock directly from now on
            Log($"TLFX: the progress bar did not move the playhead (wanted {seekTarget:0}, at {curFrame:0}): writing the clock directly");
            SeekDirect(seekTarget);
        }
        if (float.IsFinite(playhead) && playhead > 0.5f && curFrame > 1) { var fpu = curFrame / playhead; if (fpu > 5f && fpu < 400f) framesPerUnit = fpu; }
        if (float.IsFinite(playhead) && playhead > maxSeen) maxSeen = playhead;

        if ((fx.Count == 0 || Unity.Time > nextFxScan) && Unity.Time > nextFxScan) { nextFxScan = Unity.Time + 2f; try { DiscoverFx(); } catch (Exception e) { LogOnce("fxscan", e); } }
        try { ApplyFx(); PushFx(); } catch (Exception e) { LogOnce("fxapply", e); }
        MaintainTrim();
        WatchGameKeys();
        dirty = false;   // nothing is written to disk by itself: only the "Save keyframes" button saves

        if (Unity.Time > nextDiag)
        {
            nextDiag = Unity.Time + 3f;
            var rec = Recorder.Instance.Raw;
            var clip = Recorder.Instance.Clip;
            var sh = EvalShake(); var a = sh.Amp; var hz = sh.Hz;
            Log($"TLFX: diag playhead={playhead:0.###} frame={CurFrame:0} (playhead*{(playhead > 0 ? CurFrame / playhead : 0):0.#}) keyframes={ordered.Length} (with time {ordered.Count(o => o.D.Tod)}, with shake {ordered.Count(o => o.D.ShakeOn)}, with image fx {ordered.Count(o => o.D.Fx.Count > 0)}, fx sliders {fx.Count}, total frames {TotalFrames()}) shakeNow={a:0.##}@{hz:0}Hz todNow={(EvalTod() is { } t ? t.ToString("0.00") : "-")} hits follow={hitFollow} recorder={hitRecorder} applied={hitApply} menusInjected={injectedCount} " +
                $"[maxFrames={rec.maxFrames} clip rvs={(clip.IsNull ? -1 : clip.Raw.bdle)} rvt={(clip.IsNull ? -1 : clip.Raw.bdlf)} pxc={rec.zvk} pxd={rec.zvl} pxm={rec.zwn} pyp={rec.zxw}]");
        }

        float? wanted = previewTod >= 0 && Unity.Time < previewUntil ? previewTod : EvalTod();
        if (wanted is { } w)
        {
            if (!envSaved)
            {
                envSaved = true;
                savedT = env.dayNightT; savedSpeed = env.timeFlowSpeed; savedFixed = env.fixedTime; savedUpdate = env.updateTime;
                Log("TLFX: taking over the time of day");
            }
            env.fixedTime = false;
            env.updateTime = true;
            env.timeFlowSpeed = 0;
            env.dayNightT = Math.Clamp(w, 0, 1);
        }
        else RestoreEnv(env);
        try { ApplySky(env); } catch (Exception e) { LogOnce("sky", e); }
        try { ApplyEnvKeys(); } catch (Exception e) { LogOnce("envkeys", e); }
        try { ApplyLights(); } catch (Exception e) { LogOnce("lights", e); }
    }

    void RestoreEnv(Jibbers.Interop.Game.EnvironmentManager env)
    {
        if (!envSaved) return;
        envSaved = false;
        env.timeFlowSpeed = savedSpeed;
        env.fixedTime = savedFixed;
        env.updateTime = savedUpdate;
        env.dayNightT = savedT;
        Log("TLFX: gave the time of day back");
    }

    // ================= camera shake =================

    static Quaternion Mul(Quaternion a, Quaternion b) => new(
        a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
        a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    static Quaternion Inv(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);

    static Quaternion Euler(float xDeg, float yDeg, float zDeg)
    {
        const float h = MathF.PI / 360f;
        var (sx, cx) = MathF.SinCos(xDeg * h);
        var (sy, cy) = MathF.SinCos(yDeg * h);
        var (sz, cz) = MathF.SinCos(zDeg * h);
        return Mul(Mul(new Quaternion(0, sy, 0, cy), new Quaternion(sx, 0, 0, cx)), new Quaternion(0, 0, sz, cz));
    }

    static Vector3 Rotate(Quaternion q, Vector3 v)
    {
        var u = new Vector3(q.X, q.Y, q.Z);
        var dotUv = u.X * v.X + u.Y * v.Y + u.Z * v.Z;
        var dotUu = u.X * u.X + u.Y * u.Y + u.Z * u.Z;
        var cross = new Vector3(u.Y * v.Z - u.Z * v.Y, u.Z * v.X - u.X * v.Z, u.X * v.Y - u.Y * v.X);
        return u * (2 * dotUv) + v * (q.W * q.W - dotUu) + cross * (2 * q.W);
    }

    /// <summary>Smooth wandering noise. smooth = 1 keeps only the slow wave, 0 adds fast jitter.</summary>
    static float Noise(float phase, float seed, float smooth, float rate = 1f)
    {
        // Slow wandering made of a few incommensurate waves, like a hand-held camera; "smooth" removes the faster layers.
        var rough = 1f - Math.Clamp(smooth, 0, 1);
        var p = phase * rate;
        var v = 0.62f * MathF.Sin(p + seed) + 0.28f * MathF.Sin(p * 0.47f + seed * 3.1f) + 0.10f * MathF.Sin(p * 0.19f + seed * 5.3f)
              + rough * (0.35f * MathF.Sin(p * 2.3f + seed * 1.7f) + 0.15f * MathF.Sin(p * 4.1f + seed * 2.9f));
        return v / (1f + rough * 0.5f);
    }

    nint camCache;

    /// <summary>Camera.main is null in the replay, so look for the camera the game really uses.</summary>
    nint ResolveCamera(nint followSelf)
    {
        if (camCache != 0 && !Unity.IsNull(camCache) && Unity.Call<byte>(camCache, "get_enabled") != 0) return camCache;
        camCache = 0;
        var k = Unity.Class("UnityEngine.Camera");
        nint found = 0; string how = "";
        if (followSelf != 0 && !Unity.IsNull(followSelf))
        {
            found = Unity.GetComponent(followSelf, k); how = "on the follow camera object";
            if (found == 0) { var c = Unity.GetComponentsInChildren(followSelf, k, true); if (c.Length > 0) { found = c[0]; how = "in the follow camera's children"; } }
        }
        if (found == 0)
        {
            var main = Unity.MainCamera;
            if (main != 0 && !Unity.IsNull(main)) { found = main; how = "Camera.main"; }
        }
        if (found == 0)
        {
            float best = float.MinValue;
            foreach (var c in Unity.FindObjects(k))
            {
                if (Unity.IsNull(c) || Unity.Call<byte>(c, "get_enabled") == 0) continue;
                if (Unity.Call(c, "get_targetTexture") != 0) continue;
                var d = Unity.Call<float>(c, "get_depth");
                if (d > best) { best = d; found = c; how = "highest-depth enabled camera"; }
            }
        }
        if (found != 0) { cameraRoots.Keep(found); camCache = found; Log($"TLFX: shaking camera '{Unity.Name(found)}' (found {how})"); }
        return found;
    }

    /// <summary>Takes back last frame's offset, so the game's own camera code never sees it.</summary>
    void UndoShake()
    {
        if (lastCam == 0) return;
        var cam = lastCam; lastCam = 0;
        if (Unity.IsNull(cam)) return;
        var tr = Unity.Transform(cam);
        var pos = Unity.Call<Vector3>(tr, "get_position") - lastPosOffset;
        var rot = Mul(Unity.Call<Quaternion>(tr, "get_rotation"), Inv(lastRotOffset));
        Unity.Call(tr, "set_position", (nint)(&pos));
        Unity.Call(tr, "set_rotation", (nint)(&rot));
    }

    bool camLogged;

    void ApplyShake(string via, nint followSelf = 0)
    {
        if (!inReplay || !Enabled) return;
        hitApply++;
        var sh = EvalShake();
        var hz = sh.Hz;
        var amp = MathF.Pow(Math.Clamp(sh.Amp, 0f, 1f), 1.4f);   // gentle curve: the low end of the slider stays subtle, the top end is strong
        if (amp <= 0.00005f) return;
        var cam = ResolveCamera(followSelf);
        if (cam == 0) { if (logged.Add("nocam")) Log("TLFX: no camera found during the replay"); return; }

        var dt = Math.Min(Unity.DeltaTime, 0.1f);
        phase += dt * hz * 0.35f * 2 * MathF.PI;   // "Speed" 3 = about one wander per second
        var rotDeg = (float)RotationDeg * amp * sh.Rot;
        var posM = (float)PositionM * amp * sh.Pos;
        var rollDeg = (float)RotationDeg * amp * sh.Roll;
        var rotOff = Euler(Noise(phase, 1.3f, sh.Smooth, 1.00f) * rotDeg, Noise(phase, 4.1f, sh.Smooth, 0.83f) * rotDeg, Noise(phase, 7.9f, sh.Smooth, 0.61f) * rollDeg);
        var localPos = new Vector3(Noise(phase, 2.2f, sh.Smooth, 0.72f) * posM, Noise(phase, 5.5f, sh.Smooth, 0.9f) * posM, Noise(phase, 8.8f, sh.Smooth, 0.55f) * posM * 0.5f);

        var tr = Unity.Transform(cam);
        var rot = Unity.Call<Quaternion>(tr, "get_rotation");
        var pos = Unity.Call<Vector3>(tr, "get_position");
        var worldOff = Rotate(rot, localPos);
        var newRot = Mul(rot, rotOff);
        var newPos = pos + worldOff;
        Unity.Call(tr, "set_position", (nint)(&newPos));
        Unity.Call(tr, "set_rotation", (nint)(&newRot));

        lastCam = cam; lastPosOffset = worldOff; lastRotOffset = rotOff;
        if (!camLogged) { camLogged = true; Log($"TLFX: camera shake is applying via {via} (amp {amp:0.##}, {hz:0}Hz, camera {Unity.Name(cam)})"); }
    }

    // ================= image effects (the game's Camera Effects sliders) =================

    sealed class FxParam { public string Label = ""; public nint Get, Set, Row; public int Idx; public bool Stale, IsInt; public string[]? Options; public float Min, Max, Default; }
    readonly List<GameRef> fxKeep = new();
    nint fxList; int fxListCount; float fxHoldUntil;

    void DropFx() { foreach (var kv in fxOrig) fxPending.TryAdd(kv.Key, kv.Value); foreach (var q in fx) q.Stale = true; fx.Clear(); fxOrig.Clear(); lastFx.Clear(); fxMenuSeen = 0; fxLastCount = -1; fxList = 0; foreach (var g in fxKeep) { try { g.Dispose(); } catch { } } fxKeep.Clear(); }

    /// <summary>The Camera Effects sliders are still the ones we found (the menu was not rebuilt behind our back).</summary>
    bool FxListIntact()
    {
        if (fx.Count == 0 || fxList == 0) return false;
        try
        {
            if (Unity.Call<int>(fxList, "get_Count") != fxListCount) return false;
            foreach (var p in new[] { fx[0], fx[^1] }) { var i = p.Idx; if (Unity.Call(fxList, "get_Item", (nint)(&i)) != p.Row) return false; }
            return true;
        }
        catch { return false; }
    }
    readonly List<FxParam> fx = new();
    readonly Dictionary<string, float> fxOrig = new(), lastFx = new();
    nint fxMenuSeen; int fxLastCount = -1;
    float nextFxScan, fxPreviewUntil;

    float FxRead(FxParam p) { if (p.Stale) return 0; var r = Delegates.Invoke(p.Get); return r == 0 ? 0 : p.IsInt ? Il2Cpp.Unbox<int>(r) : Il2Cpp.Unbox<float>(r); }
    /// <summary>Every write remembers the value the game had first, so the end of the replay can put it back (the window and the keyframe panel write too).</summary>
    void FxWrite(FxParam p, float v)
    {
        if (p.Stale) return;
        if (!fxOrig.ContainsKey(p.Label)) { try { fxOrig[p.Label] = FxRead(p); } catch { } }
        FxWriteRaw(p, v);
    }
    /// <summary>Originals that could not be restored when the replay ended (the menu was already gone): put back as soon as the sliders are found again.</summary>
    readonly Dictionary<string, float> fxPending = new();
    void FxWriteRaw(FxParam p, float v) { if (p.Stale) return; if (p.IsInt) { var iv = (int)MathF.Round(v); Delegates.Invoke(p.Set, (nint)(&iv)); } else Delegates.Invoke(p.Set, (nint)(&v)); fxDirty = true; }

    // The slider setters only change the Camera Effects settings; the menu then runs its own "apply" action to push them to the
    // post-processing volume. Run that action after our writes, otherwise the values change but the picture does not.
    bool fxDirty, pushLogged;
    float nextPush; bool pushing, pushPending; int pushCount;
    /// <summary>Runs the Camera Effects menu's apply action. At most 4 times a second and never re-entrant: calling it every frame while two keyframes blend crashed the game.</summary>
    void PushFx(bool force = false)
    {
        if (fxDirty) pushPending = true;
        fxDirty = false;
        if (!pushPending || pushing || !force && Unity.Time < fxHoldUntil) return;
        if (!force && Unity.Time < nextPush) return;
        pushing = true;
        try
        {
            var cm = Recorder.Instance.Raw.cameraEffectsMenu;
            if (cm.Ptr == 0) { pushPending = false; return; }
            var apply = cm.bevi;
            if (apply == 0) { pushPending = false; if (!pushLogged) { pushLogged = true; Log("TLFX: the Camera Effects menu has no apply action"); } return; }
            pushCount++;
            if (pushCount <= 15) Log($"TLFX: push #{pushCount} at frame {CurFrame:0}");
            nextPush = Unity.Time + 0.25f;
            pushPending = false;
            Delegates.Invoke(apply);
            if (!pushLogged) { pushLogged = true; Log("TLFX: image effects are pushed to the picture through the Camera Effects menu's apply action"); }
        }
        catch (Exception e) { LogOnce("push", e); }
        finally { pushing = false; }
    }

    /// <summary>Lists the sliders of the game's Camera Effects menu: label, range, getter and setter.</summary>
    void DiscoverFx()
    {
        var cm = Recorder.Instance.Raw.cameraEffectsMenu;
        if (cm.Ptr == 0) return;
        var menu = cm.bevj;
        if (menu.Ptr == 0) return;
        nint best = 0; var bestCount = -1;
        foreach (var list in new[] { menu.bemq, menu.bemr, menu.bemx })
        {
            if (list == 0) continue;
            var n = Unity.Call<int>(list, "get_Count");
            var c = 0;
            for (var i = 0; i < n; i++) { var it = Unity.Call(list, "get_Item", (nint)(&i)); if (it != 0 && Il2Cpp.ClassOf(it).Name is var k && (k == SliderRow || k == ChoiceRow)) c++; }
            if (c > bestCount) { bestCount = c; best = list; }
        }
        if (best == 0 || bestCount <= 0) { if (fx.Count == 0 && logged.Add("fxnone")) Log("TLFX: no sliders found in the Camera Effects menu yet"); return; }
        if (bestCount == fxLastCount && fxMenuSeen == menu.Ptr) return;

        var found = new List<FxParam>();
        var count = Unity.Call<int>(best, "get_Count");
        for (var r = 0; r < count; r++)
        {
            try
            {
                var row = Unity.Call(best, "get_Item", (nint)(&r));
                if (row == 0) continue;
                string rl; try { rl = new Jibbers.Interop.Game.bdu(row).mif() ?? ""; } catch { rl = "?"; }
                Log($"TLFX: camera menu row {r}: {Il2Cpp.ClassOf(row).Name} '{rl}'");
            }
            catch { }
        }
        var pins = new List<GameRef>();
        var names = new HashSet<string>();
        for (var i = 0; i < count; i++)
        {
            var it = Unity.Call(best, "get_Item", (nint)(&i));
            if (it == 0) continue;
            var cls = Il2Cpp.ClassOf(it).Name;
            if (cls != SliderRow && cls != ChoiceRow) continue;
            if (cls == ChoiceRow)
            {
                // A list of choices (for example the blur type): kept as a number, switched at the keyframe, never blended.
                var sel = new Jibbers.Interop.Game.bee(it);
                if (sel.bequ == 0 || sel.beqv == 0) continue;
                string slabel;
                try { slabel = new Jibbers.Interop.Game.bdu(it).mif() ?? ""; } catch { slabel = ""; }
                slabel = slabel.Split(':')[0].Trim();
                if (slabel.Length == 0) slabel = $"Choice {found.Count + 1}";
                while (!names.Add(slabel)) slabel += "'";
                string[] opts;
                try { opts = sel.beqt == 0 ? Array.Empty<string>() : Il2Cpp.ArrayObjects(sel.beqt).Select(o => o == 0 ? "" : Il2Cpp.ReadString(o)).ToArray(); } catch { opts = Array.Empty<string>(); }
                var sp = new FxParam { Label = slabel, Get = sel.bequ, Set = sel.beqv, Row = it, Idx = i, IsInt = true, Options = opts, Min = 0, Max = Math.Max(opts.Length - 1, 1) };
                pins.Add(new GameRef(it)); pins.Add(new GameRef(sel.bequ)); pins.Add(new GameRef(sel.beqv));
                try { sp.Default = FxRead(sp); } catch { }
                found.Add(sp);
                Log($"TLFX: fx choice '{slabel}' options [{string.Join(", ", opts)}] value {sp.Default:0}");
                continue;
            }
            var q = new Jibbers.Interop.Game.bec(it);
            if (q.beqh == 0 || q.beqi == 0) continue;
            string label;
            try { label = new Jibbers.Interop.Game.bdu(it).mif() ?? ""; } catch { label = ""; }
            label = label.Split(':')[0].Trim();
            if (label.Length == 0) label = $"Effect {found.Count + 1}";
            while (!names.Add(label)) label += "'";
            float lo = q.beql, hi = q.beqm;
            var p = new FxParam { Label = label, Get = q.beqh, Set = q.beqi, Row = it, Idx = i, Min = lo, Max = hi };
            pins.Add(new GameRef(it)); pins.Add(new GameRef(q.beqh)); pins.Add(new GameRef(q.beqi));
            float cur = 0;
            try { cur = FxRead(p); } catch { }
            p.Default = cur;
            if (!(hi > lo)) { lo = Math.Min(0, cur - 1); hi = Math.Max(1, cur + 1); p.Min = lo; p.Max = hi; }
            found.Add(p);
            Log($"TLFX: fx slider '{label}' range {p.Min:0.###}..{p.Max:0.###} (raw {q.beql:0.###}..{q.beqm:0.###}) value {cur:0.###}");
        }
        DropFx(); fx.AddRange(found); fxKeep.AddRange(pins);
        // Values a previous replay left behind (set from the effects window): back to what the game had.
        if (fxPending.Count > 0)
        {
            foreach (var p in fx) if (fxPending.TryGetValue(p.Label, out var o)) { try { FxWriteRaw(p, o); } catch { } }
            fxPending.Clear();
        }
        fxList = best; fxListCount = count; fxLastCount = bestCount;
        fxMenuSeen = menu.Ptr;
        Log($"TLFX: {fx.Count} image effect sliders found");
    }

    void ApplyFx()
    {
        if (fx.Count == 0 || !inReplay || !Enabled) return;
        var cmenu = Recorder.Instance.Raw.cameraEffectsMenu;
        if (cmenu.Ptr == 0 || cmenu.bevj.Ptr != fxMenuSeen)
        {
            // The Camera Effects menu is gone or was rebuilt: its sliders are stale, never call them.
            DropFx();
            return;
        }
        if (Unity.Time < fxHoldUntil) return;
        if (!FxListIntact()) { Log("TLFX: the Camera Effects menu changed, image effect sliders will be scanned again"); DropFx(); nextFxScan = Unity.Time + 1f; return; }
        if (Unity.Time < fxPreviewUntil) return;
        var f = CurFrame;
        var fishP = FisheyeParam();
        var fish = HankModPack.ReplayCameraMod.Instance;
        foreach (var p in fx)
        {
            if (fishP != null && ReferenceEquals(p, fishP) && fish is { WantsFisheye: true })
            {
                var target = FisheyeValue(p, fish.FisheyeAmount, fish.FisheyeInvert);
                if (!fxOrig.ContainsKey(p.Label)) fxOrig[p.Label] = FxRead(p);
                if (Math.Abs(FxRead(p) - target) > 1e-4f * Math.Max(1, Math.Abs(p.Max - p.Min))) FxWrite(p, target);
                continue;
            }
            var keys = ordered.Where(o => o.D.Fx.ContainsKey(p.Label)).ToArray();
            if (keys.Length == 0)
            {
                if (fxOrig.TryGetValue(p.Label, out var o)) { FxWrite(p, o); fxOrig.Remove(p.Label); lastFx.Remove(p.Label); }
                continue;
            }
            if (f < keys[0].Frame)
            {
                // Before the first keyframe: the game's own value.
                if (fxOrig.TryGetValue(p.Label, out var o0)) { FxWrite(p, o0); fxOrig.Remove(p.Label); lastFx.Remove(p.Label); }
                continue;
            }
            float v;
            if (keys.Length == 1 || f >= keys[^1].Frame) v = keys[^1].D.Fx[p.Label];
            else
            {
                v = keys[^1].D.Fx[p.Label];
                for (var i = 0; i < keys.Length - 1; i++)
                {
                    if (f > keys[i + 1].Frame) continue;
                    var span = keys[i + 1].Frame - keys[i].Frame;
                    var u = span <= 0 ? 1 : (f - keys[i].Frame) / span;
                    if (Smooth) u = u * u * (3 - 2 * u);
                    var a = keys[i].D.Fx[p.Label]; var b = keys[i + 1].D.Fx[p.Label];
                    v = p.IsInt ? a : a + (b - a) * u;
                    break;
                }
            }
            if (!fxOrig.ContainsKey(p.Label)) fxOrig[p.Label] = FxRead(p);
            // The game may put its own value back between frames, so compare with what the slider holds now (not with our last write).
            var now = FxRead(p);
            if (Math.Abs(now - v) > 1e-4f * Math.Max(1, Math.Abs(p.Max - p.Min)))
            {
                FxWrite(p, v);
                if (lastFx.TryAdd(p.Label, v)) Log($"TLFX: image effect '{p.Label}' driven by keyframes (now {now:0.###} -> {v:0.###}, read back {FxRead(p):0.###})");
                lastFx[p.Label] = v;
            }
        }
    }

    // ================= the Fisheye tab: lens, picture format (bars) and black contour, all through the game's own image effects =================

    FxParam? FxBy(string label) => fx.FirstOrDefault(p => !p.Stale && p.Label == label);

    /// <summary>Sets an image effect like the sliders of the other tabs do: the value goes to the game at once and to the selected keyframe (one is placed when none is selected).</summary>
    void FxSetKey(FxParam q, float v)
    {
        var k = SelOrCreate(); k.D.Fx[q.Label] = v; dirty = true; fxPreviewUntil = Unity.Time + 1.5f;
        try { FxWrite(q, v); PushFx(); } catch { }
        SyncKeyframes();
    }

    static float ScreenAspect()
    {
        try { var sc = Unity.Class("UnityEngine.Screen"); var w = Il2Cpp.Unbox<int>(Unity.CallStatic(sc, "get_width")); var h = Il2Cpp.Unbox<int>(Unity.CallStatic(sc, "get_height")); if (w > 0 && h > 0) return w / (float)h; } catch { }
        return 16f / 9f;
    }

    /// <summary>The black bars of a picture format on this screen: 4:3 on a wide screen = bars left and right, 21:9 = bars above and below (each bar is this share of the screen).</summary>
    void FisheyeFormat(float aspect, string name)
    {
        var scr = ScreenAspect(); float vb = 0, hb = 0;
        if (aspect < scr - 0.01f) vb = (1f - aspect / scr) / 2f; else if (aspect > scr + 0.01f) hb = (1f - scr / aspect) / 2f;
        HankModPack.PhotoCam.SideBars = vb; HankModPack.PhotoCam.TopBars = hb; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Side Bars", vb); PhotoWrite("Photo/Top Bars", hb);
        Log($"TLFX: fisheye tab: format {name} on a {scr:0.00} screen: side bars {vb:0.000}, top / bottom bars {hb:0.000}");
    }

    // ================= fisheye (driven by the Replay Camera) =================

    FxParam? FisheyeParam()
    {
        FxParam? best = null; var rank = 0;
        foreach (var p in fx)
        {
            if (p.IsInt || p.Stale) continue;
            var l = p.Label.ToLowerInvariant();
            var r = l.Contains("fisheye") ? 4 : l.Contains("lens") && l.Contains("distortion") ? 3 : l.Contains("distortion") && !l.Contains("chromatic") ? 2 : l.Contains("panini") ? 1 : 0;
            if (r > rank) { rank = r; best = p; }
        }
        if (best != null && logged.Add("fish:" + best.Label)) Log($"TLFX: fisheye uses the image effect '{best.Label}' ({best.Min:0.###}..{best.Max:0.###})");
        if (best == null && HankModPack.ReplayCameraMod.Instance is { WantsFisheye: true } && logged.Add("fishnone")) Log("TLFX: fisheye: no lens distortion slider found (open the Camera Effects menu once); only the wide FOV is applied");
        return best;
    }

    static float FisheyeValue(FxParam p, float amount, bool invert)
    {
        if (p.Min < 0 && p.Max > 0) return amount * (invert ? p.Min : p.Max);
        return p.Min + (p.Max - p.Min) * amount;
    }

    string FisheyeInfo()
    {
        var p = FisheyeParam();
        return p == null ? "Open the Camera Effects menu once so the lens distortion can be found (until then only the FOV widens)." : $"Lens distortion: '{p.Label}'.";
    }

    void RestoreFx()
    {
        if (!FxListIntact()) { foreach (var kv in fxOrig) fxPending.TryAdd(kv.Key, kv.Value); fxOrig.Clear(); lastFx.Clear(); return; }
        foreach (var p in fx)
            if (fxOrig.TryGetValue(p.Label, out var o)) { try { FxWriteRaw(p, o); } catch { } }
        fxOrig.Clear(); lastFx.Clear();
        PushFx(force: true);
    }

    // ================= rows in the game's keyframe panel =================

    struct Binding { public Func<float>? GetF; public Action<float>? SetF; public Func<bool>? GetB; public Action<bool>? SetB; public Action? Act; public Func<string>? GetS; public Action<string>? SetS; }
    static readonly List<Binding> bindings = new();
    static Il2CppClass? funcFloat, funcBool, funcString, actionFloat, actionBool, actionPlain, actionString;
    static readonly List<GameRef> keep = new();

    [UnmanagedCallersOnly] static float GetF(nint ctx, nint m) { try { return bindings[(int)ctx].GetF!(); } catch { return 0; } }
    [UnmanagedCallersOnly] static byte GetB(nint ctx, nint m) { try { return (byte)(bindings[(int)ctx].GetB!() ? 1 : 0); } catch { return 0; } }
    [UnmanagedCallersOnly] static void SetF(nint ctx, float v, nint m) { try { bindings[(int)ctx].SetF!(v); } catch (Exception e) { current?.LogOnce("setf", e); } }
    [UnmanagedCallersOnly] static nint GetS(nint ctx, nint m) { try { return Il2Cpp.String(bindings[(int)ctx].GetS!()); } catch { return 0; } }
    [UnmanagedCallersOnly] static void SetS(nint ctx, nint str, nint m) { try { bindings[(int)ctx].SetS!(str == 0 ? "" : Il2Cpp.ReadString(str)); } catch (Exception e) { current?.LogOnce("sets", e); } }
    [UnmanagedCallersOnly] static void RunAct(nint ctx, nint m) { try { bindings[(int)ctx].Act!(); } catch (Exception e) { current?.LogOnce("act", e); } }
    [UnmanagedCallersOnly] static void SetB(nint ctx, byte v, nint m) { try { bindings[(int)ctx].SetB!(v != 0); } catch (Exception e) { current?.LogOnce("setb", e); } }

    nint MakeDelegate(Il2CppClass k, nint fn, Binding b)
    {
        int idx;
        lock (bindings) { idx = bindings.Count; bindings.Add(b); }
        var d = Delegates.Native(k, fn, idx);
        keep.Add(new GameRef(d));
        return d;
    }

    void InitDelegateClasses()
    {
        if (funcFloat != null) return;
        var single = Il2Cpp.RequireClass("mscorlib.dll", "System.Single");
        var boolean = Il2Cpp.RequireClass("mscorlib.dll", "System.Boolean");
        var func = Il2Cpp.RequireClass("mscorlib.dll", "System.Func`1");
        funcFloat = Delegates.Instantiate(func, single);
        funcBool = Delegates.Instantiate(func, boolean);
        funcString = Delegates.Instantiate(func, Il2Cpp.RequireClass("mscorlib.dll", "System.String"));
        actionFloat = Delegates.ActionOf(single);
        actionBool = Delegates.ActionOf(boolean);
        actionString = Delegates.ActionOf(Il2Cpp.RequireClass("mscorlib.dll", "System.String"));
        actionPlain = Il2Cpp.RequireClass("mscorlib.dll", "System.Action");
    }

    void Touch(KfData d, bool previewTime, bool previewShk)
    {
        dirty = true;
        previewUntil = Unity.Time + 1.5f;
        previewTod = previewTime ? d.TodVal : -1;
        previewShake = previewShk ? d : null;
        SyncKeyframes();
    }

    void InjectMenus()
    {
        if (!inReplay || !Enabled || !MenuRows) return;
        var now = Unity.Time;

        // The game's keyframe panels.
        foreach (var (menu, title) in menuTitle.ToList())
        {
            if (Unity.IsNull(menu)) { menuTitle.Remove(menu); continue; }
            if (!title.StartsWith("Keyframe #", StringComparison.OrdinalIgnoreCase)) continue;
            PinWindowLeft(menu);
            if (injected.Contains(menu)) continue;
            if (now - (menuTouched.TryGetValue(menu, out var t) ? t : -10f) < 0.2f) continue;
            injected.Add(menu);
            try { AddRows(menu, title); }
            catch (Exception e) { Log($"TLFX: could not add the rows to '{title}': {e}"); }
        }
    }

    readonly Dictionary<nint, nint> pinWindow = new();
    bool pinLogged;
    /// <summary>The game opens the keyframe window above the chosen keyframe, over the middle of the picture: it is kept at the left edge of the screen instead.</summary>
    void PinWindowLeft(nint menu)
    {
        try
        {
            var tr = Unity.Transform(menu);
            if (tr == 0) return;
            // The screen: the top of the UI hierarchy (the canvas). The window: the highest parent that is still clearly smaller than the screen.
            var root = tr; var chain = new List<nint> { tr };
            for (var i = 0; i < 12; i++) { var par = Unity.Call(root, "get_parent"); if (par == 0 || Unity.IsNull(par)) break; root = par; chain.Add(par); }
            var rr = Unity.Call<Rect>(root, "get_rect"); var rs = Unity.Call<Vector3>(root, "get_lossyScale").X;
            if (rr.Width <= 1 || rs <= 0) return;
            var screenW = rr.Width * rs;
            if (!pinWindow.TryGetValue(menu, out var win) || Unity.IsNull(win))
            {
                win = tr;
                for (var i = 1; i < chain.Count - 1; i++)
                {
                    var r = Unity.Call<Rect>(chain[i], "get_rect"); var sc = Unity.Call<Vector3>(chain[i], "get_lossyScale").X;
                    if (r.Width * sc < screenW * 0.5f) win = chain[i]; else break;
                }
                pinWindow[menu] = win;
                if (!pinLogged) { pinLogged = true; var wr0 = Unity.Call<Rect>(win, "get_rect"); Log($"TLFX: keyframe window = '{Unity.Name(win)}' ({wr0.Width:0}x{wr0.Height:0}), screen {rr.Width:0} wide"); }
            }
            var wr = Unity.Call<Rect>(win, "get_rect"); var ws = Unity.Call<Vector3>(win, "get_lossyScale").X;
            var wp = Unity.Call<Vector3>(win, "get_position");
            var rp = Unity.Call<Vector3>(root, "get_position");
            var screenLeft = rp.X + rr.X * rs;
            var left = wp.X + wr.X * ws;
            var want = screenLeft + screenW * 0.01f;
            if (Math.Abs(want - left) > 0.5f * Math.Max(rs, 0.0001f)) { wp = new Vector3(wp.X + (want - left), wp.Y, wp.Z); Unity.Call(win, "set_position", (nint)(&wp)); }
        }
        catch (Exception e) { LogOnce("pinwin", e); }
    }

    string InfoText()
    {
        var k = Selected();
        if (k == null) return $"Playhead at frame {curFrame:0}: no effect keyframe here. Moving a slider creates one; {DeleteKey} deletes it.";
        return $"Playhead at frame {curFrame:0}: effect keyframe at frame {k.Frame} ({keys.IndexOf(k) + 1} of {keys.Count}); {DeleteKey} deletes it.";
    }

    const string SunDir = "Sun/Direction", SunHeight = "Sun/Height", MoonPh = "Moon/Phase";

    static bool InTab(string label, string tab) => GroupOfFx(label) == tab;

    static string GroupOfFx(string label)
    {
        if (label.StartsWith("Lamp/") || label.StartsWith("Free/")) return "Lights";
        if (label.StartsWith("Env/")) return LampNames.Any(n => label.StartsWith("Env/" + n)) ? "Lights" : "Weather";
        if (label.StartsWith("Sun/") || label.StartsWith("Moon/")) return "Weather";
        if (label.StartsWith("Pad/")) return "Input Visualizer";
        if (label.StartsWith("Photo/")) return "Photo camera";
        if (label.StartsWith("Cam/DroneOn")) return "Drone view";
        if (label.StartsWith("Cam/Pov")) return "POV";
        if (label.StartsWith("Cam/")) return "Follow cam";
        var l = label.ToLowerInvariant();
        if (l.Contains("blur") || l.Contains("falloff") || l.Contains("tilt") || l.Contains("radial") || l.Contains("gaussian") || l.Contains("bokeh") || l.EndsWith("/radius") || l.EndsWith("/width")) return "Blur";
        if (l.Contains("distortion") || l.Contains("panini") || l.Contains("pixel") || l.Contains("chromatic") || l.Contains("sharp") || l.Contains("focus") || l.Contains("depth") || l.Contains("dof")) return "Lens & Focus";
        if (l.Contains("exposure") || l.Contains("bright") || l.Contains("contrast") || l.Contains("fade") || l.Contains("highlight") || l.Contains("shadow")) return "Exposure & Tone";
        if (l.Contains("saturation") || l.Contains("temperature") || l.Contains("sepia") || l.Contains("tint")) return "Color";
        return "Stylize";
    }

    static Il2CppClass? tmpText;

    /// <summary>The text the player sees on a row, e.g. "Frame: 407" (before the colon).</summary>
    string VisibleLabel(nint item)
    {
        try
        {
            var rect = new Jibbers.Interop.Game.bdu(item)._beos_k__BackingField.Ptr;
            if (rect == 0) return "";
            tmpText ??= Il2Cpp.RequireClass("Unity.TextMeshPro.dll", "TMPro.TMP_Text");
            var texts = Unity.GetComponentsInChildren(rect, tmpText.Value, true);
            foreach (var t in texts)
            {
                var str = Unity.Call(t, "get_text");
                var text = str == 0 ? "" : Il2Cpp.ReadString(str);
                if (!string.IsNullOrWhiteSpace(text)) return text.Split(':')[0].Trim();
            }
        }
        catch (Exception e) { LogOnce("vislabel", e); }
        return "";
    }

    string ItemLabel(nint item)
    {
        var vis = VisibleLabel(item);
        if (vis.Length > 0) return vis;
        var q = new Jibbers.Interop.Game.bdu(item);
        string l = "";
        try { l = q.mif() ?? ""; } catch { }
        if (l.Length == 0) { try { l = q._beoq_k__BackingField ?? ""; } catch { } }
        if (l.Length == 0) { try { l = q._beor_k__BackingField ?? ""; } catch { } }
        return l;
    }

    /// <summary>Groups the game's own keyframe rows (Frame, Path, Transition, Position, Look... in "Transition"; FOV, Roll, Time Scale, Command in "Camera") into collapsible tabs.</summary>
    void OrganizeBase(RawFormMenu menu, Func<Action, nint> AC)
    {
        nint list = 0;
        if (menu.bemv.Ptr != 0) list = menu.bemv.betb;
        if (list == 0)
        {
            // The usual root is not set. The log shows two lists: slx (the top-level rows, 20 here) and sly (the same plus the rows nested in
            // Copy|Paste and Duplicate|Delete, 24). Group through slx, the top-level one.
            list = menu.bemq;
            if (list == 0 || Unity.Call<int>(list, "get_Count") < 8) { Log("TLFX: could not find the keyframe panel's rows"); return; }
        }
        var n = Unity.Call<int>(list, "get_Count");
        var items = new List<nint>();
        for (var i = 0; i < n; i++) items.Add(Unity.Call(list, "get_Item", (nint)(&i)));
        Log($"TLFX: keyframe panel has {n} top-level rows: " + string.Join(" | ", items.Select(it => $"{Il2Cpp.ClassOf(it).Name}:{ItemLabel(it)}")));

        var groups = new (string Title, string[] Words)[]
        {
            ("Transition", new[] { "frame", "path", "transition", "position", "look", "rotation", "adjust" }),
            ("Camera", new[] { "fov", "roll", "time scale", "timescale", "command" }),
        };
        var picked = new List<nint>[groups.Length];
        for (var g = 0; g < groups.Length; g++) picked[g] = new List<nint>();
        var firstIndex = int.MaxValue;
        for (var i = 0; i < items.Count; i++)
        {
            var cls = Il2Cpp.ClassOf(items[i]).Name;
            if (cls == HorizontalRow || cls == SeparatorRow || cls == HeaderRow) continue; // horizontal rows (Copy/Paste, Duplicate/Delete), separators, headers stay where they are
            var label = ItemLabel(items[i]).ToLowerInvariant();
            if (label.Length == 0) continue;
            for (var g = 0; g < groups.Length; g++)
                if (groups[g].Words.Any(w => label.Contains(w))) { picked[g].Add(items[i]); firstIndex = Math.Min(firstIndex, i); break; }
        }
        if (firstIndex == int.MaxValue)
        {
            // Labels unreadable: fall back to the known order of the panel (Frame, Path, Transition In/Out, Position Mode, Position, Look, Rotation, Adjust Pose, FOV, Roll, Time Scale, Command).
            var content = new List<int>();
            for (var i = 0; i < items.Count; i++)
            {
                var cls = Il2Cpp.ClassOf(items[i]).Name;
                if (cls == HorizontalRow || cls == SeparatorRow || cls == HeaderRow) continue;
                if (content.Count == 0 && cls == ButtonRow) continue;       // the Back button
                content.Add(i);
            }
            if (content.Count >= 12)
            {
                var map = new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1 };
                for (var c = 0; c < content.Count && c < map.Length; c++) { picked[map[c]].Add(items[content[c]]); firstIndex = Math.Min(firstIndex, content[c]); }
                Log("TLFX: base keyframe rows grouped by position (labels unreadable)");
            }
        }
        if (firstIndex == int.MaxValue) { Log("TLFX: no base keyframe rows recognised"); return; }

        // Detach the picked rows, then put one accordion per group where the first picked row was.
        foreach (var grp in picked) foreach (var it in grp) Unity.Call(list, "Remove", it);
        var at = Math.Min(firstIndex, Unity.Call<int>(list, "get_Count"));
        for (var g = 0; g < groups.Length; g++)
        {
            if (picked[g].Count == 0) continue;
            var acc = menu.Accordion(groups[g].Title, AC(() => { }), false);
            if (acc.Ptr == 0) continue;
            Unity.Call(list, "Remove", acc.Ptr);
            var idx = at++;
            Unity.Call(list, "Insert", (nint)(&idx), acc.Ptr);
            foreach (var it in picked[g])
            {
                Unity.Call(acc.besy, "Add", it);
                try { new Jibbers.Interop.Game.bdu(it).mhu(acc); } catch (Exception e) { LogOnce("hka", e); }
            }
        }
        Log($"TLFX: base keyframe rows grouped into {groups.Count((x) => true)} tabs");
    }

    void AddRows(nint menuPtr, string where)
    {
        InitDelegateClasses();
        var menu = new RawFormMenu(menuPtr);

        var getF = (nint)(delegate* unmanaged<nint, nint, float>)&GetF;
        var getB = (nint)(delegate* unmanaged<nint, nint, byte>)&GetB;
        var getS = (nint)(delegate* unmanaged<nint, nint, nint>)&GetS;
        var setF = (nint)(delegate* unmanaged<nint, float, nint, void>)&SetF;
        var setB = (nint)(delegate* unmanaged<nint, byte, nint, void>)&SetB;
        var runAct = (nint)(delegate* unmanaged<nint, nint, void>)&RunAct;

        nint GF(Func<float> g) => MakeDelegate(funcFloat!.Value, getF, new Binding { GetF = g });
        nint SF(Action<float> s) => MakeDelegate(actionFloat!.Value, setF, new Binding { SetF = s });
        nint GB(Func<bool> g) => MakeDelegate(funcBool!.Value, getB, new Binding { GetB = g });
        nint SB(Action<bool> s) => MakeDelegate(actionBool!.Value, setB, new Binding { SetB = s });
        nint GS(Func<string> g) => MakeDelegate(funcString!.Value, getS, new Binding { GetS = g });
        nint AC(Action a) => MakeDelegate(actionPlain!.Value, runAct, new Binding { Act = a });
        var setS = (nint)(delegate* unmanaged<nint, nint, nint, void>)&SetS;
        nint SS(Action<string> a) => MakeDelegate(actionString!.Value, setS, new Binding { SetS = a });

        // 1. The game's own rows, grouped into tabs.
        if (OrganizeBaseRows)
        {
            try { OrganizeBase(menu, AC); }
            catch (Exception e) { Log($"TLFX: could not group the base keyframe rows: {e}"); }
        }
        // Right under the game's own "Delete keyframe": the same for the effect keyframes.
        menu.Button("Delete effects keyframe", AC(DeleteHere));
        menu.Button("Delete ALL effects keyframes (press twice)", AC(DeleteAllFxKeyframes));

        EnvEnsure();
        void EnvSubRows(string tn)
        {
            EnvEnsure();
            if (tn != "Cam Lamp" && lamps.ContainsKey(tn)) menu.mfh("Game lights on", GB(() => lamps.TryGetValue(tn, out var lo) && !lo.Off), SB(v => SetLampOff(tn, !v)), false);
            if (tn == "Cam Lamp") menu.mfh("Cam lamp on (the game's Cam Lamp)", GB(() => lightMode == "CamLight"), SB(v => SetLights(v ? "CamLight" : "Off")), false);
            EnvMenuRows(tn, 1);   // the other on / off switches of this light come first, before any slider
            if (LampNames.Contains(tn) && lamps.ContainsKey(tn))
            {
                menu.Slider("Red", 0f, 1f, GF(() => lamps.TryGetValue(tn, out var l) ? l.R : 0f), SF(v => SetLampColor(tn, 0, v)), 0.01f, 2);
                menu.Slider("Green", 0f, 1f, GF(() => lamps.TryGetValue(tn, out var l) ? l.G : 0f), SF(v => SetLampColor(tn, 1, v)), 0.01f, 2);
                menu.Slider("Blue", 0f, 1f, GF(() => lamps.TryGetValue(tn, out var l) ? l.B : 0f), SF(v => SetLampColor(tn, 2, v)), 0.01f, 2);
            }
            if (tn == "Cam Lamp")
            {
                menu.Accordion("Lens (beam pattern, any light)", AC(() =>
                {
                    for (var li = 0; li < LensNames.Length; li++) { var idx = li; menu.Button(LensNames[li], AC(() => lampLens = idx)); }
                }), false);
                menu.Accordion("Light preset (type, power, beam)", AC(() =>
                {
                    for (var pi = 0; pi < LampPresets.Length; pi++) { var idx = pi; menu.Button(LampPresets[pi].Name, AC(() => LampPreset(idx))); }
                }), false);
                menu.Accordion("Shadows", AC(() =>
                {
                    menu.Info(GS(() => "Now: " + ShadowNames[lampShadows]), false, null, 0f);
                    for (var si = 0; si < 3; si++) { var idx = si; menu.Button(ShadowNames[si], AC(() => lampShadows = idx)); }
                }), false);
                foreach (var prm in LampParams) { var q = prm; menu.Slider(q.Name, q.Min, q.Max, GF(() => LampShown(q.Key)), SF(v => LampSet(q.Key, v)), q.Step, q.Dec); }
            }
            EnvMenuRows(tn, 2);
        }
        void EnvMenuRows(string group, int mode = 0)   // 0 = all rows, 1 = only the on / off switches, 2 = everything else
        {
            EnvEnsure();
            var mine = envOpts.Where(e => e.Group == group).ToList();
            if (mine.Count == 0) { if (mode != 1) menu.Info(GS(() => "F3 menu options appear once the environment menu (F3) has been opened."), false, null, 0f); return; }
            if (mode == 1) mine = mine.Where(x => x.IsBool).ToList(); else if (mode == 2) mine = mine.Where(x => !x.IsBool).ToList();
            
            foreach (var e0 in mine)
            {
                var e = e0;
                if (group == "Cam Lamp" && (EnvShort(e) == "Intensity" || EnvShort(e) == "Range")) continue;   // the mod's own lamp has its own settings
                if (e.IsBool) { menu.mfh(EnvShort(e), GB(() => EnvRead(e) > 0.5f), SB(v => EnvSet(e, v ? 1 : 0)), false); continue; }
                if (e.IsInt && e.Options is { Length: > 0 })
                {
                    menu.Accordion(EnvShort(e), AC(() =>
                    {
                        menu.Info(GS(() => { var i = (int)Math.Round(EnvRead(e)); return "Now: " + (i >= 0 && i < e.Options.Length ? e.Options[i] : i.ToString()); }), false, null, 0f);
                        for (var oi = 0; oi < e.Options.Length; oi++) { var idx = oi; menu.Button(e.Options[oi], AC(() => EnvSet(e, idx))); }
                    }), false);
                    continue;
                }
                menu.Slider(EnvShort(e), e.Min, e.Max, GF(() => EnvRead(e)), SF(v => EnvSet(e, v)), Math.Max((e.Max - e.Min) / 200f, 0.0001f), 2);
            }
        }

        // 2. Our rows, in tabs laid out like the Camera Effects menu.
        void Tab(string title, Action rows)
        {
            // A coloured dot, in the colour of the tab's icon on the FX timeline, before the name (rich text).
            var c = TabColors.FirstOrDefault(t => t.Tab == title).C;
            var hex = c.A > 0 ? $"{(int)(c.R * 255):X2}{(int)(c.G * 255):X2}{(int)(c.B * 255):X2}" : "FFFFFF";
            menu.Accordion($"<color=#{hex}>\u25CF</color> {title}", AC(rows), false);
        }

        menu.Header("Timeline FX: effect keyframes");
        menu.Info(GS(InfoText), false, null, 0f);
        menu.Button("Reset all effect keyframes", AC(RemoveAllEffectKeyframes));
        menu.mfh("Cam lamp (the game's Cam Lamp)", GB(() => lightMode == "CamLight"), SB(v => SetLights(v ? "CamLight" : "Off")), false);

        Tab("Weather", () =>
        {
            EditButtons(menu, AC, GS, "Weather", null);
            void Sky(string label, string key, float min, float max, float step, Func<Jibbers.Interop.Game.EnvironmentManager, float> live)
                => menu.Slider(label, min, max,
                    GF(() => Selected() is { } k && k.D.Fx.TryGetValue(key, out var v) ? v : (EnvManager.First() is { } e ? live(e.Raw) : 0f)),
                    SF(v => { var k = SelOrCreate(); k.D.Fx[key] = v; dirty = true; SyncKeyframes(); }), step, 1);
            menu.Accordion("Time", AC(() =>
            {
                menu.Slider("Time of day", 0f, 1f, GF(() => Selected()?.D.TodVal ?? CurrentEnvTime()), SF(v => { var k = SelOrCreate(); k.D.TodVal = v; k.D.Tod = true; Touch(k.D, true, false); }), 0.01f, 2);
                EnvMenuRows("Time");
            }), false);
            menu.Accordion("Sun", AC(() =>
            {
                Sky("Sun direction", SunDir, 0f, 360f, 1f, e => e.sunYAngle);
                Sky("Sun height", SunHeight, 0f, 90f, 1f, e => e.sunPeakAngle);
                EnvMenuRows("Sun");
            }), false);
            menu.Accordion("Moon", AC(() =>
            {
                Sky("Moon phase", MoonPh, 0f, 1f, 0.01f, e => e.moonPhase);
                EnvMenuRows("Moon");
            }), false);
            foreach (var sub in WeatherSubs.Skip(3)) { var sn = sub; menu.Accordion(sn, AC(() => EnvSubRows(sn)), false); }
        });
        Tab("Lights", () =>
        {
            EditButtons(menu, AC, GS, "Lights", null);
            menu.mfh("Custom object lights (placed objects)", GB(() => !HankModPack.CustomObjectsStore.LightsOff), SB(v => HankModPack.CustomObjectsStore.LightsOff = !v), false);
            foreach (var lamp in LampNames) { var ln = lamp; menu.Accordion(ln, AC(() => EnvSubRows(ln)), false); }
            menu.Accordion("Free Light", AC(() =>
            {
            menu.Info(GS(() => "Places a light at the camera. It stays there when you change frame or move through the slow motion."), false, null, 0f);
            menu.Button("Place a light here", AC(FreeAdd));
            menu.Button("Next light", AC(() => { if (freeLights.Count > 0) freeSel = (freeSel + 1) % freeLights.Count; }));
            menu.Button("Move this light to the camera", AC(() => { if (FreeCur() is { } f) FreeMoveToCamera(f); }));
            menu.mfh("Leave in game (stays lit while playing)", GB(() => FreeCur()?.Keep ?? false), SB(v => { if (FreeCur() is { } f && f.Keep != v) FreeToggleKeep(f); }), false);
            menu.mfh("Aim at the rider", GB(() => FreeCur()?.AimRider ?? false), SB(v => { if (FreeCur() is { } f && f.AimRider != v) FreeToggleAim(f); }), false);
            menu.mfh("Follow the rider (drone, also in game)", GB(() => FreeCur()?.Follow ?? false), SB(v => { if (FreeCur() is { } f && f.Follow != v) FreeToggleFollow(f); }), false);
            menu.Button("Drone model: None / Simple / Game", AC(() => { if (FreeCur() is { } f) FreeCycleModel(f, 1); }));
            for (var di = 0; di < DroneSliders.Length; di++) { var q = DroneSliders[di]; var k = di; menu.Slider("Drone: " + q.Name, q.Min, q.Max, GF(() => FreeCur() is { } f ? DroneGet(f, k) : 0f), SF(v => { if (FreeCur() is { } f) FreeSetDrone(f, k, v); }), q.Step, q.Dec); }
            for (var si = 0; si < SwaySliders.Length; si++) { var q = SwaySliders[si]; var k = 11 + si; menu.Slider(q.Name, q.Min, q.Max, GF(() => FreeCur() is { } f ? DroneGet(f, k) : 0f), SF(v => { if (FreeCur() is { } f) FreeSetDrone(f, k, v); }), q.Step, q.Dec); }
            menu.Slider("Rotation (yaw)", -180f, 180f, GF(() => FreeCur() is { } f ? FreeAngles(f.Rot).Yaw : 0f), SF(v => { if (FreeCur() is { } f) FreeSetAngles(f, v, FreeAngles(f.Rot).Pitch); }), 1f, 0);
            menu.Slider("Tilt (pitch)", -90f, 90f, GF(() => FreeCur() is { } f ? FreeAngles(f.Rot).Pitch : 0f), SF(v => { if (FreeCur() is { } f) FreeSetAngles(f, FreeAngles(f.Rot).Yaw, v); }), 1f, 0);
            menu.Slider("Position X", -3000f, 3000f, GF(() => FreeCur()?.Pos.X ?? 0f), SF(v => { if (FreeCur() is { } f) FreeSetPos(f, 0, v); }), 0.1f, 1);
            menu.Slider("Position Y (height)", -500f, 1000f, GF(() => FreeCur()?.Pos.Y ?? 0f), SF(v => { if (FreeCur() is { } f) FreeSetPos(f, 1, v); }), 0.1f, 1);
            menu.Slider("Position Z", -3000f, 3000f, GF(() => FreeCur()?.Pos.Z ?? 0f), SF(v => { if (FreeCur() is { } f) FreeSetPos(f, 2, v); }), 0.1f, 1);
            menu.Accordion("Saved sets of lights (this map)", AC(() =>
            {
                menu.Info(GS(() => LightSetsLast.Length > 0 ? LightSetsLast : LightSetsInfo()), false, null, 0f);
                menu.TextInput("Name", GS(() => lightSetName.Length == 0 ? "(automatic name)" : lightSetName), SS(v => lightSetName = v), "Set name");
                menu.Button("Save the current lights as this set", AC(() => { LightSetSave(lightSetName); lightSetName = ""; }));
                string Cur() { var n = LightSetNames(); return n.Count == 0 ? "" : n[Math.Clamp(lightSetPick, 0, n.Count - 1)]; }
                menu.Info(GS(() => Cur().Length == 0 ? "Chosen set: (none saved)" : "Chosen set: " + Cur()), false, null, 0f);
                menu.Button("Next saved set", AC(() => { var n = LightSetNames(); if (n.Count > 0) lightSetPick = (lightSetPick + 1) % n.Count; }));
                menu.Button("Load the chosen set (replaces the lights)", AC(() => { if (Cur().Length > 0) LightSetLoad(Cur(), true); }));
                menu.Button("Load the chosen set (adds to the lights)", AC(() => { if (Cur().Length > 0) LightSetLoad(Cur(), false); }));
                menu.Button("Overwrite the chosen set with the current lights", AC(() => { if (Cur().Length > 0) LightSetSave(Cur()); }));
                menu.Button("Delete the chosen set (press twice)", AC(() => { if (Cur().Length > 0) LightSetDeleteArmed(Cur()); }));
            }), false);
            menu.Button("Drone view: Off / Game drone / each drone (next)", AC(() => DroneViewStep(1)));
            menu.Button("Place a drone light (follows the rider)", AC(FreeAddDrone));
            menu.Button("Place a static drone light", AC(FreeAddStaticDrone));
            menu.Button("Place a static light that follows the rider", AC(FreeAddStaticRider));
            menu.Button("Place a light ahead of the camera", AC(FreeAddAhead));
            menu.Slider("Place distance (m)", 1f, 500f, GF(() => freeAhead), SF(v => freeAhead = v), 1f, 0);
            menu.Button("Next lens (beam pattern)", AC(() => { if (FreeCur() is { } f) { f.Lens = (f.Lens + 1) % LensNames.Length; FreeApply(f); FreeStore(f); } }));
            menu.Button("Move 1 m forward (camera axes)", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 0, 1f); }));
            menu.Button("Move 1 m back", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 0, -1f); }));
            menu.Button("Move 1 m right", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 1, 1f); }));
            menu.Button("Move 1 m left", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 1, -1f); }));
            menu.Button("Move 1 m up", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 2, 1f); }));
            menu.Button("Move 1 m down", AC(() => { if (FreeCur() is { } f) FreeMoveRel(f, 2, -1f); }));
            menu.Button("Duplicate this light", AC(() => { if (FreeCur() is { } f) FreeDuplicate(f); }));
            menu.Button("Remove this light", AC(() => FreeRemove(freeSel)));
            menu.Button("Remove all free lights", AC(FreeClear));
            menu.Button("Delete the game keyframe here", AC(DeleteGameKeyframeHere));
            menu.Button("Light ON / OFF", AC(() => { if (FreeCur() is { } f) { f.On = !f.On; FreeApply(f); FreeStore(f); } }));
            menu.Button("Shadows: Off / Hard / Soft", AC(() => { if (FreeCur() is { } f) { f.Shadows = (f.Shadows + 1) % 3; FreeApply(f); FreeStore(f); } }));
            menu.Button("Next lens / lamp type", AC(() => { if (FreeCur() is { } f) FreeLens(f, freeLens + 1); }));
            for (var i = 0; i < FreeSliders.Length; i++)
            {
                var q = FreeSliders[i]; var k = i;
                menu.Slider(q.Name, q.Min, q.Max, GF(() => FreeCur() is { } f ? FreeGet(f, k) : 0f), SF(v => { if (FreeCur() is { } f) FreeSetV(f, k, v); }), q.Step, q.Dec);
            }
        }), false);
        });

        void Shake(string label, float min, float max, Func<KfData, float> get, Action<KfData, float> set, float step, int dec)
            => menu.Slider(label, min, max, GF(() => get(Selected()?.D ?? new KfData())), SF(v => { var k = SelOrCreate(); set(k.D, v); k.D.ShakeOn = true; Touch(k.D, false, true); }), step, dec);
        Tab("Camera Shake", () =>
        {
            EditButtons(menu, AC, GS, "Camera Shake", null);
            Shake("Strength", 0f, 1f, d => d.Shake, (d, v) => d.Shake = v, 0.01f, 2);
            Shake("Speed", 0.5f, 20f, d => d.Hz, (d, v) => d.Hz = v, 0.5f, 1);
            Shake("Smoothness (%)", 0f, 100f, d => d.Smoothness, (d, v) => d.Smoothness = v, 1f, 0);
            Shake("Rotation (%)", 0f, 100f, d => d.RotPct, (d, v) => d.RotPct = v, 1f, 0);
            Shake("Position (%)", 0f, 100f, d => d.PosPct, (d, v) => d.PosPct = v, 1f, 0);
            Shake("Roll (%)", 0f, 100f, d => d.RollPct, (d, v) => d.RollPct = v, 1f, 0);
        });

        if (HankModPack.ReplayCameraMod.Instance is { } rc)
        {
            void RcSlider(string label, string key, float min, float max, float step, int dec, Func<float> get)
                => menu.Slider(label, min, max, GF(get), SF(v => rc.Set(key, v)), step, dec);
            void RcChoice(string title, string key, Func<string> get, params string[] options)
                => menu.Accordion(title, AC(() =>
                {
                    menu.Info(GS(() => "Now: " + get()), false, null, 0f);
                    foreach (var o in options) { var opt = o; menu.Button(opt, AC(() => rc.Set(key, opt))); }
                }), false);
            void RcToggle(string label, string key, Func<bool> get)
                => menu.mfh(label, GB(get), SB(v => rc.Set(key, v)), false);
            void CamKey(string tab, string label, string key, float min, float max, float step, int dec, Func<float> baseVal)
                => menu.Slider(label, min, max,
                    GF(() => Selected() is { } k && k.D.Fx.TryGetValue("Cam/" + key, out var v) ? v : (EvalSky("Cam/" + key) ?? baseVal())),
                    SF(v => { var k = SelOrCreate(); EnsureCam(k, tab); k.D.Fx["Cam/" + key] = v; dirty = true; SyncKeyframes(); }), step, dec);
            void CamTop(string tab)
            {
                menu.Info(GS(() => "Now: " + rc.Mode + (CameraModeKey() is { } mk ? $" (keyframed: {(mk == 1 ? "Follow cam" : mk == 2 ? "POV" : mk == 3 ? "Drone view" : "Off")})" : " (no camera keyframe before the playhead)")), false, null, 0f);
                EditButtons(menu, AC, GS, tab, null);
                menu.Info(GS(() => tab + " at this keyframe:"), false, null, 0f);
                menu.Horizontal(AC(() =>
                {
                    var mine = tab == "POV" ? "Cam/PovOn" : "Cam/FollowOn"; var other = tab == "POV" ? "Cam/FollowOn" : "Cam/PovOn";
                    void Pick(string name, float on) => menu.Button(name, AC(() =>
                    {
                        var k = SelOrCreate(); EnsureCam(k, tab);
                        k.D.Fx.Remove("Cam/Mode");
                        k.D.Fx[mine] = on; if (on > 0.5f && k.D.Fx.ContainsKey(other)) k.D.Fx[other] = 0; if (on > 0.5f && k.D.Fx.ContainsKey("Cam/DroneOn")) k.D.Fx["Cam/DroneOn"] = 0;
                        dirty = true; SyncKeyframes();
                    }));
                    Pick("Off", 0); Pick("On", 1);
                }));
            }

            Tab("Follow cam", () =>
            {
                CamTop("Follow cam");
                    RcChoice("Shot preset", "cam_style", () => rc.CamStyle, "Behind", "Side (right)", "Side (left)", "Front", "Drone", "Skate fisheye", "Low chase", "In-game camera", "In-game drone", "Custom");
                    CamKey("Follow cam", "Angle around the rider (180 = behind)", "Angle", 0f, 360f, 5f, 0, () => rc.CamAngle);
                    CamKey("Follow cam", "Orbit around the rider (deg/s)", "Sweep", -90f, 90f, 1f, 0, () => rc.CamSweep);
                    CamKey("Follow cam", "Distance (m)", "Distance", 0.8f, 30f, 0.1f, 1, () => rc.CamDistance);
                    CamKey("Follow cam", "Height (m)", "Height", -2f, 15f, 0.1f, 1, () => rc.CamHeight);
                    CamKey("Follow cam", "Aim height on the rider (m)", "Aim", -0.5f, 2f, 0.05f, 2, () => rc.CamAim);
                    CamKey("Follow cam", "Keep the rider in frame (%)", "Focus", 0f, 100f, 5f, 0, () => rc.CamFocus);
                    CamKey("Follow cam", "Tilt / dutch angle (deg)", "Roll", -45f, 45f, 1f, 0, () => rc.CamRoll);
                    CamKey("Follow cam", "Reactivity", "React", 0.5f, 12f, 0.5f, 1, () => rc.CamReactivity);
                    CamKey("Follow cam", "Lead-ahead (%)", "Lead", 0f, 100f, 5f, 0, () => rc.CamLead);
                    CamKey("Follow cam", "Pull back with speed (%)", "Pull", 0f, 100f, 5f, 0, () => rc.CamPull);
                    CamKey("Follow cam", "Hand-held shake (%)", "Shake", 0f, 100f, 5f, 0, () => rc.CamShake);
                    CamKey("Follow cam", "Shake speed", "ShakeSpd", 0.2f, 4f, 0.1f, 1, () => rc.CamShakeSpd);
                    CamKey("Follow cam", "Shake: position (%)", "ShakePos", 0f, 300f, 5f, 0, () => rc.CamShakePos);
                    CamKey("Follow cam", "Shake: aim (%)", "ShakeAim", 0f, 300f, 5f, 0, () => rc.CamShakeAim);
                    CamKey("Follow cam", "Shake: tilt (deg)", "ShakeRoll", 0f, 15f, 0.5f, 1, () => rc.CamShakeRoll);
                    CamKey("Follow cam", "Slow drift (%)", "Drift", 0f, 100f, 5f, 0, () => rc.CamDrift);
                    menu.Info(GS(() => FisheyeInfo()), false, null, 0f);
                    RcToggle("Fisheye", "cam_fisheye", () => rc.CamFisheye);
                    CamKey("Follow cam", "Fisheye strength (%)", "FisheyeStrength", 0f, 100f, 5f, 0, () => rc.FisheyeStrength);
                    RcToggle("Reverse the distortion", "fish_invert", () => rc.FisheyeInvert);
            });

            Tab("POV", () =>
            {
                CamTop("POV");
                    menu.Button("Learn the body axes", AC(() => rc.Recalibrate()));
                    RcChoice("POV preset", "pov_preset", () => rc.PovPreset, "Realistic (look ahead)", "GoPro helmet", "Chest cam", "Cinematic", "In-game camera", "Custom");
                    RcChoice("Lock", "pov_lock", () => rc.PovLock, "Real (look where you go)", "Head (locked)", "Head (level horizon)", "Travel direction");
                    RcChoice("Aim from", "pov_base", () => rc.PovBase, "Shoulders", "Chest", "Hips", "Head");
                    CamKey("POV", "Horizon height in the frame (% from top)", "PovHorizon", 15f, 70f, 1f, 0, () => rc.PovHorizon);
                    CamKey("POV", "Look up / down (deg)", "PovPitch", -30f, 30f, 1f, 0, () => rc.PovPitch);
                    CamKey("POV", "Over-the-shoulder look in switch (%)", "PovShoulder", 0f, 100f, 5f, 0, () => rc.PovShoulder);
                    CamKey("POV", "Shift towards the shoulder in switch (m)", "PovShift", 0f, 0.6f, 0.01f, 2, () => rc.PovShift);
                    CamKey("POV", "Max head turn over the shoulder (deg)", "PovNeck", 30f, 180f, 5f, 0, () => rc.PovNeckTurn);
                    CamKey("POV", "Calm the view in the air (%)", "PovAirStab", 0f, 100f, 5f, 0, () => rc.PovAirStab);
                    CamKey("POV", "Look along the slope (%)", "PovSlope", 0f, 100f, 5f, 0, () => rc.PovSlope);
                    CamKey("POV", "Torso lean influence (%)", "PovHeadPitch", 0f, 100f, 5f, 0, () => rc.PovHeadPitch);
                    CamKey("POV", "Body turn influence (%)", "PovHeadYaw", 0f, 100f, 5f, 0, () => rc.PovHeadYaw);
                    CamKey("POV", "Max look up / down (deg)", "PovMaxPitch", 5f, 90f, 1f, 0, () => rc.PovMaxPitch);
                    CamKey("POV", "Smoothing (%)", "PovSmooth", 0f, 95f, 5f, 0, () => rc.PovSmooth);
                    CamKey("POV", "Speed FOV boost (deg)", "PovBoost", 0f, 30f, 1f, 0, () => rc.PovBoost);
                    CamKey("POV", "Head shake (%)", "PovShake", 0f, 100f, 5f, 0, () => rc.PovShake);
                    CamKey("POV", "Eye forward offset (m)", "PovFwd", -0.3f, 0.6f, 0.01f, 2, () => rc.PovForward);
                    CamKey("POV", "Eye up offset (m)", "PovUp", -0.6f, 0.4f, 0.01f, 2, () => rc.PovUp);
                    RcToggle("Hide the rider's head and helmet", "pov_hide", () => rc.PovHideHead);
                    RcToggle("Fisheye", "pov_fisheye", () => rc.PovFisheye);
                    CamKey("POV", "Fisheye strength (%)", "FisheyeStrength", 0f, 100f, 5f, 0, () => rc.FisheyeStrength);
                    RcChoice("Head forward axis", "pov_axis", () => rc.PovAxis, "Auto", "Z", "-Z", "X", "-X", "Y", "-Y");
            });
        }

        Tab("Photo camera", () =>
        {
            menu.Info(GS(() => HankModPack.PhotoCam.Status()), false, null, 0f);
            EditButtons(menu, AC, GS, "Photo camera", null);
            menu.Button("Place a camera in front of the view", AC(() => { HankModPack.PhotoCam.PlaceNew(); }));
            menu.Accordion("Camera position and size", AC(() =>
            {
                HankModPack.CustomInstance? Cur() => HankModPack.PhotoCam.Current;
                void Up(HankModPack.CustomInstance c) { try { HankModPack.CustomObjectsStore.Update(c); } catch (Exception e) { LogOnce("campos", e); } }
                menu.Slider("Position X (m)", -3000f, 3000f, GF(() => Cur()?.Pos.X ?? 0f), SF(v => { if (Cur() is { } c) { c.Pos = new Vector3(v, c.Pos.Y, c.Pos.Z); Up(c); PhotoWrite("Photo/X", v); } }), 0.1f, 1);
                menu.Slider("Height Y (m)", -500f, 2000f, GF(() => Cur()?.Pos.Y ?? 0f), SF(v => { if (Cur() is { } c) { c.Pos = new Vector3(c.Pos.X, v, c.Pos.Z); Up(c); PhotoWrite("Photo/Y", v); } }), 0.1f, 1);
                menu.Slider("Position Z (m)", -3000f, 3000f, GF(() => Cur()?.Pos.Z ?? 0f), SF(v => { if (Cur() is { } c) { c.Pos = new Vector3(c.Pos.X, c.Pos.Y, v); Up(c); PhotoWrite("Photo/Z", v); } }), 0.1f, 1);
                menu.Slider("Tripod turn (deg)", -180f, 360f, GF(() => Cur()?.Yaw ?? 0f), SF(v => { if (Cur() is { } c) { c.Yaw = v; Up(c); PhotoWrite("Photo/Body", v); } }), 1f, 0);
                menu.Slider("Size", 0.2f, 6f, GF(() => Cur()?.Scale ?? 1f), SF(v => { if (Cur() is { } c) { c.Scale = v; Up(c); } }), 0.05f, 2);
                menu.Button("Remove this camera", AC(() => { if (Cur() is { } c) HankModPack.CustomObjectsStore.Remove(c); }));
            }), false);
            menu.Button("Film from the camera (on / off)", AC(() => { var was = HankModPack.PhotoCam.Viewing; HankModPack.PhotoCam.ToggleView(); if (HankModPack.PhotoCam.Current != null) { photoViewKey = was ? 0 : 1; PhotoWrite("Photo/View", was ? 0f : 1f); } }));
            menu.Button("Next camera", AC(() => { HankModPack.PhotoCam.Next(); PhotoWrite("Photo/Cam", HankModPack.PhotoCam.Index); }));
            menu.Button("Take a photo (key P)", AC(HankModPack.PhotoCam.Shoot));
            menu.mfh("The camera follows the rider", GB(() => HankModPack.PhotoCam.Current?.CamTrack ?? false), SB(v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = v; PhotoWrite("Photo/Track", v ? 1f : 0f); } }), false);
            menu.Slider("Camera turn left / right (deg)", -180f, 180f, GF(() => HankModPack.PhotoCam.Current?.HeadYaw ?? 0f), SF(v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadYaw = v; PhotoWrite("Photo/Track", 0f); PhotoWrite("Photo/Yaw", v); } }), 1f, 0);
            menu.Slider("Camera tilt up / down (deg)", -70f, 70f, GF(() => HankModPack.PhotoCam.Current?.HeadPitch ?? 0f), SF(v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadPitch = v; PhotoWrite("Photo/Track", 0f); PhotoWrite("Photo/Pitch", v); } }), 1f, 0);
            menu.Button("Centre the camera (straight ahead)", AC(() => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadYaw = 0; c.HeadPitch = 0; } }));
            menu.Slider("Follow speed", 0.5f, 12f, GF(() => HankModPack.PhotoCam.TrackSpeed), SF(v => { HankModPack.PhotoCam.TrackSpeed = v; HankModPack.PhotoCam.Save(); }), 0.5f, 1);
            menu.Slider("Turn speed with the stick / arrows (deg/s)", 10f, 180f, GF(() => HankModPack.PhotoCam.PanSpeed), SF(v => { HankModPack.PhotoCam.PanSpeed = v; HankModPack.PhotoCam.Save(); }), 5f, 0);
            menu.mfh("Flash when taking a photo", GB(() => HankModPack.PhotoCam.Flash), SB(v => { HankModPack.PhotoCam.Flash = v; HankModPack.PhotoCam.Save(); }), false);
            menu.Accordion("Viewfinder", AC(() =>
            {
                menu.mfh("Viewfinder on", GB(() => HankModPack.PhotoCam.Overlay), SB(v => { HankModPack.PhotoCam.Overlay = v; HankModPack.PhotoCam.Save(); }), false);
                menu.mfh("Corner brackets", GB(() => HankModPack.PhotoCam.Brackets), SB(v => { HankModPack.PhotoCam.Brackets = v; HankModPack.PhotoCam.Save(); }), false);
                menu.Button("Grid: Off / Thirds / Thirds + diagonals", AC(() => { HankModPack.PhotoCam.Grid = (HankModPack.PhotoCam.Grid + 1) % 3; HankModPack.PhotoCam.Save(); }));
                menu.mfh("Focus frame (centre)", GB(() => HankModPack.PhotoCam.Focus), SB(v => { HankModPack.PhotoCam.Focus = v; HankModPack.PhotoCam.Save(); }), false);
                menu.mfh("Centre cross", GB(() => HankModPack.PhotoCam.Cross), SB(v => { HankModPack.PhotoCam.Cross = v; HankModPack.PhotoCam.Save(); }), false);
                menu.Slider("Viewfinder opacity (%)", 20f, 100f, GF(() => HankModPack.PhotoCam.Opacity), SF(v => { HankModPack.PhotoCam.Opacity = v; HankModPack.PhotoCam.Save(); }), 5f, 0);
            }), false);
            menu.Accordion("Camera light", AC(() =>
            {
                HankModPack.CustomInstance? Cur() => HankModPack.PhotoCam.Current;
                void Up(HankModPack.CustomInstance c) { try { HankModPack.CustomObjectsStore.Update(c); } catch (Exception e) { LogOnce("camlight", e); } }
                void LS(string title, float min, float max, float step, int dec, Func<HankModPack.CustomInstance, float> get, Action<HankModPack.CustomInstance, float> set)
                    => menu.Slider(title, min, max, GF(() => Cur() is { } c ? get(c) : 0f), SF(v => { if (Cur() is { } c) { set(c, v); Up(c); } }), step, dec);
                menu.mfh("Light on the camera", GB(() => Cur()?.HasLight ?? false), SB(v => { if (Cur() is { } c) { c.HasLight = v; Up(c); } }), false);
                menu.mfh("Light switched on", GB(() => Cur()?.LightOn ?? false), SB(v => { if (Cur() is { } c) { c.LightOn = v; Up(c); } }), false);
                LS("Intensity", 0f, 500f, 0.5f, 1, c => c.I, (c, v) => c.I = v);
                LS("Range (m)", 5f, 3000f, 5f, 0, c => c.R, (c, v) => c.R = v);
                LS("Beam width (deg)", 3f, 170f, 1f, 0, c => c.B, (c, v) => c.B = v);
                LS("Edge softness", 0f, 1f, 0.02f, 2, c => c.S, (c, v) => c.S = v);
                LS("Red", 0f, 1f, 0.02f, 2, c => c.Cr, (c, v) => c.Cr = v);
                LS("Green", 0f, 1f, 0.02f, 2, c => c.Cg, (c, v) => c.Cg = v);
                LS("Blue", 0f, 1f, 0.02f, 2, c => c.Cb, (c, v) => c.Cb = v);
                LS("Light forward of the camera (m)", -2f, 2f, 0.05f, 2, c => c.Lz, (c, v) => c.Lz = v);
                LS("Light height on the camera (m)", -2f, 2f, 0.05f, 2, c => c.Ly, (c, v) => c.Ly = v);
            }), false);
            menu.Accordion("Information shown", AC(() =>
            {
                menu.mfh("Information bar", GB(() => HankModPack.PhotoCam.Info), SB(v => { HankModPack.PhotoCam.Info = v; HankModPack.PhotoCam.Save(); }), false);
                menu.Button("Display: Photo / Video (REC and time code)", AC(() => { HankModPack.PhotoCam.Video = !HankModPack.PhotoCam.Video; HankModPack.PhotoCam.Save(); }));
                menu.mfh("Shutter, aperture, ISO, focal length", GB(() => HankModPack.PhotoCam.Exposure), SB(v => { HankModPack.PhotoCam.Exposure = v; HankModPack.PhotoCam.Save(); }), false);
                menu.Button("Next shutter speed", AC(() => { HankModPack.PhotoCam.ShutterI = (HankModPack.PhotoCam.ShutterI + 1) % HankModPack.PhotoCam.Shutters.Length; HankModPack.PhotoCam.Save(); }));
                menu.Button("Next aperture", AC(() => { HankModPack.PhotoCam.ApertureI = (HankModPack.PhotoCam.ApertureI + 1) % HankModPack.PhotoCam.Apertures.Length; HankModPack.PhotoCam.Save(); }));
                menu.Button("Next ISO", AC(() => { HankModPack.PhotoCam.IsoI = (HankModPack.PhotoCam.IsoI + 1) % HankModPack.PhotoCam.Isos.Length; HankModPack.PhotoCam.Save(); }));
                menu.Slider("Focal length shown (mm)", 14f, 200f, GF(() => HankModPack.PhotoCam.Focal), SF(v => { HankModPack.PhotoCam.Focal = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Focal", v); }), 1f, 0);
                menu.mfh("Battery", GB(() => HankModPack.PhotoCam.Battery), SB(v => { HankModPack.PhotoCam.Battery = v; HankModPack.PhotoCam.Save(); }), false);
                menu.mfh("Date stamp", GB(() => HankModPack.PhotoCam.DateStamp), SB(v => { HankModPack.PhotoCam.DateStamp = v; HankModPack.PhotoCam.Save(); }), false);
            }), false);
        });

        if (fx.Count == 0) { try { DiscoverFx(); } catch (Exception e) { LogOnce("fxscan2", e); } }
        if (fx.Count == 0)
        {
            menu.Info(GS(() => "Image effects appear once the Camera Effects menu has been opened."), false, null, 0f);
        }
        else
        {
            foreach (var title in new[] { "Lens & Focus", "Exposure & Tone", "Color", "Blur", "Stylize" })
            {
                var members = fx.Where(p => GroupOfFx(p.Label) == title).ToList();
                if (members.Count == 0) continue;
                Tab(title, () =>
                {
                    EditButtons(menu, AC, GS, title, members);
                    foreach (var p in members)
                    {
                        var q = p;
                        if (q.IsInt && q.Options is { Length: > 0 })
                        {
                            menu.Accordion(q.Label.Split('/').Last(), AC(() =>
                            {
                                menu.Info(GS(() => { var i = (int)Math.Round(Selected() is { } k && k.D.Fx.TryGetValue(q.Label, out var v) ? v : FxRead(q)); return $"Now: {(i >= 0 && i < q.Options.Length ? q.Options[i] : i.ToString())}"; }), false, null, 0f);
                                for (var oi = 0; oi < q.Options.Length; oi++)
                                {
                                    var idx = oi;
                                    menu.Button(q.Options[oi], AC(() => { var k = SelOrCreate(); k.D.Fx[q.Label] = idx; dirty = true; fxPreviewUntil = Unity.Time + 1.5f; try { FxWrite(q, idx); PushFx(true); } catch { } SyncKeyframes(); }));
                                }
                            }), false);
                            continue;
                        }
                        var step = Math.Max((q.Max - q.Min) / 200f, 0.0001f);
                        menu.Slider(q.Label, q.Min, q.Max,
                            GF(() => Selected() is { } k && k.D.Fx.TryGetValue(q.Label, out var v) ? v : FxRead(q)),
                            SF(v => { var k = SelOrCreate(); k.D.Fx[q.Label] = v; dirty = true; fxPreviewUntil = Unity.Time + 1.5f; try { FxWrite(q, v); PushFx(); } catch { } SyncKeyframes(); }),
                            step, 0);
                    }
                });
            }
        }
        if (fx.Count > 0)
            Tab("Fisheye", () =>
            {
                menu.Info(GS(() => $"Lens, picture format and black contour in one place. Each change is a keyframe like in the other tabs. Screen {ScreenAspect():0.00}:1."), false, null, 0f);
                menu.Button("Format 4:3", AC(() => FisheyeFormat(4f / 3f, "4:3")));
                menu.Button("Format 16:9", AC(() => FisheyeFormat(16f / 9f, "16:9")));
                menu.Button("Format 21:9", AC(() => FisheyeFormat(21f / 9f, "21:9")));
                menu.Button("Format: no bars (full screen)", AC(() => FisheyeFormat(ScreenAspect(), "full screen")));
                void FSlider(string label, string title)
                {
                    if (FxBy(label) is not { } q || q.IsInt) return;
                    menu.Slider(title, q.Min, q.Max, GF(() => Selected() is { } k && k.D.Fx.TryGetValue(q.Label, out var v) ? v : FxRead(q)), SF(v => FxSetKey(q, v)), Math.Max((q.Max - q.Min) / 200f, 0.0001f), 0);
                }
                void FSwitch(string label, string title)
                {
                    if (FxBy(label) is not { IsInt: true } q) return;
                    menu.mfh(title, GB(() => (int)Math.Round(Selected() is { } k && k.D.Fx.TryGetValue(q.Label, out var v) ? v : FxRead(q)) != 0), SB(on => FxSetKey(q, on ? 1f : 0f)), false);
                }
                menu.Accordion("Lens (the game's lens effect)", AC(() =>
                {
                    FSlider("Lens & Focus/Distortion", "Fisheye strength (- pinch, + bulge)");
                    FSlider("Lens & Focus/Distortion Scale", "Zoom to hide the edges (distortion scale)");
                }), false);
                menu.Accordion("Picture format (black bars)", AC(() =>
                {
                    menu.mfh("Also on the game's own effects (for the export; switch off if the exported video has them twice)", GB(() => HankModPack.PhotoCam.MirrorGame), SB(v => { HankModPack.PhotoCam.MirrorGame = v; HankModPack.PhotoCam.Save(); }), false);
                    menu.mfh("Preview overlay of the mod (switch off if you see the effects twice)", GB(() => HankModPack.PhotoCam.PreviewOverlay), SB(v => { HankModPack.PhotoCam.PreviewOverlay = v; HankModPack.PhotoCam.Save(); }), false);
                    menu.Slider("Side bars (each side, % of the width)", 0f, 50f, GF(() => HankModPack.PhotoCam.SideBars * 100f), SF(v => { HankModPack.PhotoCam.SideBars = v / 100f; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Side Bars", v / 100f); }), 0.5f, 1);
                    menu.Slider("Top and bottom bars (each, % of the height)", 0f, 50f, GF(() => HankModPack.PhotoCam.TopBars * 100f), SF(v => { HankModPack.PhotoCam.TopBars = v / 100f; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Top Bars", v / 100f); }), 0.5f, 1);
                }), false);
                menu.Accordion("Rounded vignette (rounded frame)", AC(() =>
                {
                    menu.Slider("Corner roundness (%)", 0f, 100f, GF(() => HankModPack.PhotoCam.Round), SF(v => { HankModPack.PhotoCam.Round = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Round", v); }), 1f, 0);
                    menu.Slider("Frame size: how far in it starts (% of the height)", 0f, 40f, GF(() => HankModPack.PhotoCam.Inset), SF(v => { HankModPack.PhotoCam.Inset = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Inset", v); }), 0.5f, 1);
                    menu.Slider("Soft edge (%)", 0f, 100f, GF(() => HankModPack.PhotoCam.Soft), SF(v => { HankModPack.PhotoCam.Soft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Soft", v); }), 1f, 0);
                    menu.Button("Rounded vignette off", AC(() => { HankModPack.PhotoCam.Round = 0; HankModPack.PhotoCam.Inset = 0; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Round", 0f); PhotoWrite("Photo/Inset", 0f); }));
                }), false);
                menu.Accordion("Vignette (dark corners)", AC(() =>
                {
                    menu.Slider("Darkness (%)", 0f, 100f, GF(() => HankModPack.PhotoCam.Vig), SF(v => { HankModPack.PhotoCam.Vig = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Vig", v); }), 1f, 0);
                    menu.Slider("Where it starts (% from the centre)", 0f, 100f, GF(() => HankModPack.PhotoCam.VigSize), SF(v => { HankModPack.PhotoCam.VigSize = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/VigSize", v); }), 1f, 0);
                    menu.Slider("Softness (%)", 0f, 100f, GF(() => HankModPack.PhotoCam.VigSoft), SF(v => { HankModPack.PhotoCam.VigSoft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/VigSoft", v); }), 1f, 0);
                }), false);
                menu.Accordion("Round contour (circle)", AC(() =>
                {
                    menu.Slider("Circle size (% of the height, 0 = off)", 0f, 160f, GF(() => HankModPack.PhotoCam.Circle), SF(v => { HankModPack.PhotoCam.Circle = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Circle", v); }), 1f, 0);
                    menu.Slider("Soft edge (%)", 0f, 100f, GF(() => HankModPack.PhotoCam.CircleSoft), SF(v => { HankModPack.PhotoCam.CircleSoft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/CircleSoft", v); }), 1f, 0);
                }), false);
            });
        if (FindMod("alpinevision") != null)
            menu.Accordion("Alpine Vision (live)", AC(() => AlpineRows(menu, AC, GF, SF, GB, SB, GS)), false);
        // Save / Load / Delete keyframes: the last rows of the panel.
        SaveLoadRows(menu, AC, GS, SS);
        injectedCount++;
        try { menu.Apply(); } catch (Exception e) { LogOnce("apply", e); }
        try { menu.Refresh(); } catch (Exception e) { LogOnce("refresh", e); }
        Log($"TLFX: organised '{where}'");
    }

    // ================= the FX timeline under the game's timeline =================

    bool spriteLogged;
    readonly List<nint> strip = new();
    nint stripParent, stripSource, stripHead;
    string stripSig = "";
    bool stripBroken;

    // The small "FX" mention at the start of the FX timeline, in the colour of the chosen HUD theme, outlined.
    OwnedGameObject? fxLabelGo;
    static string FxLabelColorKey() => HankModPack.HankHudMod.Instance?.CurrentLook?.Accent ?? "";
    void DropFxLabel() { try { fxLabelGo?.Dispose(); } catch { } fxLabelGo = null; }
    /// <summary>On the FX timeline: the pad focus, the mouse over it, or its effects window open.</summary>
    bool FxFocused() { try { return padFocus || fxOpen || StripHover(); } catch { return false; } }

    unsafe void MakeFxLabel(nint parent, float y, float stripPx, bool focused = false)
    {
        var font = HankModPack.HankFonts.Get(); if (font == 0) return;
        var hex = HankModPack.HankHudMod.Instance?.CurrentLook?.Accent;
        var col = HankModPack.HudThemes.Hex(string.IsNullOrEmpty(hex) ? "#FFD23F" : hex);
        if (focused) col = new Color(1f, 1f, 1f, 1f);   // on the timeline: the FX logo turns white (with the theme colour outline below)
        var lum = 0.299f * col.R + 0.587f * col.G + 0.114f * col.B;
        var outline = focused ? new RickBackflip.Color32((byte)(Math.Clamp(HankModPack.HudThemes.Hex(string.IsNullOrEmpty(hex) ? "#FFD23F" : hex).R, 0f, 1f) * 255), (byte)(Math.Clamp(HankModPack.HudThemes.Hex(string.IsNullOrEmpty(hex) ? "#FFD23F" : hex).G, 0f, 1f) * 255), (byte)(Math.Clamp(HankModPack.HudThemes.Hex(string.IsNullOrEmpty(hex) ? "#FFD23F" : hex).B, 0f, 1f) * 255), 255)
            : lum > 0.5f ? new RickBackflip.Color32(10, 10, 24, 255) : new RickBackflip.Color32(240, 240, 250, 255);   // dark outline on a light colour, light outline on a dark one
        DropFxLabel();
        fxLabelGo = OwnedGameObject.Create("Hank.FxLabel");
        var tmp = fxLabelGo.AddComponent("TMPro.TextMeshProUGUI");
        Unity.Call(tmp, "set_font", font);
        UnityProperties.Set(tmp, "set_raycastTarget", false);
        UnityProperties.Set(tmp, "set_richText", true);
        UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field("Center").Get<int>(0));
        UnityProperties.Set(tmp, "set_fontSize", stripPx * 0.8f / gScale);
        UnityProperties.Set(tmp, "set_color", col);
        UnityProperties.Set(tmp, "set_outlineWidth", 0.32f); UnityProperties.Set(tmp, "set_outlineColor", outline);
        Unity.Call(tmp, "set_text", Il2Cpp.String("<b>FX</b>"));
        var tr = fxLabelGo.Transform; var no = (byte)0;
        Unity.Call(tr, "SetParent", parent, (nint)(&no));
        var half = new Vector2(0.5f, 0.5f); var wpx = stripPx * 1.7f; var size = new Vector2(wpx / gScale, stripPx / gScale);
        Unity.Call(tr, "set_anchorMin", (nint)(&half)); Unity.Call(tr, "set_anchorMax", (nint)(&half)); Unity.Call(tr, "set_pivot", (nint)(&half));
        Unity.Call(tr, "set_sizeDelta", (nint)(&size));
        var one = new Vector3(1, 1, 1); Unity.Call(tr, "set_localScale", (nint)(&one));
        // Next to the start of the timeline: on its left when there is room on screen, otherwise just inside it.
        var room = ToScreen(XAt(0), y).X > wpx + 6f;   // next to the start of the track: on its left when there is room
        var x = room ? XAt(0) - wpx / 2f - 4f : XAt(0) + wpx / 2f + 6f;
        var p = new Vector3(x, y, gZ); Unity.Call(tr, "set_position", (nint)(&p));
    }

    void ClearStrip()
    {
        DropFxLabel();
        foreach (var m in strip) { try { if (!Unity.IsNull(m)) Unity.Destroy(Unity.Call(m, "get_gameObject")); } catch { } }
        strip.Clear(); stripSig = ""; stripParent = 0; stripHead = 0;
        RestoreBar();
    }

    // The game's bar is lifted a few pixels so the effect keyframe icons fit between it and the play buttons; put back when the strip goes away.
    nint barShifted; Vector3 barOrigLocal;
    unsafe void LiftBar(nint barTr)
    {
        if (barShifted == barTr || barTr == 0) return;
        RestoreBar();
        try
        {
            barOrigLocal = Unity.Call<Vector3>(barTr, "get_localPosition");
            var up = barOrigLocal; up.Y += gHeightPx * 0.55f / Math.Max(gScale, 0.0001f);
            Unity.Call(barTr, "set_localPosition", (nint)(&up));
            barShifted = barTr;
        }
        catch { barShifted = 0; }
    }
    unsafe void RestoreBar()
    {
        if (barShifted == 0) return;
        try { if (!Unity.IsNull(barShifted)) { var o = barOrigLocal; Unity.Call(barShifted, "set_localPosition", (nint)(&o)); } } catch { }
        barShifted = 0;
    }

    nint MakeMarker(nint parent, Vector3 world, Color color, float height, float width, bool rect = false)
    {
        var clone = Unity.Instantiate(stripSource);
        if (clone == 0) return 0;
        if (Unity.GetComponent(clone, Jibbers.Interop.Game.TrimHandle.Class.Class) != 0)
        {
            Unity.Destroy(Unity.Call(clone, "get_gameObject"));
            stripBroken = true;
            Log("TLFX: the handle's circle shares its object with the trim handle: FX timeline disabled");
            return 0;
        }
        if (rect)   // no sprite: a plain rectangle (the bar and the playhead); keyframe icons keep the handle's round sprite
        {
            try { Unity.Call(clone, "set_sprite", (nint)0); }
            catch (Exception e) { LogOnce("sprite", e); }
        }
        var tr = Unity.Transform(clone);
        var no = (byte)0;
        Unity.Call(tr, "SetParent", parent, (nint)(&no));
        var half = new Vector2(0.5f, 0.5f);
        var size = new Vector2(width, height);
        Unity.Call(tr, "set_anchorMin", (nint)(&half));
        Unity.Call(tr, "set_anchorMax", (nint)(&half));
        Unity.Call(tr, "set_pivot", (nint)(&half));
        Unity.Call(tr, "set_sizeDelta", (nint)(&size));
        var one = new Vector3(1, 1, 1);
        Unity.Call(tr, "set_localScale", (nint)(&one));
        var w = world;
        Unity.Call(tr, "set_position", (nint)(&w));
        var c = color;
        Unity.Call(clone, "set_color", (nint)(&c));
        var off = (byte)0;
        Unity.Call(clone, "set_raycastTarget", (nint)(&off));
        strip.Add(clone);
        return clone;
    }

    // The game's bar geometry in screen units (world space of its canvas).
    float gCenterX, gCenterY, gWidthPx, gHeightPx, gScale, gZ;

    bool ReadBar(nint bar)
    {
        var tr = Unity.Transform(bar);
        var pos = Unity.Call<Vector3>(tr, "get_position");
        var sc = Unity.Call<Vector3>(tr, "get_lossyScale").X;
        var rect = Unity.Call<Rect>(tr, "get_rect");
        var piv = Unity.Call<Vector2>(tr, "get_pivot");
        if (rect.Width <= 1 || sc <= 0) return false;
        gScale = sc; gWidthPx = rect.Width * sc; gHeightPx = rect.Height * sc; gZ = pos.Z;
        gCenterX = pos.X + (0.5f - piv.X) * gWidthPx;
        gCenterY = pos.Y + (0.5f - piv.Y) * gHeightPx;
        return true;
    }

    // Resolution reference: the game's bar scales with the UI, so its width stands in for the screen size (1080 px wide bar ~ 1080p).
    float screenH => Math.Max(gWidthPx, 300f);

    // All sizes below are in pixels, derived from the screen height so they follow the resolution.
    float StripHeightPx => Math.Max(gHeightPx * 0.75f, 14f);
    // Under the game's bar, but never lower than the bottom edge of the screen (y = 0): the strip sits at the very bottom when the bar is close to it.
    // Below the game's text row (Cam: ... / time / Speed), which sits about 2.1 bar heights under the bar's centre and is about 1.1 bar heights tall.
    // Above the game's whole window (above the Exit Replay row), so the game's own keyframes stay visible; the bulbs hang above the round icons.
    float StripCenterY() => gCenterY + gHeightPx * 3.9f + StripHeightPx * 1.1f + screenH * (float)StripY / 100f;
    float XAt(float f) => gCenterX - gWidthPx / 2 + f * gWidthPx;

    // One colour per option tab. A keyframe shows one dot per tab that has options keyed on it.
    static readonly (string Tab, Color C)[] TabColors =
    {
        ("Weather", new Color(1f, 0.65f, 0.1f, 1f)),
        ("Camera Shake", new Color(1f, 0.3f, 0.3f, 1f)),
        ("Lens & Focus", new Color(0.3f, 0.6f, 1f, 1f)),
        ("Exposure & Tone", new Color(1f, 0.92f, 0.3f, 1f)),
        ("Color", new Color(0.9f, 0.4f, 0.95f, 1f)),
        ("Stylize", new Color(0.35f, 0.9f, 0.5f, 1f)),
        ("Blur", new Color(0.3f, 0.9f, 0.95f, 1f)),
        ("Follow cam", new Color(1f, 1f, 1f, 1f)),
        ("POV", new Color(0.75f, 0.55f, 1f, 1f)),
        ("Lights", new Color(1f, 0.85f, 0.55f, 1f)),
        ("Keyframes settings", new Color(0.7f, 0.7f, 0.7f, 1f)),
        ("Input Visualizer", new Color(0.8f, 0.8f, 0.8f, 1f)),
        // the position in this list is the bit of the tab in TabMask: new tabs go at the end
        ("Fisheye", new Color(0.2f, 0.85f, 0.8f, 1f)),
        ("Photo camera", new Color(0.95f, 0.95f, 0.95f, 1f)),
    };

    static int TabMask(KfData d)
    {
        var m = 0;
        if (d.Tod) m |= 1;
        if (d.ShakeOn) m |= 2;
        foreach (var label in d.Fx.Keys)
        {
            var group = GroupOfFx(label);
            if (label is "Photo/Side Bars" or "Photo/Top Bars" or "Photo/Round" or "Photo/Inset" or "Photo/Soft" or "Photo/Vig" or "Photo/VigSize" or "Photo/VigSoft" or "Photo/Circle" or "Photo/CircleSoft" or "Lens & Focus/Distortion" or "Lens & Focus/Distortion Scale") m |= 4096;   // the Fisheye tab
            switch (group)
            {
                case "Weather": m |= 1; break;
                case "Lens & Focus": m |= 4; break;
                case "Exposure & Tone": m |= 8; break;
                case "Color": m |= 16; break;
                case "Blur": m |= 64; break;
                case "Follow cam": m |= 128; break;
                case "POV": m |= 256; break;
                case "Lights": case "Drone view": m |= 512; break;   // the drone view belongs to the drone's keyframes (Lights), not to Stylize
                case "Input Visualizer": m |= 2048; break;
                case "Photo camera": m |= 8192; break;
                default: m |= 32; break;
            }
        }
        return m;
    }

    /// <summary>Turns a circle image into slice i of n of a pie (radial fill from the top, clockwise).</summary>
    void MakePie(nint img, int n, int i)
    {
        try
        {
            var type = 3;       // Image.Type.Filled
            var method = 4;     // Image.FillMethod.Radial360
            var origin = 2;     // Radial360 origin: Top
            var clockwise = (byte)1;
            var amount = 1f / n;
            Unity.Call(img, "set_type", (nint)(&type));
            Unity.Call(img, "set_fillMethod", (nint)(&method));
            Unity.Call(img, "set_fillOrigin", (nint)(&origin));
            Unity.Call(img, "set_fillClockwise", (nint)(&clockwise));
            Unity.Call(img, "set_fillAmount", (nint)(&amount));
            var rot = new Vector3(0, 0, -i * 360f / n);
            Unity.Call(Unity.Transform(img), "set_localEulerAngles", (nint)(&rot));
        }
        catch (Exception e) { LogOnce("pie", e); }
    }

    // Bulb colours of the FX timeline: one per light, shown under the round keyframe icon.
    static readonly (string Name, Color C)[] BulbColors =
    {
        ("Cam Lamp", new Color(1f, 0.93f, 0.25f, 1f)),
        ("Head Lamp", new Color(0.3f, 0.85f, 1f, 1f)),
        ("Map Lights", new Color(1f, 0.55f, 0.1f, 1f)),
        ("Free Light", new Color(0.55f, 1f, 0.45f, 1f)),
    };
    /// <summary>The bulbs of a keyframe: one per light that has values in it (a Free Light gets one bulb each).</summary>
    static List<Color> BulbsOf(KfData d)
    {
        var res = new List<Color>(); var free = new HashSet<string>(); var seen = new HashSet<string>();
        foreach (var l in d.Fx.Keys)
        {
            if (l.StartsWith("Free/")) { var pr = l.Split('/'); if (pr.Length > 1 && free.Add(pr[1])) res.Add(BulbColors[3].C); continue; }
            string? name = l.StartsWith("Lamp/") ? "Cam Lamp" : l.StartsWith("Env/") ? LampNames.FirstOrDefault(n => l.StartsWith("Env/" + n)) : null;
            if (name != null && seen.Add(name)) res.Add(BulbColors.First(b => b.Name == name).C);
        }
        return res;
    }

    // ---------------------------------------------------------------- Effects of a keyframe: one picture each (stacked above the FX timeline)
    sealed record Eff(string Id, string Tab, string Sub, string Kind, Color C, Func<string, bool> Owns, bool Time = false, bool Shake = false);

    /// <summary>"kind;r;g;b" of the little picture before a tab (or sub tab) name in the effects window; "" = none.</summary>
    static string LogoFor(string name, string tab = "")
    {
        string F(string k, Color c) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0};{1:0.###};{2:0.###};{3:0.###}", k, c.R, c.G, c.B);
        if (tab == "Weather")
            return name switch
            {
                "Time" => F("clock", new Color(0.85f, 0.85f, 0.85f, 1f)), "Sun" => F("sun", new Color(1f, 0.75f, 0.2f, 1f)), "Moon" => F("moon", new Color(0.7f, 0.65f, 1f, 1f)),
                "Clouds" => F("cloud", new Color(0.7f, 0.85f, 1f, 1f)), "Snowfall" => F("snow", new Color(0.45f, 0.75f, 1f, 1f)), "Fog" => F("fog", new Color(0.78f, 0.78f, 0.75f, 1f)),
                "Powder" => F("powder", new Color(0.4f, 0.9f, 0.75f, 1f)), _ => "",
            };
        if (tab == "Lights")
        {
            if (name == "Drone Light") return F("drone", BulbColors[3].C);
            var bc = BulbColors.FirstOrDefault(b => b.Name == name);
            return bc.Name == null ? "" : F("bulb", bc.C);
        }
        var tc = TabColors.FirstOrDefault(t => t.Tab == name);
        return name switch
        {
            "Weather" => F("weather", TabCol("Weather")), "Camera Shake" => F("ripple", TabCol("Camera Shake")), "Follow cam" => F("camera", new Color(1f, 0.55f, 0.75f, 1f)),
            "POV" => F("eye", TabCol("POV")), "Lights" => F("bulb", BulbColors[0].C), "Drone" => F("drone", new Color(0.6f, 0.8f, 1f, 1f)), "Input Visualizer" => F("pad", new Color(0.8f, 0.8f, 0.8f, 1f)), "Photo camera" => F("camera", TabCol("Photo camera")),
            _ => tc.Tab == null ? "" : F("dot", tc.C),
        };
    }

    static Color TabCol(string tab) => TabColors.First(t => t.Tab == tab).C;

    /// <summary>The effects a keyframe holds, in the order of the effects window (Weather first, then the other tabs, Lights last).</summary>
    static List<Eff> EffectsOf(KfData d)
    {
        var r = new List<Eff>();
        var subs = new (string Name, string Kind, Color C)[]
        {
            ("Sun", "sun", new Color(1f, 0.75f, 0.2f, 1f)), ("Moon", "moon", new Color(0.7f, 0.65f, 1f, 1f)), ("Clouds", "cloud", new Color(0.7f, 0.85f, 1f, 1f)),
            ("Snowfall", "snow", new Color(0.45f, 0.75f, 1f, 1f)), ("Fog", "fog", new Color(0.78f, 0.78f, 0.75f, 1f)), ("Powder", "powder", new Color(0.4f, 0.9f, 0.75f, 1f)),
        };
        bool SubOwns(string name, string l) => GroupOfFx(l) == "Weather" && (l.StartsWith(name + "/") || l.StartsWith("Env/" + name) || l.StartsWith(name + " "));
        if (d.Fx.Keys.Any(l => GroupOfFx(l) == "Weather" && !subs.Any(x => SubOwns(x.Name, l))))
            r.Add(new("Weather:other", "Weather", "", "weather", TabCol("Weather"), l => GroupOfFx(l) == "Weather" && !subs.Any(x => SubOwns(x.Name, l))));
        if (d.Tod) r.Add(new("Weather:Time", "Weather", "Time", "clock", new Color(0.85f, 0.85f, 0.85f, 1f), _ => false, Time: true));
        foreach (var sb in subs)
        {
            var name = sb.Name;
            if (d.Fx.Keys.Any(l => SubOwns(name, l))) r.Add(new("Weather:" + name, "Weather", name, sb.Kind, sb.C, l => SubOwns(name, l)));
        }
        if (d.ShakeOn) r.Add(new("Camera Shake", "Camera Shake", "", "ripple", TabCol("Camera Shake"), _ => false, Shake: true));
        foreach (var tab in new[] { "Lens & Focus", "Exposure & Tone", "Color", "Stylize", "Blur" })
        {
            var t = tab;
            if (d.Fx.Keys.Any(l => GroupOfFx(l) == t)) r.Add(new(t, t, "", "dot", TabCol(t), l => GroupOfFx(l) == t));
        }
        if (d.Fx.Keys.Any(l => GroupOfFx(l) == "Follow cam")) r.Add(new("Follow cam", "Follow cam", "", "camera", new Color(1f, 0.55f, 0.75f, 1f), l => GroupOfFx(l) == "Follow cam"));
        if (d.Fx.Keys.Any(l => GroupOfFx(l) == "Input Visualizer")) r.Add(new("Input Visualizer", "Input Visualizer", "", "pad", new Color(0.85f, 0.9f, 1f, 1f), l => GroupOfFx(l) == "Input Visualizer"));
        if (d.Fx.Keys.Any(l => GroupOfFx(l) == "Photo camera")) r.Add(new("Photo camera", "Photo camera", "", "camera", TabCol("Photo camera"), l => GroupOfFx(l) == "Photo camera"));
        if (d.Fx.TryGetValue("Cam/DroneOn", out var droneOn) && droneOn > 0.5f) r.Add(new("Drone view", "Lights", "Drone Light", "drone", BulbColors[3].C, l => l == "Cam/DroneOn"));
        if (d.Fx.Keys.Any(l => GroupOfFx(l) == "POV")) r.Add(new("POV", "POV", "", "eye", TabCol("POV"), l => GroupOfFx(l) == "POV"));
        foreach (var bc in BulbColors.Where(b => b.Name != "Free Light"))
        {
            var nm = bc.Name;
            bool Own(string l) => nm == "Cam Lamp" ? l.StartsWith("Lamp/") || l.StartsWith("Env/Cam Lamp") : l.StartsWith("Env/" + nm);
            if (d.Fx.Keys.Any(Own)) r.Add(new("Lights:" + nm, "Lights", nm, "bulb", bc.C, Own));
        }
        foreach (var fl in d.Fx.Keys.Where(l => l.StartsWith("Free/")).Select(l => l.Split('/')).Where(pr => pr.Length > 1).Select(pr => pr[1]).Distinct().ToList())
        {
            var nm = fl;
            r.Add(new("Lights:Free/" + nm, "Lights", "Free/" + nm, (d.Fx.TryGetValue("Free/" + nm + "/Fw", out var fwv) && fwv > 0.5f) || (d.Fx.TryGetValue("Free/" + nm + "/Sd", out var sdv) && sdv > 0.5f) || (d.Fx.TryGetValue("Free/" + nm + "/Dk", out var dkv) && dkv > 0.5f) || (d.Fx.TryGetValue("Free/" + nm + "/Vw", out var vwv) && vwv > 0.5f) ? "drone" : "bulb", BulbColors[3].C, l => l.StartsWith("Free/" + nm + "/")));
        }
        return r;
    }

    /// <summary>Takes one effect of a keyframe to another frame (joining the keyframe that is already there, or making one).</summary>
    void MoveEffect(FxKey src, Eff e, int frame)
    {
        var max = Math.Max(TotalFrames() - 1, 0);
        frame = Math.Clamp(frame, 0, max);
        if (frame == src.Frame) return;
        var dst = keys.FirstOrDefault(o => !ReferenceEquals(o, src) && o.Frame == frame);
        if (dst == null) { dst = new FxKey { Frame = frame }; keys.Add(dst); }
        if (e.Time) { dst.D.Tod = true; dst.D.TodVal = src.D.TodVal; src.D.Tod = false; }
        if (e.Shake) { dst.D.ShakeOn = true; dst.D.Shake = src.D.Shake; dst.D.Hz = src.D.Hz; dst.D.RotPct = src.D.RotPct; dst.D.PosPct = src.D.PosPct; dst.D.RollPct = src.D.RollPct; dst.D.Smoothness = src.D.Smoothness; src.D.ShakeOn = false; src.D.Shake = 0; }
        foreach (var l in src.D.Fx.Keys.Where(e.Owns).ToList()) { dst.D.Fx[l] = src.D.Fx[l]; src.D.Fx.Remove(l); }
        if (TabMask(src.D) == 0) keys.Remove(src);
        dirty = true; previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        SyncKeyframes();
        SeekFrame(frame);
        if (moveLogs++ < 10) Log($"TLFX: effect '{e.Id}' moved to frame {frame}");
    }

    /// <summary>Removes one effect from a keyframe (the keyframe goes when it holds nothing else).</summary>
    void ClearEffect(FxKey k, Eff e)
    {
        if (e.Time) k.D.Tod = false;
        if (e.Shake) { k.D.ShakeOn = false; k.D.Shake = 0; }
        foreach (var l in k.D.Fx.Keys.Where(e.Owns).ToList()) k.D.Fx.Remove(l);
        if (TabMask(k.D) == 0) keys.Remove(k);
        dirty = true; previewTod = -1; previewShake = null; fxPreviewUntil = 0;
        SyncKeyframes();
        Log($"TLFX: effect '{e.Id}' removed from frame {k.Frame}");
    }

    readonly Dictionary<string, nint> iconSprites = new();
    unsafe nint IconSprite(string kind, Color c)
    {
        var key = kind + ((int)(c.R * 255) << 16 | (int)(c.G * 255) << 8 | (int)(c.B * 255));
        if (iconSprites.TryGetValue(key, out var sp) && sp != 0 && !Unity.IsNull(sp)) return sp;
        const int N = 64;
        var tex = global::HankModPack.HudArt.MakeTexture(FxIcons.Raster(kind, c.R, c.G, c.B, N), N, N);
        var sprite = Jibbers.Interop.UnityEngine.Sprite.Create(new Jibbers.Interop.UnityEngine.Texture2D(tex), new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        iconSprites[key] = sprite.Ptr;
        return sprite.Ptr;
    }
    unsafe void MakeIcon(nint parent, Vector3 world, string kind, Color color, float sizePx)
    {
        if (kind == "bulb") { MakeBulb(parent, world, color, sizePx * 1.1f); return; }
        var img = MakeMarker(parent, world, new Color(1f, 1f, 1f, 1f), sizePx / gScale, sizePx / gScale);
        if (img == 0) return;
        try { var sp = IconSprite(kind, color); if (sp != 0) Unity.Call(img, "set_sprite", sp); }
        catch (Exception e) { LogOnce("iconsprite", e); }
    }

    // ---- Bulb icon: the user's bulb picture (Hud/bulb.bin: 96x96, RGBA + fill coverage + shade), recoloured for each light.
    readonly Dictionary<int, nint> bulbSprites = new();
    static byte[]? bulbData;
    unsafe nint BulbSprite(Color c)
    {
        var key = (int)(c.R * 255) << 16 | (int)(c.G * 255) << 8 | (int)(c.B * 255);
        if (bulbSprites.TryGetValue(key, out var sp) && sp != 0 && !Unity.IsNull(sp)) return sp;
        const int N = 96;
        if (bulbData == null)
        {
            using var st = typeof(TimelineFxMod).Assembly.GetManifestResourceStream("HankModPack.bulb.bin");
            if (st == null) return 0;
            using var ms = new MemoryStream(); st.CopyTo(ms); bulbData = ms.ToArray();
        }
        var rgba = new byte[N * N * 4];
        for (var py = 0; py < N; py++)
            for (var px = 0; px < N; px++)
            {
                var si = (py * N + px) * 6; var di = ((N - 1 - py) * N + px) * 4;   // Unity textures start at the bottom row
                var f = bulbData[si + 4] / 255f; var shade = bulbData[si + 5] / 255f * 1.25f;
                var r = bulbData[si] / 255f; var g = bulbData[si + 1] / 255f; var b = bulbData[si + 2] / 255f;
                r += (Math.Min(c.R * shade, 1f) - r) * f; g += (Math.Min(c.G * shade, 1f) - g) * f; b += (Math.Min(c.B * shade, 1f) - b) * f;
                rgba[di] = (byte)(r * 255 + 0.5f); rgba[di + 1] = (byte)(g * 255 + 0.5f); rgba[di + 2] = (byte)(b * 255 + 0.5f); rgba[di + 3] = bulbData[si + 3];
            }
        var tex = global::HankModPack.HudArt.MakeTexture(rgba, N, N);
        var sprite = Jibbers.Interop.UnityEngine.Sprite.Create(new Jibbers.Interop.UnityEngine.Texture2D(tex), new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        bulbSprites[key] = sprite.Ptr;
        return sprite.Ptr;
    }
    /// <summary>A bulb picture centred at the position, size in pixels.</summary>
    unsafe void MakeBulb(nint parent, Vector3 world, Color color, float sizePx)
    {
        var img = MakeMarker(parent, world, new Color(1f, 1f, 1f, 1f), sizePx / gScale, sizePx / gScale);
        if (img == 0) return;
        try { var sp = BulbSprite(color); if (sp != 0) Unity.Call(img, "set_sprite", sp); }
        catch (Exception e) { LogOnce("bulbsprite", e); }
    }

    long nextStripBuild;
    // ---------------------------------------------------------------- Effects window (every effect at the playhead, editable with the gamepad and the mouse)
    HankModPack.QuickMenuOverlay? fxView, fxHint; bool fxHintOn; string fxWinSig = "";
    int fxOff; const int FxVisible = 12;
    int fxHeldV; long fxNextV; bool fxBackPrev, fxEPrev, fxKeyboardMode; float fxMouseX, fxMouseY;
    int fxSel, fxTab, fxDragRow = -1; bool fxInTab, fxEdit, fxOpen, fxLtPrev, fxRtPrev, fxR3Prev, fxMuted;
    // Standalone mode: the effects window opened without any game keyframe panel (RT over the FX timeline when no keyframe panel is open, or a click on the FX timeline); the FX timeline can then be scrubbed and its keyframes selected.
    bool fxStandalone, fxStandaloneReq, stripScrub, aWas, aMoved;
    FxKey? dragKey; float dragFromX;
    float framesPerUnit = 60f;   // frames per unit of the game's playback time (learned while the replay plays)
    JoinSpawn.RewiredMute? fxMute;
    PadButton fxPrev; long fxHeldSince, fxNextRep; int fxHeldDir; bool[] fxConnected = new bool[4];
    delegate void RowAdjust(int dir, float mult);
    sealed record WRow(string L, string V, float Bar, bool Mod, RowAdjust? Adjust, Action? Reset, Action? Next, Action<float>? SetTo = null);
    readonly record struct FxIn(int Move, int Dir, float Mult, int TabStep, bool A, bool B, bool X, bool Y, bool R3, bool L3 = false);

    /// <summary>R2 (while a keyframe panel is open) opens the window and mutes the game's controls, Circle closes it; hold L2 for bigger steps.
    /// D-pad: navigate (left / right change a value), Cross / A: open a tab or next choice, Circle / B: back (then close), Square / X: create the keyframe, Triangle / Y: delete it, L1 / R1: change tab, R3: reset the row.</summary>
    FxIn FxInput(bool panelOpen)
    {
        PadButton b = 0; float lt = 0, rt = 0;
        for (var slot = 0; slot < fxConnected.Length; slot++)
        {
            var pad = Gamepad.Read(slot);
            fxConnected[slot] = pad.Connected;
            if (!pad.Connected) continue;
            b |= pad.Buttons; lt = Math.Max(lt, pad.LeftTrigger); rt = Math.Max(rt, pad.RightTrigger);
        }
        // The keyboard does the same as the pad: every pad button of this window has a key (they are merged into the pad's buttons).
        var real = b; var eEdge = false;
        if (Input.GameFocused && !Input.Typing)
        {
            PadButton kb = 0;
            if (Input.IsDown(Key.Up)) kb |= PadButton.DpadUp; if (Input.IsDown(Key.Down)) kb |= PadButton.DpadDown;
            if (Input.IsDown(Key.Left)) kb |= PadButton.DpadLeft; if (Input.IsDown(Key.Right)) kb |= PadButton.DpadRight;
            if (Input.IsDown(Key.Enter)) kb |= PadButton.A; if (Input.IsDown(Key.Backspace) || Input.IsDown(Key.Escape)) kb |= PadButton.B;
            if (Input.IsDown(Key.Insert)) kb |= PadButton.X; if (Input.IsDown(Key.Delete)) kb |= PadButton.Y;
            if (Input.IsDown(Key.Comma)) kb |= PadButton.LeftStick; if (Input.IsDown(Key.Period)) kb |= PadButton.RightStick;
            if (Input.IsDown(Key.PageUp)) kb |= PadButton.LeftShoulder; if (Input.IsDown(Key.PageDown)) kb |= PadButton.RightShoulder;
            var eDown = Input.IsDown(Key.E); eEdge = eDown && !fxEPrev; fxEPrev = eDown;
            if (Input.IsDown(Key.LeftShift) || Input.IsDown(Key.RightShift)) lt = 1f;   // Shift = L2: bigger steps
            if (kb != 0 || eDown) fxKeyboardMode = true;
            b |= kb;
        }
        if (real != 0 || fxConnected.Any(c => c) && (lt > 0.3f || rt > 0.3f) && !Input.IsDown(Key.LeftShift)) fxKeyboardMode = false;
        if (!fxConnected.Any(c => c)) fxKeyboardMode = true;
        var ltDown = lt > 0.5f; var rtDown = rt > 0.5f;
        if (!panelOpen) { fxOpen = false; var backDown = b.HasFlag(PadButton.Back); var backEdge = backDown && !fxBackPrev; fxBackPrev = backDown; if (inReplay && Enabled && (eEdge || rtDown && !fxRtPrev && StripHover())) fxStandaloneReq = true; }   // no keyframe panel: RT, only with the mouse over the FX timeline
        else if (rtDown && !fxRtPrev && !fxOpen || eEdge) { fxOpen = true; fxSel = 0; fxInTab = false; fxPrev = b; }
        fxLtPrev = ltDown; fxRtPrev = rtDown;
        var edit = fxOpen;
        if (edit != fxMuted)
        {
            try { fxMute ??= new JoinSpawn.RewiredMute { IncludeUi = true }; if (edit) fxMute.Mute(); else fxMute.Restore(); fxMuted = edit; } catch (Exception e) { LogOnce("fxmute", e); fxMuted = edit; }
        }
        var press = b & ~fxPrev; fxPrev = b;
        if (!edit) return new(0, 0, 1, 0, false, false, false, false, false);
        var boost = ltDown || rtDown ? 5f : 1f;   // L2 or R2 held: bigger steps
        var now = Environment.TickCount64; var step = 0; float mult = 1;
        var dir = (b.HasFlag(PadButton.DpadRight) ? 1 : 0) - (b.HasFlag(PadButton.DpadLeft) ? 1 : 0);
        if (dir == 0) fxHeldDir = 0;
        else if (dir != fxHeldDir) { fxHeldDir = dir; fxHeldSince = now; fxNextRep = now + 350; step = dir; mult = boost; }
        else if (now >= fxNextRep) { fxNextRep = now + 50; step = dir; mult = (1 + Math.Min((now - fxHeldSince) / 700f, 9f)) * boost; }
        // Up / Down held: the selection keeps moving (a pause, then repeats), no need to release between rows.
        var vdir = (b.HasFlag(PadButton.DpadDown) ? 1 : 0) - (b.HasFlag(PadButton.DpadUp) ? 1 : 0); var vstep = 0;
        if (vdir == 0) fxHeldV = 0;
        else if (vdir != fxHeldV) { fxHeldV = vdir; fxNextV = now + 380; vstep = vdir; }
        else if (now >= fxNextV) { fxNextV = now + 75; vstep = vdir; }
        return new(vstep, step, mult,
            (press.HasFlag(PadButton.RightShoulder) ? 1 : 0) - (press.HasFlag(PadButton.LeftShoulder) ? 1 : 0),
            press.HasFlag(PadButton.A), press.HasFlag(PadButton.B), press.HasFlag(PadButton.X), press.HasFlag(PadButton.Y), press.HasFlag(PadButton.RightStick), press.HasFlag(PadButton.LeftStick));
    }

    void FxWindow()
    {
        // Shown only while one of the game's "Keyframe #N" panels is open (that is, once a keyframe is clicked), and opened with L2.
        var panelOpen = false;
        foreach (var (m, t) in menuTitle)
        {
            if (!t.StartsWith("Keyframe #", StringComparison.OrdinalIgnoreCase) || Unity.IsNull(m)) continue;
            try { if (Unity.Call<bool>(m, "get_isActiveAndEnabled")) { panelOpen = true; break; } } catch { panelOpen = true; break; }
        }
        if (ExportUiOpen())
        {   // exporting: no effects window, and the game's controls are handed back untouched
            if (fxOpen || fxStandalone || fxStandaloneReq || fxEdit) { fxOpen = false; fxStandalone = false; fxStandaloneReq = false; fxEdit = false; fxView?.Hide(); fxWinSig = ""; Log("TLFX: export screen open: effects window closed"); }
            try { if (fxMuted) { fxMute?.Restore(); fxMuted = false; } } catch { }
            SetFocusMute(false); padFocus = false;
            if (fxHintOn) { fxHint?.Hide(); fxHintOn = false; }
            return;
        }
        var gamePanel = panelOpen;
        panelOpen = gamePanel || fxStandalone;
        try { PadFocusTick(panelOpen); } catch (Exception e) { LogOnce("padfocus", e); }
        var inp = inReplay && Enabled && FxWindowOn ? FxInput(panelOpen) : new FxIn(0, 0, 1, 0, false, false, false, false, false);
        if (!inReplay || !Enabled || !FxWindowOn) { fxStandalone = false; fxStandaloneReq = false; }
        else if (fxStandaloneReq)
        {
            fxStandaloneReq = false;
            if (!gamePanel) { fxStandalone = true; fxOpen = true; fxSel = 0; fxInTab = false; panelOpen = true; Log("TLFX: effects window opened without a game keyframe"); }
        }
        else if (fxStandalone && !fxOpen) { fxStandalone = false; panelOpen = gamePanel; }
        if (inReplay && Enabled && FxWindowOn) { try { StripPointer(); } catch (Exception e) { LogOnce("strippointer", e); } if (fxStandaloneReq) { fxStandaloneReq = false; fxStandalone = true; fxOpen = true; fxSel = 0; fxInTab = false; panelOpen = true; } }
        if (!inReplay || !Enabled || !FxWindowOn || !panelOpen || !fxOpen)
        {
            if (fxWinSig != "") { fxView?.Hide(); fxWinSig = ""; }
            fxEdit = false; fxDragRow = -1;
            // A keyframe panel is open: a small reminder of how to open the effects window.
            if (inReplay && Enabled && FxWindowOn)   // always in a replay: L1 + R1 select the effects timeline
            {
                fxHint ??= new HankModPack.QuickMenuOverlay();
                fxHint.RightSide = true; fxHint.Compact = true;
                var st = HankModPack.LookAroundMod.IconStyleNow();
                var P = HankModPack.PadBtn.A;
                var hintRows = padFocus
                    ? new List<HankModPack.QuickMenuOverlay.Row>
                    {
                        new(P, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.DpadLeft, ""), (HankModPack.PadBtn.DpadRight, "scrub") }),
                        new(P, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.LB, "previous"), (HankModPack.PadBtn.RB, "next keyframe") }),
                        new(P, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.DpadUp, ""), (HankModPack.PadBtn.DpadDown, "effect"), (HankModPack.PadBtn.A, "open / hold: move") }),
                        new(P, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.X, "add"), (HankModPack.PadBtn.Y, "delete"), (HankModPack.PadBtn.B, "exit") }),
                    }
                    : new List<HankModPack.QuickMenuOverlay.Row> { new(P, fxKeyboardMode ? "E : open the effects window / timeline" : "", "", false, false, HasIcon: false, Small: true, Legend: fxKeyboardMode ? null : panelOpen ? new[] { (HankModPack.PadBtn.RT, "open the effects window") } : new[] { (HankModPack.PadBtn.LB, ""), (HankModPack.PadBtn.RB, "together: effects timeline") }) }
                        .Concat(fxKeyboardMode ? Array.Empty<HankModPack.QuickMenuOverlay.Row>() : new[] { new HankModPack.QuickMenuOverlay.Row(P, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.LB, ""), (HankModPack.PadBtn.RB, "then: previous / next key") }) }).ToList();
                fxHint.Show(padFocus ? "EFFECTS TIMELINE" : "EFFECTS", hintRows,
                    st, 75, 100, HankModPack.HudThemes.WithWindow(HankModPack.HankHudMod.Instance?.CurrentLook), 470);
                fxHintOn = true;
            }
            else if (fxHintOn) { fxHint?.Hide(); fxHintOn = false; }
            return;
        }
        if (fxHintOn) { fxHint?.Hide(); fxHintOn = false; }
        fxEdit = true;
        fxView ??= new HankModPack.QuickMenuOverlay();
        fxView.RightSide = FxWindowSide != "Left";

        var sections = new List<(string Title, List<WRow> Rows, IEnumerable<FxParam>? Members)>();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // A slider row: current value, range, step and the function that applies a new value.
        WRow Sl(string label, float cur, float min, float max, float step, int dec, bool mod, Action<float> set, Action? reset = null)
            => new(label, cur.ToString(dec == 0 ? "0" : "0." + new string('#', dec), inv), max > min ? Math.Clamp((cur - min) / (max - min), 0, 1) : 0, mod,
                (d, m) => set(Math.Clamp(cur + d * step * m, min, max)), reset, null, f => set(min + f * (max - min)));
        // A change made in the window always leaves a keyframe at the playhead (the camera and Alpine Vision settings have no data of their own in it).
        void KfMark() { SelOrCreate(); dirty = true; SyncKeyframes(); }
        List<WRow> EnvWinRows(string group)
        {
            var res = new List<WRow>();
            foreach (var e0 in envOpts.Where(x => x.Group == group))
            {
                if (group == "Cam Lamp" && (EnvShort(e0) == "Intensity" || EnvShort(e0) == "Range")) continue;
                var e = e0; float v; try { v = EnvRead(e); } catch { continue; }
                if (e.IsBool) { res.Add(new(EnvShort(e), v > 0.5f ? "ON" : "OFF", -1f, v > 0.5f, (d, m) => EnvSet(e, d > 0 ? 1 : 0), null, () => EnvSet(e, v > 0.5f ? 0 : 1))); continue; }
                if (e.IsInt && e.Options is { Length: > 0 } oo)
                {
                    var i = Math.Clamp((int)MathF.Round(v), 0, oo.Length - 1);
                    res.Add(new(EnvShort(e), "◄ " + oo[i] + " ►", -1f, false, (d, m) => EnvSet(e, ((i + Math.Sign(d)) % oo.Length + oo.Length) % oo.Length), null, () => EnvSet(e, (i + 1) % oo.Length)));
                    continue;
                }
                res.Add(Sl(EnvShort(e), v, e.Min, e.Max, Math.Max((e.Max - e.Min) / 100f, 0.0001f), 2, Math.Abs(v - e.Def) > 1e-3f, nv => EnvSet(e, nv), () => EnvSet(e, e.Def)));
            }
            return res;
        }
        var tod = EvalTod();
        {
            var h = (tod ?? CurrentEnvTime()) * 24f;
            void SetTod(float v) { var k = SelOrCreate(); k.D.TodVal = Math.Clamp(v, 0f, 1f); k.D.Tod = true; Touch(k.D, true, false); }
            var cur = tod ?? CurrentEnvTime();
            var todRow = new WRow("Time of day", $"{(int)h % 24:00}:{(int)((h % 1f) * 60):00}", Math.Clamp(h / 24f, 0, 1), tod != null, (d, m) => SetTod(cur + d * 0.004f * m), null, null, SetTod);
            WRow Sky(string label, string key, float min, float max, float step, int dec, Func<Jibbers.Interop.Game.EnvironmentManager, float> live)
            {
                var v = Selected() is { } k && k.D.Fx.TryGetValue(key, out var kv) ? kv : EvalSky(key) ?? (EnvManager.First() is { } e ? live(e.Raw) : 0f);
                return Sl(label, v, min, max, step, dec, EvalSky(key) != null, nv => { var kk = SelOrCreate(); kk.D.Fx[key] = nv; dirty = true; SyncKeyframes(); });
            }
            EnvEnsure();
            // Two levels: the section lists its sub-tabs; one is opened by clicking (or A) and shows its options.
            List<WRow> SubList(string[] names, Func<string, List<WRow>> rowsOf)
            {
                var cur = names.Contains(fxSub) ? fxSub : "";
                if (cur == "")
                    return names.Select(n => new WRow(n, "›", -1f, false, null, null, () => { fxSub = n; fxSel = 0; })).ToList();
                var list = new List<WRow> { new("‹ Back", "", -1f, false, null, null, () => { fxSub = ""; fxSel = 0; }) };
                list.AddRange(rowsOf(cur));
                if (list.Count == 1) list.Add(new("Open the F3 menu once", "to load", -1f, false, null, null, null));
                return list;
            }
            var weather = SubList(WeatherSubs, n =>
            {
                var r = new List<WRow>();
                if (n == "Time") r.Add(todRow);
                if (n == "Sun") { r.Add(Sky("Sun direction", SunDir, 0f, 360f, 1f, 0, e => e.sunYAngle)); r.Add(Sky("Sun height", SunHeight, 0f, 90f, 1f, 0, e => e.sunPeakAngle)); }
                if (n == "Moon") r.Add(Sky("Moon phase", MoonPh, 0f, 1f, 0.01f, 2, e => e.moonPhase));
                r.AddRange(EnvWinRows(n));
                return r;
            });
            sections.Add(("Weather", weather, null));
            var lightRows = SubList(LampNames.Append("Free Light").Append("Object Lights").ToArray(), tn =>
            {
                var r = new List<WRow>();
                if (tn == "Object Lights")
                {   // only the lights of the custom objects placed in the map (not the camera's light, not the game's lights)
                    var on = !HankModPack.CustomObjectsStore.LightsOff;
                    r.Add(new("Custom object lights", on ? "ON" : "OFF", -1f, on, (d, m) => HankModPack.CustomObjectsStore.LightsOff = d <= 0, null, () => HankModPack.CustomObjectsStore.LightsOff = !HankModPack.CustomObjectsStore.LightsOff));
                    return r;
                }
                if (tn == "Free Light") return FreeRows(Sl);
                if (tn == "Cam Lamp")
                {
                    var lampOn = lightMode == "CamLight";
                    r.Add(new("Cam lamp", lampOn ? "ON" : "OFF", -1f, lampOn, (d, m) => SetLights(d > 0 ? "CamLight" : "Off"), null, () => SetLights(lampOn ? "Off" : "CamLight")));
                }
                if (lamps.TryGetValue(tn, out var l))
                {
                    r.Add(Sl("Red", l.R, 0f, 1f, 0.02f, 2, l.Tinted, v => SetLampColor(tn, 0, v)));
                    r.Add(Sl("Green", l.G, 0f, 1f, 0.02f, 2, l.Tinted, v => SetLampColor(tn, 1, v)));
                    r.Add(Sl("Blue", l.B, 0f, 1f, 0.02f, 2, l.Tinted, v => SetLampColor(tn, 2, v)));
                }
                if (tn != "Cam Lamp" && lamps.TryGetValue(tn, out var lampOff))
                {
                    var isOff = lampOff.Off;
                    r.Add(new("Game lights", isOff ? "OFF" : "ON", -1f, !isOff, (d, m) => SetLampOff(tn, d <= 0), null, () => SetLampOff(tn, !isOff)));
                }
                if (tn == "Cam Lamp")
                {
                    r.Add(new("Shadows", "\u25C4 " + ShadowNames[lampShadows] + " \u25BA", -1f, false, (d, m) => lampShadows = ((lampShadows + Math.Sign(d)) % 3 + 3) % 3, null, () => lampShadows = (lampShadows + 1) % 3));
                    r.Add(new("Light preset", "\u25C4 " + LampPresets[lampPresetIdx].Name + " \u25BA", -1f, false, (d, m) => LampPreset(lampPresetIdx + Math.Sign(d)), null, () => LampPreset(lampPresetIdx + 1)));
                    r.Add(new("Lens (beam pattern)", "\u25C4 " + LensNames[lampLens] + " \u25BA", -1f, false, (d, m) => lampLens = ((lampLens + Math.Sign(d)) % LensNames.Length + LensNames.Length) % LensNames.Length, null, () => lampLens = (lampLens + 1) % LensNames.Length));
                    foreach (var prm in LampParams)
                    {
                        var q = prm;
                        r.Add(Sl(q.Name, LampShown(q.Key), q.Min, q.Max, q.Step, q.Dec, EvalSky(LampLabel(q.Key)) != null, v => LampSet(q.Key, v), () => LampSet(q.Key, q.Def)));
                    }
                }
                r.AddRange(EnvWinRows(tn));
                return r;
            });
            sections.Add(("Lights", lightRows, null));
            {   // the drone has its own tab: the ON / OFF switches come first
                var dr = FreeRows(Sl, true);
                var sw = dr.Where(x => x.V is "ON" or "OFF").ToList();
                sections.Add(("Drone", sw.Concat(dr.Where(x => !sw.Contains(x))).ToList(), null));
            }
            // Save / load / delete of the keyframes, here in the small window too.
            if (Unity.Time > kfListAt) { kfListAt = Unity.Time + 2f; try { kfList = PresetNames(MapName()); } catch { kfList = new(); } }
            var kfRows = SubList(new[] { "Save", "Load", "Delete" }, n =>
            {
                var r = new List<WRow>();
                var whats = new[] { "Both", "FX", "Game" };
                if (n == "Save")
                {
                    var wi = Math.Max(0, Array.IndexOf(whats, saveWhat));
                    r.Add(new("Save what", "◄ " + (saveWhat == "FX" ? "FX keyframes" : saveWhat == "Game" ? "Game keyframes" : "Game + FX keyframes") + " ►", -1f, false,
                        (d, m) => saveWhat = whats[((wi + Math.Sign(d)) % 3 + 3) % 3], null, () => saveWhat = whats[(wi + 1) % 3]));
                    r.Add(new("Save all keyframes now", "", -1f, false, null, null, () => { SavePresetNamed(saveWhat, ""); kfListAt = 0; }));
                    r.Add(new($"Name: {DefaultPresetName()}", "", -1f, false, null, null, null));
                }
                else
                {
                    if (kfList.Count == 0) r.Add(new($"No saved keyframes for {MapName()}", "", -1f, false, null, null, null));
                    foreach (var nm in kfList)
                    {
                        var name = nm;
                        r.Add(new(name, n == "Load" ? "load" : "delete", -1f, false, null, null, () => { if (n == "Load") LoadPresetNamed(name); else { DeletePresetNamed(MapName(), name); kfListAt = 0; } }));
                    }
                }
                return r;
            });
            sections.Add(("Keyframes settings", kfRows, null));
        }
        {
            var sh = EvalShake();
            void SetShake(Action<KfData> a) { var k = SelOrCreate(); if (!k.D.ShakeOn) { k.D.Shake = sh.Amp; k.D.Hz = sh.Hz > 0 ? sh.Hz : 3; k.D.RotPct = sh.Amp > 0 ? sh.Rot * 100 : 100; k.D.PosPct = sh.Amp > 0 ? sh.Pos * 100 : 100; k.D.RollPct = sh.Amp > 0 ? sh.Roll * 100 : 20; k.D.Smoothness = sh.Amp > 0 ? sh.Smooth * 100 : 80; } a(k.D); k.D.ShakeOn = true; Touch(k.D, false, true); }
            var on = sh.Amp > 0;
            sections.Add(("Camera Shake", new()
            {
                Sl("Strength", sh.Amp, 0f, 1f, 0.01f, 2, on, v => SetShake(k => k.Shake = v), () => SetShake(k => k.Shake = 0)),
                Sl("Speed (Hz)", sh.Hz, 0.5f, 20f, 0.5f, 1, on, v => SetShake(k => k.Hz = v), () => SetShake(k => k.Hz = 3)),
                Sl("Smoothness (%)", sh.Smooth * 100, 0f, 100f, 1f, 0, on, v => SetShake(k => k.Smoothness = v), () => SetShake(k => k.Smoothness = 80)),
                Sl("Rotation (%)", sh.Rot * 100, 0f, 100f, 1f, 0, on, v => SetShake(k => k.RotPct = v), () => SetShake(k => k.RotPct = 100)),
                Sl("Position (%)", sh.Pos * 100, 0f, 100f, 1f, 0, on, v => SetShake(k => k.PosPct = v), () => SetShake(k => k.PosPct = 100)),
                Sl("Roll (%)", sh.Roll * 100, 0f, 100f, 1f, 0, on, v => SetShake(k => k.RollPct = v), () => SetShake(k => k.RollPct = 20)),
            }, null));
        }
        if (HankModPack.ReplayCameraMod.Instance is { } rcm)
        {
            // The replay camera's own settings (the same sliders as the Follow cam / POV tabs of the keyframe panel).
            var camKeyOf = CamKeyMap;
            // Every number of the Follow cam / POV is an effect keyframe value: shown as it is at the playhead, and a change is written into the keyframe there (so it blends between keyframes).
            List<WRow> CamRows(params (string Label, string Key, float Min, float Max, float Step, int Dec)[] defs)
                => defs.Select(d =>
                {
                    if (!camKeyOf.TryGetValue(d.Key, out var ck))
                        return Sl(d.Label, (float)rcm.GetDouble(d.Key), d.Min, d.Max, d.Step, d.Dec, false, v => { rcm.Set(d.Key, v); KfMark(); });
                    var label = "Cam/" + ck; var tab = d.Key.StartsWith("pov_") ? "POV" : "Follow cam";
                    var cur = Selected() is { } sk && sk.D.Fx.TryGetValue(label, out var sv) ? sv : (EvalSky(label) ?? (float)rcm.GetDouble(d.Key));
                    return Sl(d.Label, cur, d.Min, d.Max, d.Step, d.Dec, false, v => { var k = SelOrCreate(); EnsureCam(k, tab); k.D.Fx[label] = v; dirty = true; SyncKeyframes(); });
                }).ToList();
            WRow Ch(string label, string key, params string[] opts)
            {
                var cur = rcm.GetString(key);
                var i = Math.Max(0, Array.IndexOf(opts, cur));
                return new(label, "◄ " + cur + " ►", -1f, false, (d, m) => { rcm.Set(key, opts[((i + Math.Sign(d)) % opts.Length + opts.Length) % opts.Length]); KfMark(); }, null, () => { rcm.Set(key, opts[(i + 1) % opts.Length]); KfMark(); });
            }
            WRow Tg(string label, string key)
            {
                var on = rcm.GetBool(key);
                return new(label, on ? "ON" : "OFF", -1f, on, (d, m) => { rcm.Set(key, d > 0); KfMark(); }, null, () => { rcm.Set(key, !on); KfMark(); });
            }
            var follow = new List<WRow> { Ch("Shot preset", "cam_style", "Behind", "Side (right)", "Side (left)", "Front", "Drone", "Skate fisheye", "Low chase", "In-game camera", "In-game drone", "Custom") };
            follow.AddRange(CamRows(
                ("Angle around the rider", "cam_angle", 0f, 360f, 5f, 0), ("Orbit (deg / s)", "cam_sweep", -90f, 90f, 1f, 0), ("Distance (m)", "cam_dist", 0.8f, 30f, 0.1f, 1), ("Height (m)", "cam_height", -2f, 15f, 0.1f, 1),
                ("Aim height (m)", "cam_aim", -0.5f, 2f, 0.05f, 2), ("Tilt (deg)", "cam_roll", -45f, 45f, 1f, 0), ("Keep the rider in frame %", "cam_focus", 0f, 100f, 5f, 0),
                ("Reactivity", "cam_react", 0.5f, 12f, 0.5f, 1), ("Lead-ahead %", "cam_lead", 0f, 100f, 5f, 0), ("Pull back with speed %", "cam_pull", 0f, 100f, 5f, 0),
                ("Hand-held shake %", "cam_shake", 0f, 100f, 5f, 0), ("Shake speed", "cam_shakespd", 0.2f, 4f, 0.1f, 1), ("Shake: position %", "cam_shakepos", 0f, 300f, 5f, 0), ("Shake: aim %", "cam_shakeaim", 0f, 300f, 5f, 0), ("Shake: tilt (deg)", "cam_shakeroll", 0f, 15f, 0.5f, 1), ("Slow drift %", "cam_drift", 0f, 100f, 5f, 0)));
            sections.Add(("Follow cam", follow, null));
            var pov = new List<WRow>
            {
                // Same button as the keyframe panel's POV tab: A (or a click) learns the body axes again.
                new("Learn the body axes", "press A", -1f, false, null, null, () => { try { rcm.Recalibrate(); Log("TLFX: effect window: body axes learned"); } catch (Exception e) { LogOnce("learn-axes", e); } }),
                Ch("POV preset", "pov_preset", "Realistic (look ahead)", "GoPro helmet", "Chest cam", "Cinematic", "In-game camera", "Custom"),
                Ch("Lock", "pov_lock", "Real (look where you go)", "Head (locked)", "Head (level horizon)", "Travel direction"),
                Ch("Aim from", "pov_base", "Shoulders", "Chest", "Hips", "Head"),
            };
            pov.AddRange(CamRows(
                ("Smoothing %", "pov_smooth", 0f, 95f, 5f, 0), ("Stabilizer %", "pov_stab", 0f, 100f, 5f, 0), ("Speed FOV boost", "pov_boost", 0f, 30f, 1f, 0),
                ("Head shake %", "pov_shake", 0f, 100f, 5f, 0), ("Eye forward (m)", "pov_fwd", -0.3f, 0.6f, 0.01f, 2), ("Eye up (m)", "pov_up", -0.6f, 0.4f, 0.01f, 2),
                ("Max look up / down", "pov_maxpitch", 5f, 90f, 1f, 0), ("Look along the slope %", "pov_slope", 0f, 100f, 5f, 0), ("Torso lean influence %", "pov_headpitch", 0f, 100f, 5f, 0),
                ("Body turn influence %", "pov_headyaw", 0f, 100f, 5f, 0), ("Over-the-shoulder look in switch %", "pov_shoulder", 0f, 100f, 5f, 0),
                ("Max head turn (deg)", "pov_neck", 30f, 180f, 5f, 0), ("Calm the view in the air %", "pov_airstab", 0f, 100f, 5f, 0)));
            pov.Add(Tg("Hide the rider's head and helmet", "pov_hide"));
            pov.Add(Tg("Fisheye", "pov_fisheye"));
            sections.Add(("POV", pov, null));
        }
        {   // the photo camera (Camera Tripod): the same options as its tab in the F3 menu
            var pc = HankModPack.PhotoCam.Current;
            WRow Btn(string l, string v, Action a) => new(l, v, -1f, false, null, null, a);
            WRow Sw(string l, bool on, Action<bool> set) => new(l, on ? "ON" : "OFF", -1f, on, (d, m) => set(d > 0), null, () => set(!on));
            var rows = new List<WRow>
            {
                Btn(HankModPack.PhotoCam.Viewing ? "Film from the camera: ON" : "Film from the camera: OFF", "", () => { var was = HankModPack.PhotoCam.Viewing; HankModPack.PhotoCam.ToggleView(); if (HankModPack.PhotoCam.Current != null) { photoViewKey = was ? 0 : 1; PhotoWrite("Photo/View", was ? 0f : 1f); } }),
                Btn("Next camera", "", () => { HankModPack.PhotoCam.Next(); PhotoWrite("Photo/Cam", HankModPack.PhotoCam.Index); }),
                Btn("Place another camera in front of the view", "", () => { HankModPack.PhotoCam.PlaceNew(); }),
                Btn("Take a photo (key P)", "", HankModPack.PhotoCam.Shoot),
                Sw("The camera follows the rider", pc?.CamTrack ?? false, v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = v; PhotoWrite("Photo/Track", v ? 1f : 0f); } }),
                Sl("Camera turn left / right (deg)", pc?.HeadYaw ?? 0f, -180f, 180f, 1f, 0, false, v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadYaw = v; PhotoWrite("Photo/Track", 0f); PhotoWrite("Photo/Yaw", v); } }),
                Sl("Camera tilt up / down (deg)", pc?.HeadPitch ?? 0f, -70f, 70f, 1f, 0, false, v => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadPitch = v; PhotoWrite("Photo/Track", 0f); PhotoWrite("Photo/Pitch", v); } }),
                Btn("Centre the camera (straight ahead)", "", () => { if (HankModPack.PhotoCam.Current is { } c) { c.CamTrack = false; c.HeadYaw = 0; c.HeadPitch = 0; } }),
                Sl("Follow speed", HankModPack.PhotoCam.TrackSpeed, 0.5f, 12f, 0.5f, 1, false, v => { HankModPack.PhotoCam.TrackSpeed = v; HankModPack.PhotoCam.Save(); }),
                Sl("Turn speed (deg/s)", HankModPack.PhotoCam.PanSpeed, 10f, 180f, 5f, 0, false, v => { HankModPack.PhotoCam.PanSpeed = v; HankModPack.PhotoCam.Save(); }),
                Sw("Flash when taking a photo", HankModPack.PhotoCam.Flash, v => { HankModPack.PhotoCam.Flash = v; HankModPack.PhotoCam.Save(); }),
                Sw("Viewfinder on", HankModPack.PhotoCam.Overlay, v => { HankModPack.PhotoCam.Overlay = v; HankModPack.PhotoCam.Save(); }),
                Sw("Corner brackets", HankModPack.PhotoCam.Brackets, v => { HankModPack.PhotoCam.Brackets = v; HankModPack.PhotoCam.Save(); }),
                Btn("Grid", new[] { "Off", "Thirds", "Thirds + diagonals" }[Math.Clamp(HankModPack.PhotoCam.Grid, 0, 2)], () => { HankModPack.PhotoCam.Grid = (HankModPack.PhotoCam.Grid + 1) % 3; HankModPack.PhotoCam.Save(); }),
                Sw("Focus frame (centre)", HankModPack.PhotoCam.Focus, v => { HankModPack.PhotoCam.Focus = v; HankModPack.PhotoCam.Save(); }),
                Sw("Centre cross", HankModPack.PhotoCam.Cross, v => { HankModPack.PhotoCam.Cross = v; HankModPack.PhotoCam.Save(); }),
                Sl("Viewfinder opacity (%)", HankModPack.PhotoCam.Opacity, 20f, 100f, 5f, 0, false, v => { HankModPack.PhotoCam.Opacity = v; HankModPack.PhotoCam.Save(); }),
                Sw("Information bar", HankModPack.PhotoCam.Info, v => { HankModPack.PhotoCam.Info = v; HankModPack.PhotoCam.Save(); }),
                Btn("Display", HankModPack.PhotoCam.Video ? "Video (REC)" : "Photo", () => { HankModPack.PhotoCam.Video = !HankModPack.PhotoCam.Video; HankModPack.PhotoCam.Save(); }),
                Sw("Shutter, aperture, ISO, focal", HankModPack.PhotoCam.Exposure, v => { HankModPack.PhotoCam.Exposure = v; HankModPack.PhotoCam.Save(); }),
                Btn("Next shutter speed", "", () => { HankModPack.PhotoCam.ShutterI = (HankModPack.PhotoCam.ShutterI + 1) % HankModPack.PhotoCam.Shutters.Length; HankModPack.PhotoCam.Save(); }),
                Btn("Next aperture", "", () => { HankModPack.PhotoCam.ApertureI = (HankModPack.PhotoCam.ApertureI + 1) % HankModPack.PhotoCam.Apertures.Length; HankModPack.PhotoCam.Save(); }),
                Btn("Next ISO", "", () => { HankModPack.PhotoCam.IsoI = (HankModPack.PhotoCam.IsoI + 1) % HankModPack.PhotoCam.Isos.Length; HankModPack.PhotoCam.Save(); }),
                Sl("Focal length shown (mm)", HankModPack.PhotoCam.Focal, 14f, 200f, 1f, 0, false, v => { HankModPack.PhotoCam.Focal = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Focal", v); }),
                Sw("Battery", HankModPack.PhotoCam.Battery, v => { HankModPack.PhotoCam.Battery = v; HankModPack.PhotoCam.Save(); }),
                Sw("Date stamp", HankModPack.PhotoCam.DateStamp, v => { HankModPack.PhotoCam.DateStamp = v; HankModPack.PhotoCam.Save(); }),
            };
            if (pc != null)
            {
                void UpP() { try { HankModPack.CustomObjectsStore.Update(pc); } catch (Exception e) { LogOnce("campos", e); } }
                rows.Add(Sl("Position X (m)", pc.Pos.X, pc.Pos.X - 100f, pc.Pos.X + 100f, 0.1f, 1, false, v => { pc.Pos = new Vector3(v, pc.Pos.Y, pc.Pos.Z); UpP(); PhotoWrite("Photo/X", v); }));
                rows.Add(Sl("Height Y (m)", pc.Pos.Y, pc.Pos.Y - 50f, pc.Pos.Y + 50f, 0.1f, 1, false, v => { pc.Pos = new Vector3(pc.Pos.X, v, pc.Pos.Z); UpP(); PhotoWrite("Photo/Y", v); }));
                rows.Add(Sl("Position Z (m)", pc.Pos.Z, pc.Pos.Z - 100f, pc.Pos.Z + 100f, 0.1f, 1, false, v => { pc.Pos = new Vector3(pc.Pos.X, pc.Pos.Y, v); UpP(); PhotoWrite("Photo/Z", v); }));
                rows.Add(Sl("Tripod turn (deg)", pc.Yaw, -180f, 360f, 1f, 0, false, v => { pc.Yaw = v; UpP(); PhotoWrite("Photo/Body", v); }));
                rows.Add(Sl("Size", pc.Scale, 0.2f, 6f, 0.05f, 2, false, v => { pc.Scale = v; UpP(); }));
                rows.Add(Btn("Remove this camera", "", () => HankModPack.CustomObjectsStore.Remove(pc)));
            }
            if (pc != null)
            {
                void Up() { try { HankModPack.CustomObjectsStore.Update(pc); } catch (Exception e) { LogOnce("camlight", e); } }
                rows.Add(Sw("Light on the camera", pc.HasLight, v => { pc.HasLight = v; Up(); }));
                if (pc.HasLight)
                {
                    rows.Add(Sw("Light switched on", pc.LightOn, v => { pc.LightOn = v; Up(); }));
                    rows.Add(Sl("Light intensity", pc.I, 0f, 500f, 0.5f, 1, false, v => { pc.I = v; Up(); }));
                    rows.Add(Sl("Light range (m)", pc.R, 5f, 3000f, 5f, 0, false, v => { pc.R = v; Up(); }));
                    rows.Add(Sl("Light beam width (deg)", pc.B, 3f, 170f, 1f, 0, false, v => { pc.B = v; Up(); }));
                    rows.Add(Sl("Light edge softness", pc.S, 0f, 1f, 0.02f, 2, false, v => { pc.S = v; Up(); }));
                    rows.Add(Sl("Light red", pc.Cr, 0f, 1f, 0.02f, 2, false, v => { pc.Cr = v; Up(); }));
                    rows.Add(Sl("Light green", pc.Cg, 0f, 1f, 0.02f, 2, false, v => { pc.Cg = v; Up(); }));
                    rows.Add(Sl("Light blue", pc.Cb, 0f, 1f, 0.02f, 2, false, v => { pc.Cb = v; Up(); }));
                    rows.Add(Sl("Light forward (m)", pc.Lz, -2f, 2f, 0.05f, 2, false, v => { pc.Lz = v; Up(); }));
                    rows.Add(Sl("Light height (m)", pc.Ly, -2f, 2f, 0.05f, 2, false, v => { pc.Ly = v; Up(); }));
                }
            }
            sections.Add(("Photo camera", rows, null));
        }
        if (fx.Count > 0)
        {   // Fisheye: lens, picture format and black contour
            var rows = new List<WRow>();
            rows.Add(new("Format 4:3", "", -1f, false, null, null, () => FisheyeFormat(4f / 3f, "4:3")));
            rows.Add(new("Format 16:9", "", -1f, false, null, null, () => FisheyeFormat(16f / 9f, "16:9")));
            rows.Add(new("Format 21:9", "", -1f, false, null, null, () => FisheyeFormat(21f / 9f, "21:9")));
            rows.Add(new("Format: no bars", "", -1f, false, null, null, () => FisheyeFormat(ScreenAspect(), "full screen")));
            void FS(string label, string title)
            {
                if (FxBy(label) is not { } q) return;
                float v; try { v = Selected() is { } k && k.D.Fx.TryGetValue(q.Label, out var kv) ? kv : FxRead(q); } catch { return; }
                if (q.IsInt) { var on = (int)Math.Round(v) != 0; rows.Add(new(title, on ? "ON" : "OFF", -1f, on, (d, m) => FxSetKey(q, d > 0 ? 1f : 0f), null, () => FxSetKey(q, on ? 0f : 1f))); }
                else rows.Add(Sl(title, v, q.Min, q.Max, Math.Max((q.Max - q.Min) / 100f, 0.0001f), 2, false, nv => FxSetKey(q, nv), () => FxSetKey(q, q.Default)));
            }
            FS("Lens & Focus/Distortion", "Fisheye strength"); FS("Lens & Focus/Distortion Scale", "Distortion scale (zoom)");
            rows.Add(new("Also on the game's own effects (export)", HankModPack.PhotoCam.MirrorGame ? "ON" : "OFF", -1f, HankModPack.PhotoCam.MirrorGame, (d, m) => { HankModPack.PhotoCam.MirrorGame = d > 0; HankModPack.PhotoCam.Save(); }, null, () => { HankModPack.PhotoCam.MirrorGame = !HankModPack.PhotoCam.MirrorGame; HankModPack.PhotoCam.Save(); }));
            rows.Add(new("Preview overlay of the mod", HankModPack.PhotoCam.PreviewOverlay ? "ON" : "OFF", -1f, HankModPack.PhotoCam.PreviewOverlay, (d, m) => { HankModPack.PhotoCam.PreviewOverlay = d > 0; HankModPack.PhotoCam.Save(); }, null, () => { HankModPack.PhotoCam.PreviewOverlay = !HankModPack.PhotoCam.PreviewOverlay; HankModPack.PhotoCam.Save(); }));
            rows.Add(Sl("Side bars (% each side)", HankModPack.PhotoCam.SideBars * 100f, 0f, 50f, 0.5f, 1, false, v => { HankModPack.PhotoCam.SideBars = v / 100f; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Side Bars", v / 100f); }, () => { HankModPack.PhotoCam.SideBars = 0; PhotoWrite("Photo/Side Bars", 0f); }));
            rows.Add(Sl("Top / bottom bars (% each)", HankModPack.PhotoCam.TopBars * 100f, 0f, 50f, 0.5f, 1, false, v => { HankModPack.PhotoCam.TopBars = v / 100f; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Top Bars", v / 100f); }, () => { HankModPack.PhotoCam.TopBars = 0; PhotoWrite("Photo/Top Bars", 0f); }));
            rows.Add(Sl("Rounded frame: corners (%)", HankModPack.PhotoCam.Round, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.Round = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Round", v); }, () => { HankModPack.PhotoCam.Round = 0; PhotoWrite("Photo/Round", 0f); }));
            rows.Add(Sl("Rounded frame: size in (%)", HankModPack.PhotoCam.Inset, 0f, 40f, 0.5f, 1, false, v => { HankModPack.PhotoCam.Inset = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Inset", v); }, () => { HankModPack.PhotoCam.Inset = 0; PhotoWrite("Photo/Inset", 0f); }));
            rows.Add(Sl("Rounded frame: soft edge (%)", HankModPack.PhotoCam.Soft, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.Soft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Soft", v); }, () => { HankModPack.PhotoCam.Soft = 0; PhotoWrite("Photo/Soft", 0f); }));
            rows.Add(Sl("Vignette: darkness (%)", HankModPack.PhotoCam.Vig, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.Vig = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Vig", v); }, () => { HankModPack.PhotoCam.Vig = 0; PhotoWrite("Photo/Vig", 0f); }));
            rows.Add(Sl("Vignette: starts at (%)", HankModPack.PhotoCam.VigSize, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.VigSize = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/VigSize", v); }));
            rows.Add(Sl("Vignette: softness (%)", HankModPack.PhotoCam.VigSoft, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.VigSoft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/VigSoft", v); }));
            rows.Add(Sl("Round contour: size (%)", HankModPack.PhotoCam.Circle, 0f, 160f, 1f, 0, false, v => { HankModPack.PhotoCam.Circle = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/Circle", v); }, () => { HankModPack.PhotoCam.Circle = 0; PhotoWrite("Photo/Circle", 0f); }));
            rows.Add(Sl("Round contour: soft edge (%)", HankModPack.PhotoCam.CircleSoft, 0f, 100f, 1f, 0, false, v => { HankModPack.PhotoCam.CircleSoft = v; HankModPack.PhotoCam.Save(); PhotoWrite("Photo/CircleSoft", v); }));
            sections.Add(("Fisheye", rows, null));
        }
        foreach (var g in new[] { "Lens & Focus", "Exposure & Tone", "Color", "Blur", "Stylize" })
        {
            var rows = new List<WRow>();
            var members = fx.Where(p => GroupOfFx(p.Label) == g).ToList();
            foreach (var p0 in members)
            {
                var p = p0;
                float v; try { v = FxRead(p); } catch { continue; }
                var hasOpts = p.IsInt && p.Options is { Length: > 0 };
                var txt = hasOpts ? "◄ " + p.Options![Math.Clamp((int)MathF.Round(v), 0, p.Options.Length - 1)] + " ►" : v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                void Set(float nv)
                {
                    nv = Math.Clamp(nv, p.Min, p.Max); if (p.IsInt) nv = MathF.Round(nv);
                    var k = SelOrCreate(); k.D.Fx[p.Label] = nv; dirty = true; fxPreviewUntil = Unity.Time + 1.5f;
                    try { FxWrite(p, nv); PushFx(p.IsInt); } catch { }
                    SyncKeyframes();
                }
                var step = p.IsInt ? 1f : Math.Max((p.Max - p.Min) / 100f, 0.0001f);
                rows.Add(new(p.Label.Split('/').Last(), txt, hasOpts || !(p.Max > p.Min) ? -1f : Math.Clamp((v - p.Min) / (p.Max - p.Min), 0, 1), Math.Abs(v - p.Default) > 1e-3f,
                    (d, m) => Set(v + d * step * (p.IsInt ? 1f : m)), () => Set(p.Default),
                    p.IsInt && p.Options is { Length: > 1 } oo ? () => Set(v + 1 >= oo.Length ? 0 : v + 1) : null,
                    hasOpts ? null : f => Set(p.Min + f * (p.Max - p.Min))));
            }
            if (rows.Count > 0) sections.Add((g, rows, members));
        }

        // Input Visualizer: the controller / keyboard overlay that replaces the game's. Changes here last until the replay ends.
        if (HankModPack.PadOverlayMod.Instance is { } padOv)
        {
            var rows = new List<WRow>();
            var vis = padOv.ReplayShown;
            void PShow(bool on) { padOv.SetReplayShown(on); PadWrite("Pad/Show", on ? 1f : 0f); }
            rows.Add(new("Show", vis ? "ON" : "OFF", -1f, vis, (d, m) => PShow(d > 0), null, () => PShow(!vis)));
            var cols = HankModPack.PadOverlayMod.ColourChoices; var ci = Math.Max(0, Array.IndexOf(cols, padOv.ReplayColorsNow));
            void PTheme(int i) { i = (i % cols.Length + cols.Length) % cols.Length; padOv.SetReplayColors(cols[i]); PadWrite("Pad/Theme", i); }
            rows.Add(new("Theme", "◄ " + cols[ci].Replace("Theme: ", "") + " ►", -1f, false, (d, m) => PTheme(ci + Math.Sign(d)), null, () => PTheme(ci + 1)));
            rows.Add(Sl("Size %", padOv.ReplayScaleNow, 40f, 200f, 5f, 0, false, v => { padOv.SetReplayScale(v); PadWrite("Pad/Size", v); }));
            var pos = HankModPack.PadOverlayMod.PositionChoices; var pi = Math.Max(0, Array.IndexOf(pos, padOv.ReplayPositionNow));
            void PPos(int i) { i = (i % pos.Length + pos.Length) % pos.Length; padOv.SetReplayPosition(pos[i]); PadWrite("Pad/Pos", i); }
            rows.Add(new("Position", "◄ " + pos[pi] + " ►", -1f, false, (d, m) => PPos(pi + Math.Sign(d)), null, () => PPos(pi + 1)));
            sections.Add(("Input Visualizer", rows, null));
        }

        // Same order as the game's keyframe panel: Alpine Vision (live) comes last.
        if (FindMod("alpinevision") is { } alp)
        {
            // Alpine Vision (the other mod), changed live. SetSetting waits for the main thread, which is this one: it is sent from another thread.
            void PutAlp(string key, System.Text.Json.Nodes.JsonNode v) { KfMark(); RememberAlp(alp, key); alpineChanges.Enqueue(() => { try { alp.SetSetting(key, v); } catch (Exception e) { LogOnce("alpine-set", e); } }); }
            var rows = new List<WRow>();
            foreach (var st in alp.Settings.ToList())
            {
                var set = st;
                switch (set.Kind)
                {
                    case SettingKind.Toggle:
                        var on = alp.GetBool(set.Key);
                        rows.Add(new(set.Label, on ? "ON" : "OFF", -1f, on, (d, m) => PutAlp(set.Key, System.Text.Json.Nodes.JsonValue.Create(d > 0)!), null, () => PutAlp(set.Key, System.Text.Json.Nodes.JsonValue.Create(!on)!)));
                        break;
                    case SettingKind.Slider:
                        var dec = set.Step >= 1 ? 0 : set.Step >= 0.1 ? 1 : 2;
                        rows.Add(Sl(set.Label, (float)alp.GetDouble(set.Key), (float)set.Min, (float)set.Max, (float)Math.Max(set.Step, 0.0001), dec, false,
                            v => PutAlp(set.Key, System.Text.Json.Nodes.JsonValue.Create((double)v)!)));
                        break;
                    case SettingKind.Choice:
                        var opts = set.Options.ToArray(); var cur = alp.GetString(set.Key);
                        var ix = Math.Max(0, Array.IndexOf(opts, cur));
                        if (opts.Length > 0) rows.Add(new(set.Label, "◄ " + cur + " ►", -1f, false, (d, m) => PutAlp(set.Key, System.Text.Json.Nodes.JsonValue.Create(opts[((ix + Math.Sign(d)) % opts.Length + opts.Length) % opts.Length])!), null, () => PutAlp(set.Key, System.Text.Json.Nodes.JsonValue.Create(opts[(ix + 1) % opts.Length])!)));
                        break;
                }
            }
            if (rows.Count > 0) sections.Add(("Alpine Vision", rows, null));
        }

        // Camera Shake first, then Fisheye, then the cameras together: Drone, Follow cam, POV, Photo camera.
        {
            void MoveBefore(string title, string before)
            {
                var i = sections.FindIndex(x => x.Title == title); if (i < 0) return;
                var it = sections[i]; sections.RemoveAt(i);
                var j = sections.FindIndex(x => x.Title == before); sections.Insert(j >= 0 ? j : Math.Min(i, sections.Count), it);
            }
            void MoveAfter(string title, string after)
            {
                var i = sections.FindIndex(x => x.Title == title); if (i < 0) return;
                var it = sections[i]; sections.RemoveAt(i);
                var j = sections.FindIndex(x => x.Title == after); sections.Insert(j >= 0 ? j + 1 : Math.Min(i, sections.Count), it);
            }
            MoveBefore("Camera Shake", "Drone");
            MoveAfter("Fisheye", "Camera Shake");
            MoveAfter("Follow cam", "Drone");
            MoveAfter("POV", "Follow cam");
            MoveAfter("Photo camera", "POV");
        }
        // The keyframe presets tab is always the last one.
        { var ki = sections.FindIndex(x => x.Title == "Keyframes settings"); if (ki >= 0 && ki != sections.Count - 1) { var it = sections[ki]; sections.RemoveAt(ki); sections.Add(it); } }
        sections.Add(("Delete keyframe", new List<WRow> { new("Delete the effects keyframe at the playhead", "", -1f, false, null, null, () => DeleteHere()) }, null));
        sections.Add(("Delete ALL keyframes", new List<WRow> { new("Delete ALL effects keyframes (press twice)", "", -1f, false, null, null, () => DeleteAllFxKeyframes()) }, null));
        var tabs = sections.Count;
        if (fxWantTab != null) { var kti = sections.FindIndex(x => x.Title == fxWantTab); if (kti >= 0) { fxTab = kti; fxSel = 0; fxInTab = false; fxSub = fxWantSub ?? ""; } fxWantTab = null; fxWantSub = null; }
        fxTab = Math.Clamp(fxTab, 0, tabs - 1);
        // Is the tab part of the keyframe under the playhead? (the dot of the list)
        {
            var tt = sections[fxTab].Title;
            fxScope = "";
            if (tt == "Drone") fxScope = "Drone Light";
            else if (tt is "Weather" or "Lights")
            {
                if (fxSub != "") fxScope = fxSub;
                else if (fxInTab && fxSel >= 0 && fxSel < sections[fxTab].Rows.Count && sections[fxTab].Rows[fxSel].L is var rl && rl != "‹ Back" && rl != "Open the F3 menu once") fxScope = rl;
                else fxScope = "?";   // on the tab header: nothing is picked, so nothing is added
            }
        }
        bool InKey(string tab) { if (SubScope(tab) is { } own && Selected() is { } ks) return HasScope(ks.D, tab, own); var bit = Array.FindIndex(TabColors, t => t.Tab == tab); return Selected() is { } k && bit >= 0 && (TabMask(k.D) & (1 << bit)) != 0; }

        // ---- Gamepad
        if (!fxInTab)
        {
            fxSel = fxSel + inp.Move;   // Up on the first tab goes to the last one, Down on the last goes to the first
            fxSel = fxSel < 0 ? tabs - 1 : fxSel >= tabs ? 0 : fxSel;
            fxTab = fxSel;
            if (inp.A && !fxStandalone) { fxInTab = true; fxSel = 0; fxSub = ""; }
            if (fxStandalone)
            {
                var aHeld = PadAHeld();
                var stepF = inp.Dir * Math.Max(1f, MathF.Round(inp.Mult));
                if (aHeld)
                {
                    // A (Cross) held + D-pad left / right: moves the effect keyframe under the playhead.
                    if (inp.Dir != 0 && Selected() is { } mk) { MoveKey(mk, mk.Frame + (int)stepF); aMoved = true; }
                }
                else
                {
                    if (aWas && !aMoved) { fxInTab = true; fxSel = 0; fxSub = ""; }   // A released without having moved a keyframe: open the tab
                    aMoved = false;
                    if (inp.Dir != 0) SeekFrame(curFrame + stepF);   // scrub; holding speeds it up (L2: faster)
                }
                aWas = aHeld;
                if (inp.TabStep != 0) JumpKeyframe(inp.TabStep);   // LB / RB: previous / next effect keyframe
            }
            if (inp.B) { fxOpen = false; fxView.Hide(); fxWinSig = ""; return; }
        }
        else
        {
            var freeMenu = (sections[fxTab].Title == "Lights" && fxSub == "Free Light" || sections[fxTab].Title == "Drone") && freeLights.Count > 0;
            var setRow = freeMenu && fxSel >= 0 && fxSel < sections[fxTab].Rows.Count && sections[fxTab].Rows[fxSel].L == "Saved set";
            if (inp.TabStep != 0 && setRow) { var sn = LightSetNames(); if (sn.Count > 0) lightSetPick = ((lightSetPick + inp.TabStep) % sn.Count + sn.Count) % sn.Count; fxWinSig = ""; }   // on the "Saved set" row, L1 / R1 change the saved set
            else if (inp.TabStep != 0 && freeMenu) { FreeStepSel(inp.TabStep, sections[fxTab].Title == "Drone"); fxWinSig = ""; }   // in the Free Light list, L1 / R1 change light instead of tab
            else if (inp.TabStep != 0) { fxTab = ((fxTab + inp.TabStep) % tabs + tabs) % tabs; fxSel = 0; fxSub = ""; }
            var rowsT = sections[fxTab].Rows;
            { var cnt = Math.Max(rowsT.Count, 1); fxSel = inp.Move != 0 ? ((fxSel + inp.Move) % cnt + cnt) % cnt : Math.Clamp(fxSel, 0, cnt - 1); }   // Down on the last row goes back to the first (and Up on the first to the last)
            var row = rowsT[fxSel];
            if (inp.Dir != 0) row.Adjust?.Invoke(inp.Dir, inp.Mult);
            if (inp.A) row.Next?.Invoke();
            if (inp.B) { if (fxSub != "") { fxSub = ""; fxSel = 0; } else { fxInTab = false; fxSel = fxTab; } }
        }
        var kfSection = sections[fxTab].Title is "Keyframes settings" or "Delete keyframe" or "Delete ALL keyframes";
        var kfTab = sections[fxTab].Title == "Drone" ? "Lights" : sections[fxTab].Title;   // the drone's keyframes are the Lights tab's "Drone Light" ones
        if (inp.X && !kfSection) { AddTab(kfTab, sections[fxTab].Members); Log($"TLFX: effect window: '{sections[fxTab].Title}' keyframe added"); }
        if (inp.Y && !kfSection) ClearTab(kfTab);
        else if (inp.Y && kfSection) { DeleteHere(); fxWinSig = ""; }   // Triangle on the keyframe settings / delete rows: deletes the whole effects keyframe at the playhead
        // L3: copy this tab of the keyframe to the next one; R3: to all the keyframes after it.
        if (inp.L3 && !kfSection) { try { DuplicateTab(kfTab, false); } catch (Exception e) { LogOnce("dup1", e); } }
        if (inp.R3 && !kfSection) { try { DuplicateTab(kfTab, true); } catch (Exception e) { LogOnce("dup2", e); } }

        // ---- Mouse
        var rowsNow = sections[fxTab].Rows;
        // A long list scrolls: only FxVisible rows are drawn (bigger text), the window follows the selected row.
        if (!fxInTab) fxOff = 0;
        else { fxOff = Math.Clamp(fxOff, 0, Math.Max(0, rowsNow.Count - FxVisible)); if (fxSel < fxOff) fxOff = fxSel; if (fxSel >= fxOff + FxVisible) fxOff = fxSel - FxVisible + 1; fxOff = Math.Clamp(fxOff, 0, Math.Max(0, rowsNow.Count - FxVisible)); }
        { var fw = HankModPack.Pointer.Position(out var wx0, out var wy0) && fxView.Over(wx0, wy0) ? HankModPack.Pointer.Scroll() : 0; if (fw != 0) { if (fxInTab) fxSel = Math.Clamp(fxSel - fw, 0, Math.Max(0, rowsNow.Count - 1)); else fxSel = Math.Clamp(fxSel - fw, 0, Math.Max(0, tabs - 1)); } }   // mouse wheel: up / down the list
        if (HankModPack.Pointer.Position(out var mx, out var my))
        {
            if (HankModPack.Pointer.Down(0) && fxView.HitTest(mx, my) is { } hit)
            {
                if (!fxInTab)
                {
                    if (hit.Row >= 1 && hit.Row <= tabs) { fxTab = fxSel = hit.Row - 1; fxInTab = true; fxSel = 0; fxSub = ""; }
                }
                else if (hit.Row == 0)
                {
                    if (hit.Fx < 0.33f) { fxTab = ((fxTab - 1) % tabs + tabs) % tabs; fxSel = 0; }
                    else if (hit.Fx > 0.67f) { fxTab = (fxTab + 1) % tabs; fxSel = 0; }
                    else { fxInTab = false; fxSel = fxTab; }
                    return;
                }
                else
                {
                    var idx = hit.Row - 1 < FxVisible ? hit.Row - 1 + fxOff : -1;
                    if (idx >= 0 && idx < rowsNow.Count)
                    {
                        fxSel = idx; var r = rowsNow[idx];
                        if (r.SetTo != null) { fxDragRow = idx; r.SetTo(hit.Bar); }
                        else if (r.Next != null) r.Next();
                        else r.Adjust?.Invoke(hit.Fx < 0.5f ? -1 : 1, 1);
                    }
                }
            }
            else if (HankModPack.Pointer.Held(0) && fxDragRow >= 0 && fxInTab && fxDragRow < rowsNow.Count)
            {
                if (fxView.HitTest(mx, my) is { } drag) rowsNow[fxDragRow].SetTo?.Invoke(drag.Bar);
            }
            else if (!HankModPack.Pointer.Held(0)) fxDragRow = -1;
        }

        // ---- Drawing
        var list = new List<HankModPack.QuickMenuOverlay.Row>();
        int count;
        if (!fxInTab)
        {
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true));
            for (var i = 0; i < tabs; i++)
                list.Add(new(HankModPack.PadBtn.A, sections[i].Title, "", false, i == fxSel, HasIcon: false, Value: InKey(sections[i].Title == "Drone" ? "Lights" : sections[i].Title) ? "●" : "·"));
            count = tabs;
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.DpadDown, "choose"), (HankModPack.PadBtn.A, "open"), (HankModPack.PadBtn.B, "close") }));
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.X, "add keyframe"), (HankModPack.PadBtn.Y, "delete keyframe") }));
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.L3, "duplicate"), (HankModPack.PadBtn.R3, "duplicate all") }));
            if (fxStandalone) list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.DpadLeft, "scrub"), (HankModPack.PadBtn.LB, "prev key"), (HankModPack.PadBtn.RB, "next key"), (HankModPack.PadBtn.A, "hold + \u25C4\u25BA move key") }));
        }
        else
        {
            list.Add(new(HankModPack.PadBtn.A, $"◄   {sections[fxTab].Title}   ►", InKey(sections[fxTab].Title == "Drone" ? "Lights" : sections[fxTab].Title) ? "KEY" : "", true, false, HasIcon: false, Logo: LogoFor(sections[fxTab].Title)));
            var shown = Math.Min(rowsNow.Count, FxVisible);
            for (var i = fxOff; i < fxOff + shown; i++)
                list.Add(new(HankModPack.PadBtn.A, rowsNow[i].L + (rowsNow[i].Mod ? "  •" : ""), "", false, i == fxSel, HasIcon: false, Value: rowsNow[i].V, Bar: rowsNow[i].Bar, Logo: fxSub == "" && sections[fxTab].Title is "Weather" or "Lights" ? LogoFor(rowsNow[i].L, sections[fxTab].Title) : ""));
            if (rowsNow.Count > FxVisible) list.Add(new(HankModPack.PadBtn.A, $"{(fxOff > 0 ? "\u25B2 " : "")}{fxOff + 1}-{fxOff + shown} / {rowsNow.Count}{(fxOff + shown < rowsNow.Count ? " \u25BC" : "")}", "", false, false, HasIcon: false, Small: true));
            count = shown + (rowsNow.Count > FxVisible ? 1 : 0);
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.DpadDown, "choose / change"), (HankModPack.PadBtn.A, "next"), (HankModPack.PadBtn.B, "back") }));
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.X, "add keyframe"), (HankModPack.PadBtn.Y, "delete keyframe") }));
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.L3, "duplicate"), (HankModPack.PadBtn.R3, "duplicate all") }));
            list.Add(new(HankModPack.PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (HankModPack.PadBtn.LB, ""), (HankModPack.PadBtn.RB, (sections[fxTab].Title == "Lights" && fxSub == "Free Light" || sections[fxTab].Title == "Drone") && freeLights.Count > 0 ? (fxSel >= 0 && fxSel < sections[fxTab].Rows.Count && sections[fxTab].Rows[fxSel].L == "Saved set" ? "set" : "light") : "tab"), (HankModPack.PadBtn.LT, "hold: more") }));
        }
        var style = HankModPack.LookAroundMod.IconStyleNow();
        var percent = Math.Min(55f, 82000f / (66 + 14 + 62 * (1 + count) + 180)) * Math.Clamp((HankModPack.QuickMenuMod.Instance?.MenuScale ?? 50f) / 50f, 0.3f, 3.2f);   // small: the game stays visible; follows "Menu size %" in the quick menu settings
        if (HankModPack.Pointer.Position(out var pmx, out var pmy)) { if (Math.Abs(pmx - fxMouseX) + Math.Abs(pmy - fxMouseY) > 6f) { if (fxMouseX != 0 || fxMouseY != 0) fxKeyboardMode = true; fxMouseX = pmx; fxMouseY = pmy; } }
        if (fxKeyboardMode)
        {
            var texts = fxInTab
                ? new[] { "\u25B2\u25BC row   \u25C4\u25BA change   Enter next   Backspace back", "Insert add keyframe   Delete delete keyframe", ",  duplicate   .  duplicate all", "PgUp / PgDn tab   Shift: hold more" }
                : new[] { "\u25B2\u25BC choose   Enter open   Backspace close", "Insert add keyframe   Delete delete keyframe", ",  duplicate   .  duplicate all", "\u25C4\u25BA scrub   PgUp / PgDn prev / next key   Ctrl+\u25C4\u25BA move key" };
            var li = 0; var conv = new List<HankModPack.QuickMenuOverlay.Row>();
            foreach (var row0 in list) { if (row0.Legend != null && li < texts.Length) conv.Add(new(HankModPack.PadBtn.A, texts[li++], "", false, false, HasIcon: false, Small: true)); else conv.Add(row0); }
            list = conv;
        }
        fxView.Show("REPLAY EFFECTS", list, style, percent, 100, HankModPack.HudThemes.WithWindow(HankModPack.HankHudMod.Instance?.CurrentLook), 560);
        fxWinSig = "open";
    }

    void TimelineStrip()
    {
        if (stripBroken) return;
        if (!inReplay || !Enabled || !StripOn) { if (strip.Count > 0) ClearStrip(); return; }
        var rec = Recorder.Instance.Raw;
        var handle = rec.trimStartHandle;
        if (handle.Ptr == 0 || handle.bar == 0 || handle.circle == 0) return;
        if (!ReadBar(handle.bar)) return;
        ReadFullFrames(new TrimHandleRef(rec.trimEndHandle.Ptr == 0 ? 0 : rec.trimEndHandle.circle));
        var barTr = Unity.Transform(handle.bar);
        if (barTr != stripParent) ClearStrip();
        stripParent = barTr; stripSource = handle.circle;

        var total = Math.Max(TotalFrames(), 1);
        var sel = Selected();
        var sig = FxLabelColorKey() + ";" + string.Join(";", keys.Select(k => $"{k.Frame}:{string.Join(",", EffectsOf(k.D).Select(e => e.Id))}")) + $"|{sel?.Frame}|{total}|{fullFrames:0}|{StripY}|{screenH:0}|{gCenterX:0}|{gCenterY:0}|{gWidthPx:0}|{gScale:0.###}|f{(FxFocused() ? 1 : 0)}|L{(padFocus ? padLevel : -1)}";
        if (sig == stripSig && strip.Count > 0)
        {
            MoveHead(total);
            return;
        }
        // Dragging the game's trim handles changes the length every frame: rebuilding the strip that often crashed the game. At most ~3 times a second.
        if (strip.Count > 0 && Environment.TickCount64 < nextStripBuild)
        {
            MoveHead(total);
            return;
        }
        nextStripBuild = Environment.TickCount64 + (padFocus ? 60 : 350);
        foreach (var m in strip) { try { if (!Unity.IsNull(m)) Unity.Destroy(Unity.Call(m, "get_gameObject")); } catch { } }
        strip.Clear(); stripHead = 0; DropFxLabel();
        stripSig = sig;

        // Children of the game's bar (so they show with it), but placed in screen space below it, never on top of it.
        var stripPx = StripHeightPx;
        var y = StripCenterY();
        Log($"TLFX: FX timeline: screen height {screenH:0}, game bar centre=({gCenterX:0},{gCenterY:0}) size={gWidthPx:0}x{gHeightPx:0} scale={gScale:0.##}; strip centre y={y:0} height={stripPx:0}px");
        var back = new Color(0.30f, 0.30f, 0.30f, 1f);
        try { back = Unity.Call<Color>(handle.bar, "get_color"); back.A = 1f; } catch { }
        var focused = FxFocused();
        if (focused)
        {
            // The pad or the mouse is on the FX timeline (or its window is open): an outline in the theme colour around the track.
            var ah = HankModPack.HankHudMod.Instance?.CurrentLook?.Accent;
            MakeMarker(barTr, new Vector3(gCenterX, y, gZ), HankModPack.HudThemes.Hex(string.IsNullOrEmpty(ah) ? "#FFD23F" : ah), (stripPx + 8f) / gScale, (gWidthPx + 8f) / gScale, true);
        }
        MakeMarker(barTr, new Vector3(gCenterX, y, gZ), back, stripPx / gScale, gWidthPx / gScale, true);
        foreach (var k in keys)
        {
            var f = Frac(k.Frame);
            var isSel = ReferenceEquals(k, sel);
            // The keyframe on the track (a thin tick), then its effects stacked above it: the first of the effects window (Weather) on top, the last one next to the track.
            var onKey = padFocus && isSel && padLevel == 0;
            var accent = HankModPack.HudThemes.Hex(string.IsNullOrEmpty(HankModPack.HankHudMod.Instance?.CurrentLook?.Accent) ? "#FFD23F" : HankModPack.HankHudMod.Instance!.CurrentLook!.Accent);
            MakeMarker(barTr, new Vector3(XAt(f), y, gZ), onKey ? accent : isSel ? new Color(1f, 1f, 1f, 1f) : new Color(0.1f, 0.1f, 0.1f, 1f), stripPx / gScale, Math.Max(stripPx * (onKey ? 0.4f : 0.24f), 3f) / gScale, true);
            var effs = EffectsOf(k.D);
            if (effs.Count == 0) effs.Add(new("none", "", "", "dot", new Color(0.6f, 0.6f, 0.6f, 1f), _ => false));
            var n = effs.Count; var iPx = stripPx * 1.25f;
            // keyframes close to each other: the icons shrink to the room left between them (no more pile of icons hiding each other), and a tall stack of effects is squeezed
            var gapPx = float.MaxValue;
            foreach (var o2 in keys) if (!ReferenceEquals(o2, k)) gapPx = Math.Min(gapPx, Math.Abs(XAt(Frac(o2.Frame)) - XAt(f)));
            if (gapPx < iPx * 1.1f) iPx = Math.Max(stripPx * 0.5f, gapPx * 0.92f);
            var stepPx = Math.Min(iPx * 1.05f, iPx * 6.5f / Math.Max(n, 1));
            for (var idx = 0; idx < n; idx++)
            {
                var fromBottom = n - idx;
                var py = y + stripPx * 0.5f + iPx * 0.62f + (fromBottom - 1) * stepPx;
                var pos = new Vector3(XAt(f), py, gZ);
                if (padFocus && isSel && padLevel == fromBottom) MakeMarker(barTr, pos, accent, (iPx * 1.35f) / gScale, (iPx * 1.35f) / gScale);
                else if (isSel) MakeMarker(barTr, pos, new Color(1f, 1f, 1f, 0.9f), (iPx * 1.15f) / gScale, (iPx * 1.15f) / gScale);
                MakeIcon(barTr, pos, effs[idx].Kind, effs[idx].C, iPx);
            }
        }
        try { MakeFxLabel(barTr, y, stripPx, focused); } catch (Exception e) { LogOnce("fxlabel", e); }
        stripHead = MakeMarker(barTr, new Vector3(XAt(0), y, gZ), new Color(1f, 0.62f, 0.1f, 1f), (stripPx * 1.3f) / gScale, Math.Max(stripPx * 0.14f, 3f) / gScale, true);
        MoveHead(total);
    }

    /// <summary>Moves the game's replay playhead to a frame (the FX timeline's own navigation: works without any game keyframe).</summary>
    int seekPendingTicks; float seekTarget; bool barLogged;
    void LogBarActions(Jibbers.Interop.Game.ProgressBar bar)
    {
        if (barLogged) return; barLogged = true;
        foreach (var (name, del) in new[] { ("ypf", bar.bdzh), ("ypg", bar.bdzi), ("yph", bar.bdzj) })
        {
            try
            {
                if (del == 0) { Log($"TLFX: progress bar action {name}: none"); continue; }
                var mi = Unity.Call(del, "get_Method");
                Log($"TLFX: progress bar action {name}: {(mi == 0 ? "?" : Il2Cpp.ReadString(Unity.Call(mi, "get_Name")))}");
            }
            catch (Exception e) { Log($"TLFX: progress bar action {name}: {e.Message}"); }
        }
    }
    unsafe bool SeekViaBar(float frame)
    {
        try
        {
            var bar = Recorder.Instance.Raw.zuv;
            if (bar.Ptr == 0 || Unity.IsNull(bar.Ptr)) return false;
            LogBarActions(bar);
            // the bar turns the fraction into a frame by rounding down: aim a little after the frame so forward steps land on it (they used to fall back one frame, so only backwards worked)
            var f = Math.Clamp((frame + 0.3f) / Math.Max(fullFrames, 1f), 0f, 1f);
            var del = bar.bdzh;
            if (del == 0) return false;
            var inv = Il2Cpp.ClassOf(del).Methods.FirstOrDefault(m => m.Name == "Invoke" && m.ParameterCount == 1);
            if (inv == null) return false;
            inv.Invoke(del, (nint)(&f));
            try { bar.lrt(f); } catch { }
            return true;
        }
        catch (Exception e) { LogOnce("seekbar", e); return false; }
    }

    /// <summary>Moves the game's replay playhead to a frame (the FX timeline's own navigation: works without any game keyframe). Goes through the game's own progress bar so everything (clothes included) follows; writes the clock directly only if that does not move it.</summary>
    void SeekFrame(float frame)
    {
        try
        {
            var max = Math.Max(TotalFrames() - 1, 0);
            var f = Math.Clamp(frame, 0, max);
            if (seekBarOk && SeekViaBar(f)) { seekTarget = f; seekPendingTicks = 3; curFrame = f; return; }
            SeekDirect(f);
        }
        catch (Exception e) { LogOnce("seek", e); }
    }
    bool seekBarOk = true;
    // Dragging used to ask the game for a full replay seek on every frame (it re-simulates the rider and the clothes each time): at most one per ~90 ms while the mouse moves, the last one is always sent.
    long lastDragSeekMs; float pendingDragSeek = -1; float dragSeekCost = 40f; int dragSeekN; float dragSeekSum, dragSeekMax;
    /// <summary>One drag seek, timed: the pause before the next one grows with what this one cost (a seek of 60 ms = the next one at 180 ms at the earliest), so the game keeps drawing frames while the mouse moves.</summary>
    void TimedDragSeek(float f)
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        SeekFrame(f);
        var ms = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        dragSeekCost = dragSeekCost * 0.5f + ms * 0.5f; dragSeekN++; dragSeekSum += ms; dragSeekMax = Math.Max(dragSeekMax, ms);
        lastDragSeekMs = Environment.TickCount64;
    }
    void SeekDrag(float frame)
    {
        var f = MathF.Round(frame);
        if (MathF.Abs(f - curFrame) < 0.5f && pendingDragSeek < 0) return;
        var now = Environment.TickCount64;
        if (now - lastDragSeekMs < Math.Max(90f, dragSeekCost * 3f)) { pendingDragSeek = f; return; }
        pendingDragSeek = -1; TimedDragSeek(f);
    }
    void FlushDragSeek()
    {
        if (pendingDragSeek >= 0) { var f = pendingDragSeek; pendingDragSeek = -1; TimedDragSeek(f); }
        if (dragSeekN > 0) { Log($"TLFX: drag on the FX timeline: {dragSeekN} seeks, {dragSeekSum / dragSeekN:0.0} ms each on average, {dragSeekMax:0} ms at most"); dragSeekN = 0; dragSeekSum = 0; dragSeekMax = 0; }
    }
    void SeekDirect(float f)
    {
        var rec = Recorder.Instance.Raw;
        var t = f / Math.Max(framesPerUnit, 1f);
        rec.playbackTime = t;
        rec.zvk = (int)MathF.Round(f);
        curFrame = f; playhead = t;
        if (seekLogs++ < 12) Log($"TLFX: FX timeline: playhead written to frame {f:0} (playback time {t:0.000})");
    }
    int seekLogs;

    // The strip is placed in the world space of the game's canvas: converted to screen pixels (the mouse), whatever the canvas mode.
    nint stripCanvas; nint stripCanvasFor;
    (float X, float Y) ToScreen(float wx, float wy)
    {
        if (stripCanvasFor != stripParent)
        {
            stripCanvasFor = stripParent; stripCanvas = 0;
            var t = stripParent;
            for (var i = 0; i < 10 && t != 0 && !Unity.IsNull(t); i++)
            {
                var c = Unity.GetComponent(Unity.Call(t, "get_gameObject"), Unity.Class("UnityEngine.Canvas"));
                if (c != 0) { stripCanvas = c; break; }
                t = Unity.Call(t, "get_parent");
            }
        }
        if (stripCanvas == 0) return (wx, wy);
        try
        {
            if (Unity.Call<int>(stripCanvas, "get_renderMode") == 0) return (wx, wy);   // overlay: world units are pixels
            var cam = Unity.Call(stripCanvas, "get_worldCamera");
            if (cam == 0 || Unity.IsNull(cam)) cam = Unity.MainCamera;
            var v = new Vector3(wx, wy, gZ);
            var sp = Unity.Call<Vector3>(cam, "WorldToScreenPoint", (nint)(&v));
            return (sp.X, sp.Y);
        }
        catch { return (wx, wy); }
    }

    /// <summary>The FX timeline strip on screen: left and right edge (x), centre and half height (y), in mouse pixels.</summary>
    bool StripRect(out float l, out float r, out float cy, out float half)
    {
        l = r = cy = half = 0;
        if (!StripOn || strip.Count == 0 || stripBroken || gWidthPx < 10f || stripParent == 0) return false;
        var y0 = StripCenterY(); var px = StripHeightPx;
        var a = ToScreen(XAt(0), y0); var b = ToScreen(XAt(1), y0); var c = ToScreen(XAt(0), y0 + px);
        l = a.X; r = b.X; cy = a.Y; half = Math.Max(Math.Abs(c.Y - a.Y) * 1.4f, 14f);
        return r - l > 10f;
    }

    /// <summary>The mouse cursor is over the FX timeline strip.</summary>
    bool StripHover()
    {
        try
        {
            if (!StripRect(out var l, out var r, out var cy, out var half)) return false;
            if (!HankModPack.Pointer.Position(out var mx, out var my)) return false;
            return my >= cy - half && my <= cy + half && mx >= l - half && mx <= r + half;
        }
        catch { return false; }
    }

    bool PadAHeld()
    {
        if (Input.GameFocused && !Input.Typing && (Input.IsDown(Key.Enter) || Input.IsDown(Key.LeftControl))) return true;   // Enter / Ctrl = A held
        for (var slot = 0; slot < 4; slot++) { var pad = Gamepad.Read(slot); if (pad.Connected && (pad.Buttons & PadButton.A) != 0) return true; }
        return false;
    }

    /// <summary>Moves an effect keyframe to another frame (not onto another keyframe); the playhead follows it.</summary>
    int moveLogs;
    void MoveKey(FxKey k, int frame)
    {
        var max = Math.Max(TotalFrames() - 1, 0);
        frame = Math.Clamp(frame, 0, max);
        if (frame == k.Frame || keys.Any(o => o != k && o.Frame == frame)) return;
        k.Frame = frame; dirty = true; SyncKeyframes();
        if (moveLogs++ < 10) Log($"TLFX: effect keyframe moved to frame {frame}");
        SeekDrag(frame);
    }

    /// <summary>The previous (-1) / next (+1) effect keyframe: the playhead goes there, which selects it.</summary>
    void JumpKeyframe(int dir)
    {
        if (keys.Count == 0) return;
        var here = curFrame;
        FxKey? pick = null;
        foreach (var k in keys)
        {
            if (dir > 0 && k.Frame > here + 1.5f && (pick == null || k.Frame < pick.Frame)) pick = k;
            if (dir < 0 && k.Frame < here - 1.5f && (pick == null || k.Frame > pick.Frame)) pick = k;
        }
        pick ??= dir > 0 ? keys.OrderBy(k => k.Frame).First() : keys.OrderBy(k => k.Frame).Last();
        SeekFrame(pick.Frame);
    }

    int clickLogs;
    /// <summary>The mouse on the FX timeline: a click on a keyframe icon goes to it (and opens the effects window), a click or a drag elsewhere on the strip scrubs, holding on a keyframe moves it.</summary>
    void StripPointer()
    {
        if (!StripRect(out var l, out var r, out var cy, out var half)) { stripScrub = false; dragKey = null; return; }
        if (pendingDragSeek >= 0 && Environment.TickCount64 - lastDragSeekMs >= 90) FlushDragSeek();
        if (!HankModPack.Pointer.Position(out var mx, out var my)) return;
        float XOf(float frame) => l + Frac(frame) * (r - l);
        var inside = my >= cy - half && my <= cy + half && mx >= l - half && mx <= r + half;
        var down = HankModPack.Pointer.Down(0);
        if (down && clickLogs++ < 8) Log($"TLFX: click at ({mx:0},{my:0}); FX timeline on screen x {l:0}..{r:0}, y {cy - half:0}..{cy + half:0}: {(inside ? "inside" : "outside")}");
        if (down && inside)
        {
            stripScrub = true;
            FxKey? hit = null; var bd = float.MaxValue;
            foreach (var k in keys) { var d = Math.Abs(XOf(k.Frame) - mx); if (d < half && d < bd) { bd = d; hit = k; } }
            if (hit != null)
            {
                SeekFrame(hit.Frame);
                if (!fxOpen)
                {
                    // the window opens on the keyframe that was clicked, on the tab of its (last listed) effect, like Cross on the pad does
                    var ce = EffectsOf(hit.D) is { Count: > 0 } el ? el[el.Count - 1] : null;
                    fxWantTab = ce?.Tab ?? "Keyframes settings"; fxWantSub = ce?.Sub;
                    if (fxWantTab == "Lights" && fxWantSub == "Drone Light") { fxWantTab = "Drone"; fxWantSub = ""; }
                    fxStandaloneReq = true;
                }
                stripScrub = false;
                dragKey = hit; dragFromX = mx;   // held on it: it follows the mouse
                Log($"TLFX: mouse down on the effect keyframe at frame {hit.Frame}: drag to move it");
                return;
            }
        }
        if (dragKey != null)
        {
            if (!HankModPack.Pointer.Held(0)) { dragKey = null; FlushDragSeek(); return; }
            if (Math.Abs(mx - dragFromX) > 4f || dragFromX < 0) { dragFromX = -1; MoveKey(dragKey, (int)MathF.Round(Math.Clamp((mx - l) / (r - l), 0f, 1f) * fullFrames)); }
            return;
        }
        if (stripScrub)
        {
            if (!HankModPack.Pointer.Held(0)) { stripScrub = false; FlushDragSeek(); return; }
            SeekDrag(Math.Clamp((mx - l) / (r - l), 0f, 1f) * fullFrames);
        }
    }

    /// <summary>Keeps the playhead of the FX timeline on the game's playhead.</summary>
    void MoveHead(int total)
    {
        if (stripHead == 0 || Unity.IsNull(stripHead)) return;
        var f = Frac(curFrame);
        var p = new Vector3(XAt(f), StripCenterY(), gZ);
        Unity.Call(Unity.Transform(stripHead), "set_position", (nint)(&p));
    }
}
