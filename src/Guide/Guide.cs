using Jibbers.Sdk;
using Jibbers.Sdk.Game;
using JoinSpawn;
using EnvManager = Jibbers.Sdk.Game.Env.Manager;

namespace HankModPack;

/// <summary>
/// The step by step guide: a pop-up window that explains the quick menu, its settings and the replay editor.
/// It opens by itself the first time (when a game starts, and when a replay is opened), Cross / A goes to the next step,
/// Circle / B to the previous one, Start quits. It can be opened again from the quick menu (Settings > Guide) and,
/// for the replay editor, from a replay (L3 + R3 together, or H on the keyboard).
/// </summary>
internal static class Guide
{
    internal enum Kind { None, Main, Replay }
    static string Revision => ModUpdater.Version;   // the guide opens again after every update (a new version number)

    sealed record Step(string Title, string[] Lines, string Wait = "");

    static readonly Step[] MainSteps =
    {
        new("Language / Langue", new string[0]),
        new("Welcome to Hank Mod Pack", new[]
        {
            "A very short guide (1 minute).",
            "Use the buttons shown at the bottom.",
        }),
        new("The quick menu", new[]
        {
            "{DpadDown}Hold it while you play: the quick menu",
            "opens on the left. Keep it held and press the",
            "button of a line.",
            "{A}This window hides: open it now.",
        }, "menu"),
        new("Quick Actions", new[]
        {
            "{DpadDown}Held  {B}Quick Actions",
            "One command for each button of the pad.",
            "Press a button: it runs its command.",
            "Press a \"not assigned\" button: choose a command.",
            "Hold a button: change its command.",
        }),
        new("Player spawn", new[]
        {
            "{DpadDown}Held  {X}Spawn menu",
            "Pick a player to respawn next to them.",
            "{DpadUp}Respawns you again at that player, but only",
            "after you have already respawned on them once.",
        }),
        new("Settings", new[]
        {
            "{DpadDown}Held  {Start}Settings",
            "{A}Camera settings: POV, Follow cam, Drone.",
            "{X}Binds and buttons: change any button or key.",
            "{RB}Theme: the look of the windows and HUD.",
        }),
        new("That's all", new[]
        {
            "To read it again:",
            "{DpadDown}Hold  {Start}Press  {Y}Then Guide",
            "The replay editor has its own guide, shown",
            "the first time you open a replay.",
        }),
    };

    static readonly Step[] ReplaySteps =
    {
        new("Replay editor guide", new[]
        {
            "Effects of the replay (weather, lights, camera and more),",
            "animated with effect keyframes.",
        }),
        new("The FX timeline", new[]
        {
            "Above the game's window, a second timeline holds",
            "your effect keyframes. Same playhead; values",
            "glide between two keyframes.",
        }),
        new("Add an effect keyframe", new[]
        {
            "With the pad:",
            "{LB}{RB}Together: the FX timeline  {X}Add",
            "Mouse: click the FX timeline, or move a slider",
            "in a game keyframe panel.",
            "The effects window opens: pick a tab, set values.",
        }),
        new("The effects window", new[]
        {
            "{DpadUp}{DpadDown}Choose  {DpadLeft}{DpadRight}Change  {LT}Bigger steps",
            "{A}Open  {B}Back  {X}Add  {Y}Delete",
            "{LB}{RB}Tab  {RT}Open it from a game keyframe panel",
            "Sliders and on / off lines all work the same way.",
        }),
        new("Lights", new[]
        {
            "Map Lights: the lights of the map.",
            "Head Lamp: a lamp on the rider's head.",
            "Cam Lamp: a lamp on the camera.",
            "Free Light: a light placed where you want.",
            "Drone Light: a light flying around the rider.",
        }),
        new("The FX timeline: moving", new[]
        {
            "Mouse: click / drag to scrub, drag a keyframe.",
            "{DpadLeft}{DpadRight}Scrub  {LB}{RB}Keyframes  {Y}Delete",
            "{DpadUp}{DpadDown}Pick an effect  {A}Hold + left / right: move",
            "Clear Effects Keyframes (replay menu) removes all.",
        }),
        new("That's all", new[]
        {
            "Read it again: {L3}{R3}Both together (or H)",
        }),
    };


    static readonly Step[] FrMain =
    {
        new("Language / Langue", new string[0]),
        new("Bienvenue dans Hank Mod Pack", new[]
        {
            "Un guide très court (1 minute).",
            "Utilise les boutons affichés en bas.",
        }),
        new("Le quick menu", new[]
        {
            "{DpadDown}Maintiens-le pendant que tu joues : le",
            "quick menu s'ouvre à gauche. Garde-le maintenu et",
            "appuie sur le bouton d'une ligne.",
            "{A}Cette fenêtre se cache : ouvre-le maintenant.",
        }, "menu"),
        new("Quick Actions", new[]
        {
            "{DpadDown}Maintenu  {B}Quick Actions",
            "Une commande pour chaque bouton de la manette.",
            "Appuie sur un bouton : il lance sa commande.",
            "Un bouton \"not assigned\" : choisis une commande.",
            "Maintiens un bouton : change sa commande.",
        }),
        new("Player spawn", new[]
        {
            "{DpadDown}Maintenu  {X}Spawn menu",
            "Choisis un joueur pour réapparaître à côté de lui.",
            "{DpadUp}Te refait réapparaître sur ce joueur, mais",
            "seulement après être déjà réapparu sur lui.",
        }),
        new("Settings", new[]
        {
            "{DpadDown}Maintenu  {Start}Settings",
            "{A}Camera settings : POV, Follow cam, Drone.",
            "{X}Binds and buttons : change tout bouton ou touche.",
            "{RB}Theme : l'apparence des fenêtres et du HUD.",
        }),
        new("C'est tout", new[]
        {
            "Pour le relire :",
            "{DpadDown}Maintiens  {Start}Appuie  {Y}Puis Guide",
            "Le replay editor a son propre guide, affiché",
            "la première fois que tu ouvres un replay.",
        }),
    };

    static readonly Step[] FrReplay =
    {
        new("Guide du replay editor", new[]
        {
            "Les effets du replay (météo, lumières, caméra et plus),",
            "animés avec des keyframes d'effet.",
        }),
        new("La timeline FX", new[]
        {
            "Au-dessus de la fenêtre du jeu, une seconde timeline",
            "contient tes keyframes d'effet. Même curseur ; les",
            "valeurs glissent entre deux keyframes.",
        }),
        new("Ajouter une keyframe d'effet", new[]
        {
            "Avec la manette :",
            "{LB}{RB}Ensemble : timeline FX  {X}Ajouter",
            "Souris : clique sur la timeline FX, ou bouge un curseur",
            "dans un panneau de keyframe du jeu.",
            "La fenêtre d'effets s'ouvre : choisis un onglet.",
        }),
        new("La fenêtre d'effets", new[]
        {
            "{DpadUp}{DpadDown}Choisir  {DpadLeft}{DpadRight}Changer  {LT}Grands pas",
            "{A}Ouvrir  {B}Retour  {X}Ajouter  {Y}Supprimer",
            "{LB}{RB}Onglet  {RT}Ouvrir depuis un panneau du jeu",
            "Les curseurs et les lignes on / off marchent tous pareil.",
        }),
        new("Lumières", new[]
        {
            "Map Lights : les lumières de la map.",
            "Head Lamp : une lampe sur la tête du rider.",
            "Cam Lamp : une lampe sur la caméra.",
            "Free Light : une lumière placée où tu veux.",
            "Drone Light : une lumière qui vole autour du rider.",
        }),
        new("Se déplacer sur la timeline FX", new[]
        {
            "Souris : clique / glisse pour défiler, glisse une keyframe.",
            "{DpadLeft}{DpadRight}Défiler  {LB}{RB}Keyframes  {Y}Supprimer",
            "{DpadUp}{DpadDown}Choisir un effet  {A}Maintenir + gauche / droite : le déplacer",
            "Clear Effects Keyframes (menu du replay) les supprime toutes.",
        }),
        new("C'est tout", new[]
        {
            "Pour relire le guide :",
            "{L3}{R3}Ensemble (ou H au clavier)",
        }),
    };

    static bool french;
    static Step[] StepsOf(Kind k) => k == Kind.Main ? (french ? FrMain : MainSteps) : (french ? FrReplay : ReplaySteps);

    static Kind active; static int index; static string waiting = "";
    static QuickMenuOverlay? view;
    static RewiredMute? mute; static bool muted;
    static bool mainSeen, replaySeen, loaded;
    static long riderSince, replaySince;
    static PadButton prevPad; static bool prevEnter, prevBack, prevDel, prevH;
    static string File_ => Path.Combine(PackFiles.Dir, "guide.txt");

    static void Load()
    {
        loaded = true;
        try
        {
            if (!File.Exists(File_)) return;
            foreach (var line in File.ReadAllLines(File_))
            {
                if (line.Trim() == "main=" + Revision) mainSeen = true;
                if (line.Trim() == "replay=" + Revision) replaySeen = true;
                if (line.Trim() == "lang=fr") french = true;
            }
        }
        catch { }
    }

    static void Save()
    {
        try { Directory.CreateDirectory(PackFiles.Dir); File.WriteAllLines(File_, new[] { mainSeen ? "main=" + Revision : "main=", replaySeen ? "replay=" + Revision : "replay=", french ? "lang=fr" : "lang=en" }); } catch { }
    }

    /// <summary>Opens the guide of the place the player is in: the replay guide in a replay, the main guide otherwise.</summary>
    internal static void Start(Kind? which = null)
    {
        var kind = which ?? (CameraOwnership.InReplay ? Kind.Replay : Kind.Main);
        active = kind; index = 0; waiting = "";
    }

    internal static bool Active => active != Kind.None;

    static void Stop(bool seen)
    {
        if (seen)
        {
            if (active == Kind.Main) mainSeen = true;
            if (active == Kind.Replay) replaySeen = true;
            Save();
        }
        active = Kind.None;
        try { view?.Hide(); } catch { }
        SetMute(false);
    }

    static void SetMute(bool on)
    {
        if (on == muted) return;
        try { mute ??= new RewiredMute(); if (on) mute.Mute(CameraOwnership.InReplay); else mute.Restore(); muted = on; } catch { muted = on; }
    }

    internal static void SceneChanged() { ShowHint(false); riderSince = 0; replaySince = 0; if (active != Kind.None) Stop(false); }

    static long lastFollow; static bool padPresent;
    // The follow camera's update only runs while a rider is in a game: that is how "in a game" is known.
    static bool WaitDone(string state) =>
        waiting == "menu" ? state.Length > 0 : waiting == "camera" ? state.StartsWith("camera") : waiting.StartsWith("tab:") ? state == "camera:" + waiting[4..] : state == waiting;

    static bool InGame() => !CameraOwnership.InReplay && lastFollow != 0 && Environment.TickCount64 - lastFollow < 700;

    /// <summary>Every frame, on the main thread.</summary>
    internal static void Tick()
    {
        if (!loaded) Load();
        var now = Environment.TickCount64;
        var inReplay = CameraOwnership.InReplay;

        // The pad and the keyboard: edges.
        PadButton held = 0; var anyPad = false;
        for (var slot = 0; slot < 4; slot++) { var pad = Gamepad.Read(slot); if (pad.Connected) { held |= pad.Buttons; anyPad = true; } }
        padPresent = anyPad;
        var focus = Input.GameFocused && !Input.Typing;
        bool Down(Key k) => focus && Input.IsDown(k);
        var enter = Down(Key.Enter); var back = Down(Key.Backspace); var del = Down(Key.End); var h = Down(Key.H);
        var quickMenu = held.HasFlag(PadButton.DpadDown);   // D-pad down held = the quick menu: its buttons are not the guide's
        bool Edge(PadButton b) => !quickMenu && held.HasFlag(b) && !prevPad.HasFlag(b);
        var next = Edge(PadButton.A) || enter && !prevEnter;
        var langL = Edge(PadButton.LeftShoulder); var langR = Edge(PadButton.RightShoulder);
        var prev = Edge(PadButton.B) || back && !prevBack;
        var quit = Edge(PadButton.Start) || del && !prevDel;
        var both = held.HasFlag(PadButton.LeftStick) && held.HasFlag(PadButton.RightStick) && (!prevPad.HasFlag(PadButton.LeftStick) || !prevPad.HasFlag(PadButton.RightStick));
        var helpKey = h && !prevH;
        prevPad = held; prevEnter = enter; prevBack = back; prevDel = del; prevH = h;

        // Opening: the first time, and from the replay shortcut.
        if (active == Kind.None)
        {
            if (inReplay)
            {
                riderSince = 0;
                if (replaySince == 0) replaySince = now;
                if (both || helpKey) { Start(Kind.Replay); }
                else if (!replaySeen && now - replaySince > 2500) Start(Kind.Replay);
            }
            else
            {
                replaySince = 0;
                if (InGame()) { if (riderSince == 0) riderSince = now; if (!mainSeen && now - riderSince > 4000) Start(Kind.Main); }
                else riderSince = 0;
            }
            ShowHint(active == Kind.None && inReplay);
            if (active == Kind.None) return;
        }
        else ShowHint(false);
        // The guide of the other place is closed (not counted as seen).
        if (active == Kind.Replay && !inReplay || active == Kind.Main && inReplay) { Stop(false); return; }

        var steps = StepsOf(active);
        if (quit) { Stop(true); return; }
        if (waiting.Length > 0)
        {
            // The window is hidden while the player does the asked action; the next step opens once it is done.
            var state = LookAroundMod.GuideState();
            if (WaitDone(state)) { waiting = ""; index++; if (index >= steps.Length) { Stop(true); return; } }
            else { try { view?.Hide(); } catch { } SetMute(false); return; }
        }
        else if (next && steps[Math.Clamp(index, 0, steps.Length - 1)].Wait is { Length: > 0 } w) { waiting = w; return; }
        else if (next) { index++; if (index >= steps.Length) { Stop(true); return; } }
        else if (prev && index > 0) index--;

        SetMute(true);
        var st = steps[Math.Clamp(index, 0, steps.Length - 1)];
        var rows = new List<QuickMenuOverlay.Row>();
        var langStep = active == Kind.Main && index == 0;
        if (langStep && (langL || langR)) { french = langR; Save(); }
        rows.Add(new(PadBtn.A, st.Title, "", false, true, HasIcon: false));
        if (langStep)
        {
            rows.Add(new(PadBtn.LB, "English", french ? "" : "OK", !french, !french));
            rows.Add(new(PadBtn.RB, "Français", french ? "OK" : "", french, french));
            rows.Add(new(PadBtn.A, "The rest of the mods stays in English.", "", false, false, HasIcon: false, Small: true));
        }
        foreach (var line in st.Lines) rows.Add(LineRow(line));
        rows.Add(new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: french ? new[] { (PadBtn.A, "suivant"), (PadBtn.B, "retour"), (PadBtn.Start, "quitter") } : new[] { (PadBtn.A, "next"), (PadBtn.B, "back"), (PadBtn.Start, "quit") }));
        if (!padPresent) rows.Add(new(PadBtn.A, french ? "Clavier : Entrée suivant - Retour arrière retour - Fin quitter" : "Keyboard: Enter next - Backspace back - End quit", "", false, false, HasIcon: false, Small: true));
        view ??= new QuickMenuOverlay();
        view.RightSide = true; view.Compact = false;
        var units = 66f + 14f + 62f + (rows.Count - 1) * 40f;
        var percent = Math.Min(75f, 78000f / units);
        view.Show($"GUIDE  {index + 1} / {steps.Length}", rows, LookAroundMod.GuideStyle(), percent, 100, HankHudMod.Instance?.CurrentLook, 700);
    }

    static QuickMenuOverlay? hint; static bool hintOn;
    /// <summary>A small reminder at the bottom left of a replay: the guide can be opened again.</summary>
    static void ShowHint(bool on)
    {
        if (!on) { if (hintOn) { try { hint?.Hide(); } catch { } hintOn = false; } return; }
        hint ??= new QuickMenuOverlay();
        hint.RightSide = false; hint.Compact = true;
        var row = padPresent
            ? new QuickMenuOverlay.Row(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.L3, ""), (PadBtn.R3, "guide") })
            : new QuickMenuOverlay.Row(PadBtn.A, "H : guide", "", false, false, HasIcon: false, Small: true);
        hint.Show("GUIDE", new List<QuickMenuOverlay.Row> { row }, LookAroundMod.GuideStyle(), 70, 100, HankHudMod.Instance?.CurrentLook, 300);
        hintOn = true;
    }

    /// <summary>A line with button tokens ({A}, {DpadDown}...) becomes a row of button pictures: each picture is followed by the text up to the next one.</summary>
    static QuickMenuOverlay.Row LineRow(string line)
    {
        if (!line.Contains('{')) return new(PadBtn.A, line.Length == 0 ? " " : line, "", false, false, HasIcon: false, Small: true);
        var items = new List<(PadBtn, string)>();
        var lead = "";
        var pos = 0;
        PadBtn? cur = null;
        while (pos < line.Length)
        {
            var open = line.IndexOf('{', pos);
            var text = open < 0 ? line[pos..] : line[pos..open];
            if (cur is { } c) items.Add((c, text.Trim())); else lead += text;
            if (open < 0) break;
            var close = line.IndexOf('}', open);
            cur = Enum.TryParse<PadBtn>(line[(open + 1)..close], out var b) ? b : PadBtn.A;
            pos = close + 1;
        }
        // Text before the first picture ("With ... held:") goes in front of the first label.
        if (lead.Trim().Length > 0 && items.Count > 0) items[0] = (items[0].Item1, lead.Trim() + " " + items[0].Item2);
        return new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: items);
    }

    internal static void Hook(object owner)
    {
        CameraCallbacks.Follow.Register(new(owner, () => true, _ => { if (!CameraOwnership.InReplay) { lastFollow = Environment.TickCount64; } }, null, LogOnce, 50));
        EnvManager.UpdateMethod.Before((_, _) => Run());
        Jibbers.Sdk.Game.Event.ChangeScene.Subscribe(_ => { lastFollow = 0; SceneChanged(); });
    }
    static void Run() { try { Tick(); } catch (Exception e) { LogOnce(e); } }
    static bool logged;
    static void LogOnce(Exception e) { if (logged) return; logged = true; try { Console.WriteLine("guide: " + e); } catch { } }
}
