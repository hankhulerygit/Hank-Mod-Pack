using Jibbers.Sdk;
using Store = global::HankModPack.CustomObjectsStore;

namespace HankModPack;

/// <summary>
/// Quick Menu > Settings > Custom objects: L1 / R1 change the folder, L2 / R2 the object, Cross takes it in hand (the camera goes free: Drone),
/// B / Options / Esc closes. In hand, the object is placed like the game's own ones (see CustomObjectsStore.CarryTick).
/// </summary>
public sealed unsafe partial class LookAroundMod
{
    bool custOpen, custInit, custMuted, custLt, custRt, custHand, custHandMuted;
    PadButton custPrev;
    int custCat, custObj;
    HashSet<Key> custKeysPrev = new();

    // ---- the mouse in these windows: the cursor is shown while one is open, a click on a row does what the pad does
    bool custPtrOn;
    void PtrShow() { if (!custPtrOn) { custPtrOn = true; global::HankModPack.Pointer.Show(); } }
    void PtrOff() { if (custPtrOn) { custPtrOn = false; global::HankModPack.Pointer.Restore(); } }
    (int Row, float Fx, float Bar)? PtrHit() { PtrShow(); return global::HankModPack.Pointer.Position(out var mx, out var my) && global::HankModPack.Pointer.Down(0) ? overlay.HitTest(mx, my) : null; }
    int WheelOver() => global::HankModPack.Pointer.Position(out var wx, out var wy) && overlay.Over(wx, wy) ? global::HankModPack.Pointer.Scroll() : 0;
    int mouseRow = -1; long mouseSince, mouseNext;

    int pkCat, pkObj; bool pkYPrev; PadButton pkPrev; bool pkInit;
    /// <summary>D-pad down + Triangle: straight into the placer (free camera, the first object in hand as a live preview).</summary>
    void OpenCustom()
    {
        if (global::HankModPack.CustomObjectsStore.Online) { Log("custom objects: blocked, other players are in the session (multiplayer crashes the game)"); return; }
        Log("custom objects: placer open");
        global::HankModPack.CustomObjectsStore.Init(m => Log(m));
        menuOpen = false; lingerEnd = 0; pendingAct = null; highlight = null; ReleaseSticky();
        overlay.Hide();
        Stop("custom");
        needRelease = true;
        var cats = global::HankModPack.CustomObjectsStore.Categories().Where(c => global::HankModPack.CustomObjectsStore.Objects(c).Count > 0).ToList();
        if (cats.Count == 0) { Log("custom objects: nothing in 'Hank Mod Pack/Custom Objects'"); return; }
        pkCat = 0; pkObj = 0; pkInit = false;   // always opens on the Winch folder, the winch first
        global::HankModPack.CustomObjectsStore.PickUp(cats[pkCat], global::HankModPack.CustomObjectsStore.Objects(cats[pkCat])[0]);
        global::HankModPack.CustomObjectsStore.PickerMode = false;   // Cross places, as before; Triangle opens the object list
    }

    void CloseCustom()
    {
        if (!custOpen) return;
        custOpen = false; PtrOff();
        overlay.Hide();
        if (custMuted) { try { mute.Restore(); } catch { } custMuted = false; }
        needRelease = true;
        Log("custom objects window: closed");
    }

    /// <summary>Every frame while an object is in hand: the placer's controls, and a small help window.</summary>
    void CustomHandTick(Pads pad)
    {
        Dbg.T("CustomHandTick");
        PtrOff();
        var carrying = global::HankModPack.CustomObjectsStore.Active;
        if (!carrying) { global::HankModPack.CustomObjectsStore.BannerHide(); if (custHand) { custHand = false; overlay.Hide(); overlay.RightSide = false; } if (custHandMuted) { try { mute.Restore(); } catch { } custHandMuted = false; } return; }
        if (!custHandMuted) { try { mute.Mute(); custHandMuted = true; } catch (Exception e) { Once("cust-hmute", e); } }   // the player does not move while the camera flies
        try { global::HankModPack.CustomObjectsStore.CarryTick(); } catch (Exception e) { Once("cust-carry", e); }
        if (!global::HankModPack.CustomObjectsStore.Active) { global::HankModPack.CustomObjectsStore.BannerHide(); custHand = false; overlay.Hide(); overlay.RightSide = false; if (custHandMuted) { try { mute.Restore(); } catch { } custHandMuted = false; } return; }
        if (global::HankModPack.CustomObjectsStore.EditNow) { global::HankModPack.CustomObjectsStore.EditNow = false; if (global::HankModPack.CustomObjectsStore.Sel != null) { global::HankModPack.CustomObjectsStore.BannerHide(); OpenCustomEdit(); return; } }
        custHand = true; global::HankModPack.CustomObjectsStore.BannerTick();
        // Triangle = pick another object (the D-pad then changes folder and object, the one in hand is the preview)
        if (!pkInit) { pkPrev = pad.Buttons; pkInit = true; }
        var pe = pad.Buttons & ~pkPrev; pkPrev = pad.Buttons;
        if ((pe & PadButton.Y) != 0) { Store.PickerMode = !Store.PickerMode; }
        if ((pe & PadButton.RightStick) != 0) { global::HankModPack.CustomObjectsStore.BannerHide(); OpenLayouts(); return; }
        {
            var cats = Store.Categories().Where(c => Store.Objects(c).Count > 0).ToList();
            if (cats.Count > 0)
            {
                pkCat = Math.Clamp(pkCat, 0, cats.Count - 1);
                var objs = Store.Objects(cats[pkCat]);
                int os = 0;
                if (Store.PickerMode)
                {
                    os = ((pe & PadButton.DpadDown) != 0 ? 1 : 0) - ((pe & PadButton.DpadUp) != 0 ? 1 : 0);
                    var fs = ((pe & PadButton.DpadRight) != 0 ? 1 : 0) - ((pe & PadButton.DpadLeft) != 0 ? 1 : 0);   // left / right = the other folder
                    if (fs != 0) { pkCat = ((pkCat + fs) % cats.Count + cats.Count) % cats.Count; pkObj = 0; objs = Store.Objects(cats[pkCat]); Store.SwapInHand(cats[pkCat], objs[0]); }
                }
                if (os != 0) { pkObj = ((pkObj + os) % objs.Count + objs.Count) % objs.Count; Store.SwapInHand(cats[pkCat], objs[pkObj]); }
                pkObj = Math.Clamp(pkObj, 0, objs.Count - 1);
                if (Store.PickerMode && (pe & PadButton.A) != 0) Store.PickerMode = false;
            }
        }
        var inHand = global::HankModPack.CustomObjectsStore.Carrying != null;
        var rows = new List<QuickMenuOverlay.Row>
        {
            new(PadBtn.A, "Move cam", "", false, false, HasIcon: false, Value: "{LS}"),
            new(PadBtn.L3, "Hold: move cam faster", "", false, false),
            new(PadBtn.A, "Rotate cam", "", false, false, HasIcon: false, Value: "{RS}"),
            new(PadBtn.A, "Cam up / down", "", false, false, HasIcon: false, Value: "{R1} / {L1}"),
            new(PadBtn.A, "Place", "", false, false),
            new(PadBtn.A, "Yaw / height", "", false, false, HasIcon: false, Value: "hold {L2} + {LS}"),
            new(PadBtn.A, "Pitch / roll", "", false, false, HasIcon: false, Value: "{DPAD}"),
            new(PadBtn.A, "Scale", "", false, false, HasIcon: false, Value: "hold {L2} + {DPAD}"),
            new(PadBtn.RT, "Edit aimed", "", false, false),
            new(PadBtn.B, "Delete aimed", "", false, false),
            new(PadBtn.X, "Done", "", false, false),
            new(PadBtn.R3, "Save / load layouts, delete all", "", false, false),
            new(PadBtn.Y, Store.PickerMode ? "Object list" : "Choose another object", "", false, Store.PickerMode, Value: Store.PickerMode ? "{DPAD} {A}" : ""),
        };
        if (Store.PickerMode)
        {
            var cats2 = Store.Categories().Where(c => Store.Objects(c).Count > 0).ToList();
            if (cats2.Count > 0)
            {
                var all = Store.Objects(cats2[Math.Clamp(pkCat, 0, cats2.Count - 1)]); var sel = Math.Clamp(pkObj, 0, all.Count - 1);
                var nObj = QuickMenuOverlay.FitRows(MenuScale * 0.8f, true, 3, 9, 30) - 11;   // the hint rows above (controls) take their place
                nObj = Math.Max(9, nObj);
                var first = Math.Clamp(sel - nObj / 2, 0, Math.Max(0, all.Count - nObj));
                for (var k = Math.Min(all.Count, first + nObj) - 1; k >= first; k--) rows.Insert(0, new(PadBtn.A, (k == sel ? "> " : "   ") + all[k], "", false, k == sel, HasIcon: false));
                rows.Insert(0, new(PadBtn.A, "Folder: \u25C4 " + cats2[Math.Clamp(pkCat, 0, cats2.Count - 1)] + " \u25BA", "", false, false, HasIcon: false, Small: false, Value: "{LEFT} / {RIGHT}"));
            }
        }
        overlay.RightSide = true;
        overlay.Show("OBJECT CONTROLS", rows, CurrentStyle(), MenuScale * 0.8f, MenuOpacity, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook));
    }

    void CustomTick(Pads pad, long now)
    {
        var keys = KeysDown();
        if (!custInit) { custPrev = pad.Buttons; custKeysPrev = keys; custInit = true; }
        var edges = pad.Buttons & ~custPrev;
        var fresh = keys.Where(k => !custKeysPrev.Contains(k)).ToList();
        custPrev = pad.Buttons; custKeysPrev = keys;
        bool Hit(PadButton b) => (edges & b) != 0;
        if (Hit(PadButton.B) || Hit(PadButton.Start) || Hit(PadButton.Back) || fresh.Contains(Key.Escape)) { CloseCustom(); return; }

        var cats = global::HankModPack.CustomObjectsStore.Categories().Where(c => global::HankModPack.CustomObjectsStore.Objects(c).Count > 0).ToList();
        if (cats.Count == 0)
        {
            overlay.Show("CUSTOM OBJECTS", new List<QuickMenuOverlay.Row> { new(PadBtn.A, "No object found in 'Hank Mod Pack/Custom Objects'", "", false, true, HasIcon: false) }, CurrentStyle(), MenuScale, MenuOpacity, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook));
            return;
        }
        var mh = PtrHit();
        var cstep = (Hit(PadButton.DpadRight) || Hit(PadButton.RightShoulder) || fresh.Contains(Key.Right) ? 1 : 0) - (Hit(PadButton.DpadLeft) || Hit(PadButton.LeftShoulder) || fresh.Contains(Key.Left) ? 1 : 0);
        if (mh is { Row: 0 }) cstep = -1; else if (mh is { Row: 1 }) cstep = 1; else if (mh is { Row: 2 } mf) cstep = mf.Fx < 0.5f ? -1 : 1;
        if (cstep != 0) { custCat = ((custCat + cstep) % cats.Count + cats.Count) % cats.Count; custObj = 0; }
        custCat = Math.Clamp(custCat, 0, cats.Count - 1);
        var cat = cats[custCat];
        var objs = global::HankModPack.CustomObjectsStore.Objects(cat);
        var lt = pad.LT > 0.5f; var rt = pad.RT > 0.5f;
        var ostep = (Hit(PadButton.DpadDown) || rt && !custRt || fresh.Contains(Key.Down) ? 1 : 0) - (Hit(PadButton.DpadUp) || lt && !custLt || fresh.Contains(Key.Up) ? 1 : 0);
        custLt = lt; custRt = rt;
        var wheel = WheelOver(); if (wheel != 0) ostep = -wheel;
        if (mh is { Row: 3 }) ostep = -1; else if (mh is { Row: 4 }) ostep = 1; else if (mh is { Row: 5 } mo) ostep = mo.Fx < 0.5f ? -1 : 1;
        if (ostep != 0) custObj = ((custObj + ostep) % objs.Count + objs.Count) % objs.Count;
        custObj = Math.Clamp(custObj, 0, objs.Count - 1);
        var obj = objs[custObj];

        if (Hit(PadButton.A) || fresh.Contains(Key.Enter) || mh is { Row: 6 })
        {
            CloseCustom();
            global::HankModPack.CustomObjectsStore.PickUp(cat, obj);
            Log($"custom objects: '{cat}/{obj}' in hand");
            return;
        }
        string N(int d) => objs[((custObj + d) % objs.Count + objs.Count) % objs.Count];
        var rows = new List<QuickMenuOverlay.Row>
        {
            new(PadBtn.LB, "Previous folder: " + cats[((custCat - 1) % cats.Count + cats.Count) % cats.Count], "", false, false),
            new(PadBtn.RB, "Next folder: " + cats[(custCat + 1) % cats.Count], "", false, false),
            new(PadBtn.A, "Folder: " + cat + $" ({objs.Count})", "", false, true, HasIcon: false),
            new(PadBtn.LT, "Previous: " + N(-1), "", false, false),
            new(PadBtn.RT, "Next: " + N(1), "", false, false),
            new(PadBtn.A, "Object: " + obj, "", false, true, HasIcon: false),
            new(PadBtn.A, "Take it in hand (free camera)", "", false, false),
            new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.B, "close") }),
        };
        overlay.Show("CUSTOM OBJECTS", rows, CurrentStyle(), MenuScale, MenuOpacity, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook));
    }

    // ---- the edit window of a placed object (R2 on the aimed one): model, size and light, like the replay editor's lights
    int custFirst, custShown = 10; int custRowDir; long custRowNext; int attachPick; bool custEdit; int custRow, custPreset; float custRepeat; PadButton custEditPrev; bool custEditInit;
    void OpenCustomEdit() { Store.StashHand(); overlay.RightSide = false; custEdit = true; global::HankModPack.CustomObjectsStore.EditShown = true; custTab = 0; custRow = 0; custEditInit = false; custRepeat = 0; Log("custom objects: edit window"); }

    sealed record ERow(string L, string V, Action<int, float>? Adj, Action? Press);
    float cpYaw; (float, float) cpBlink; string cpSrc = ""; float cpSize = 1; bool cpHidden; (bool, bool, int, float, float, float, float, float, float, float, int, float, float, float, float, int) cpLight;
    int custHeldDir; long custHeldSince, custNextRep; int custTab;
    /// <summary>The "Collision" tab of the edit window: what the object does to the rider (nothing, an object, a rail, a box) and its boxes.</summary>
    List<ERow> CollisionRows(global::HankModPack.CustomInstance o)
    {
        var names = global::HankModPack.ObjectCollision.TypeNames; var C = global::HankModPack.ObjectCollision.Prepare;
        void SetType(int t)
        {
            var old = o.ColType; o.ColType = ((t % 4) + 4) % 4; if (o.ColType != 0) o.ColShow = true;
            // an object is made of the boxes found from its shape; a rail or a box starts as one box around the model
            if (o.ColType == 1 && old != 1) o.ColBoxes.Clear();
            else if ((o.ColType == 2 || o.ColType == 3) && old == 1) o.ColBoxes.Clear();
            C(o);
        }
        var r = new List<ERow>
        {
            new("Object / Collision", "\u25C4 Collision \u25BA", (d, m) => custTab = 0, () => custTab = 0),
            new("Collision type", names[Math.Clamp(o.ColType, 0, 3)], (d, m) => SetType(o.ColType + d), () => SetType(o.ColType + 1)),
        };
        if (o.ColType == 0) { r.Add(new("Not solid. Choose Object, Rail or Box.", "", null, null)); }
        else
        {
            var n = o.ColBoxes.Count; o.ColSel = n == 0 ? 0 : Math.Clamp(o.ColSel, 0, n - 1);
            r.Add(new("Show the boxes", o.ColShow ? "ON" : "OFF", (d, m) => o.ColShow = d > 0, () => o.ColShow = !o.ColShow));
            r.Add(new("Find the boxes from the shape", n + " box" + (n == 1 ? "" : "es"), null, () => { global::HankModPack.ObjectCollision.AutoDetect(o); o.ColShow = true; }));
            r.Add(new("Box", n == 0 ? "none" : $"\u25C4 {o.ColSel + 1} / {n} \u25BA", (d, m) => { if (n > 0) o.ColSel = ((o.ColSel + d) % n + n) % n; }, () => { if (n > 0) o.ColSel = (o.ColSel + 1) % n; }));
            r.Add(new("Add a box (around the whole model)", "", null, () => { global::HankModPack.ObjectCollision.FitBox(o, true); o.ColShow = true; }));
            r.Add(new("Duplicate this box", "", null, () => { if (n > 0) { o.ColBoxes.Add((float[])o.ColBoxes[o.ColSel].Clone()); o.ColSel = o.ColBoxes.Count - 1; } }));
            r.Add(new("Remove this box", "", null, () => { if (n > 0) { o.ColBoxes.RemoveAt(o.ColSel); o.ColSel = Math.Max(0, o.ColSel - 1); } }));
            if (n > 0)
            {
                if (o.ColBoxes[o.ColSel].Length < 9) { var nb = new float[9]; Array.Copy(o.ColBoxes[o.ColSel], nb, 6); o.ColBoxes[o.ColSel] = nb; }
                if (o.ColType == 2 && o.ColBoxes[o.ColSel].Length < 10)
                {   // a rail: its long side is fixed now, so making the box thicker than it is long no longer turns the rail by 90 degrees
                    var ob = o.ColBoxes[o.ColSel]; var nb = new float[10]; Array.Copy(ob, nb, ob.Length);
                    nb[9] = (ob[3] >= ob[4] && ob[3] >= ob[5] ? 0 : ob[4] >= ob[5] ? 1 : 2) + 1; o.ColBoxes[o.ColSel] = nb;
                }
                var b = o.ColBoxes[o.ColSel];
                void Bx(string name, int idx, float step, float min, float max) => r.Add(new(name, (b[idx] * o.Scale).ToString("0.00") + " m", (d, m) => b[idx] = Math.Clamp(b[idx] + d * step * m / Math.Max(o.Scale, 0.01f), min, max), null));
                Bx("Box length (side to side)", 3, 0.05f, 0.02f, 200f); Bx("Box height", 4, 0.05f, 0.02f, 200f); Bx("Box width (front to back)", 5, 0.05f, 0.02f, 200f);
                Bx("Box position: sideways", 0, 0.05f, -200f, 200f); Bx("Box position: height", 1, 0.05f, -200f, 200f); Bx("Box position: forward", 2, 0.05f, -200f, 200f);
                void Ang(string name, int idx) => r.Add(new(name, b[idx].ToString("0") + "\u00B0", (d, m) => { var v = b[idx] + d * 2.5f * m; b[idx] = ((v + 180f) % 360f + 360f) % 360f - 180f; }, () => b[idx] = 0f));
                Ang("Box turn (yaw)", 6); Ang("Box tilt (pitch)", 7); Ang("Box roll", 8);
            }
        }
        if (!o.WinchBuiltin && o.Name != global::HankModPack.CustomObjectsStore.LightOnly && o.DroneId == 0)
            r.Add(new("Hue shift (deg)", $"{o.Hue:0}", (d, m) => { o.Hue = ((o.Hue + d * 5f * m) % 360f + 360f) % 360f; o.HueAt = Environment.TickCount64; }, () => { o.Hue = 0; o.HueAt = Environment.TickCount64; }));
        r.Add(new("Delete this object", "", null, () => { global::HankModPack.CustomObjectsStore.Remove(o); CloseCustomEdit(); }));
        return r;
    }
    List<ERow> CustomEditRows(global::HankModPack.CustomInstance o)
    {
        var S = global::HankModPack.CustomObjectsStore.Update;
        if (o.DroneId != 0)
        {   // the drone: the same rows as the replay editor's static drone light
            var dr = new List<ERow>
            {
                new("Edit/move this object", "", null, () => { Store.MoveSel(o); custEdit = false; overlay.Hide(); overlay.RightSide = false; Log("custom objects: moving " + o.Label); }),
            };
            foreach (var (l, v, adj, press) in global::TimelineFx.TimelineFxMod.DroneObjRows(o.DroneId)) dr.Add(new(l, v, adj, press));
            dr.Add(new("Delete this object", "", null, () => { global::HankModPack.CustomObjectsStore.Remove(o); CloseCustomEdit(); }));
            return dr;
        }
        if (o.W == null && custTab == 1) return CollisionRows(o);
        if (o.W != null) custTab = 0;
        string[] shadows = { "Off", "Hard", "Soft" };
        var r = new List<ERow>
        {
            new("Model", o.Hidden ? (o.W != null ? "HIDDEN (rope stays)" : "HIDDEN (light only)") : "VISIBLE", (d, m) => { o.Hidden = d < 0; S(o); }, () => { o.Hidden = !o.Hidden; S(o); }),
            new("Size", $"{o.Scale:0.00}x", (d, m) => { o.Scale = Math.Clamp(o.Scale * (1f + 0.04f * d * m), 0.02f, 50f); S(o); }, null),
            new("Light", o.HasLight ? "ATTACHED" : "NONE", (d, m) => { if (d > 0 && !o.HasLight) o.HasLight = true; else if (d < 0) o.HasLight = false; S(o); }, () => { o.HasLight = !o.HasLight; S(o); }),
        };
        if (o.W != null) { o.HasLight = false; r.RemoveAt(2); }   // the winch has no light options
        if (o.Name == global::HankModPack.CustomObjectsStore.CamName) r.Insert(3, new("Camera follows the rider", o.CamTrack ? "ON" : "OFF", (d, m) => { o.CamTrack = d > 0; }, () => { o.CamTrack = !o.CamTrack; }));
        r.Insert(0, new("Edit/move this object", "", null, () => { Store.MoveSel(o); custEdit = false; overlay.Hide(); overlay.RightSide = false; Log("custom objects: moving " + o.Label); }));
        r.Insert(1, new("Duplicate this object (place the copy)", "", null, () => { var cp = Store.Duplicate(o); Store.MoveSel(cp, true); custEdit = false; overlay.Hide(); overlay.RightSide = false; Log("custom objects: duplicating " + o.Label); }));
        r.Insert(2, new("Copy these settings", cpSrc.Length > 0 ? "copied: " + cpSrc : "", null, () => { cpSrc = o.Name; cpSize = o.Scale; cpHidden = o.Hidden; cpLight = (o.HasLight, o.LightOn, o.LightType, o.I, o.R, o.B, o.S, o.Cr, o.Cg, o.Cb, o.Shadows, o.Lx, o.Ly, o.Lz, o.LPitch, o.Lens); cpBlink = (o.Bk, o.Bd); cpYaw = o.LYaw; }));
        r.Insert(3, new("Paste settings", cpSrc.Length > 0 ? "from " + cpSrc : "nothing copied", null, () =>
        {
            if (cpSrc.Length == 0) return;
            o.Scale = cpSize; o.Hidden = cpHidden;
            (o.HasLight, o.LightOn, o.LightType, o.I, o.R, o.B, o.S, o.Cr, o.Cg, o.Cb, o.Shadows, o.Lx, o.Ly, o.Lz, o.LPitch, o.Lens) = cpLight;
            (o.Bk, o.Bd) = cpBlink; o.LYaw = cpYaw; S(o);
        }));
        if (o.W == null)
        {
            // attach to another object: one list to choose from here, or click it in the game
            var cands = Store.AttachCandidates(o); attachPick = cands.Count == 0 ? 0 : Math.Clamp(attachPick, 0, cands.Count - 1);
            var par = Store.ParentOf(o);
            r.Insert(4, new("Attached to", par != null ? par.Label : "NONE", null, null));
            var kids = Store.ChildrenOf(o);
            r.Insert(5, new("Objects attached to this one", kids.Count == 0 ? "NONE" : string.Join(", ", kids.Select(k => k.Label)), null, null));
            r.Insert(6, new("Attach objects to this one (aim, Cross)", "", null, () => { custEdit = false; overlay.Hide(); overlay.RightSide = false; Store.StartChildPick(o); Log("custom objects: choosing the objects attached to " + o.Label); }));
            if (cands.Count > 0)
                r.Insert(7, new("Attach to (list)", "\u25C4 " + cands[attachPick].Label + " \u25BA", (d, m) => attachPick = ((attachPick + (d >= 0 ? 1 : -1)) % cands.Count + cands.Count) % cands.Count, () => { Store.Attach(o, cands[attachPick]); S(o); }));
            r.Insert(cands.Count > 0 ? 8 : 7, new("Attach to (click it in the game)", "", null, () => { custEdit = false; overlay.Hide(); overlay.RightSide = false; Store.StartAttachPick(o); Log("custom objects: choosing what " + o.Label + " is attached to"); }));
            if (par != null) r.Insert(cands.Count > 0 ? 9 : 8, new("Detach", "", null, () => { Store.Detach(o); S(o); }));
        }
        {   // stretch along the object's own axes (on top of the size): sideways, height, forward
            var si = r.FindIndex(x => x.L == "Size");
            if (si >= 0)
            {
                string Fx(float v) => v.ToString("0.00") + "x";
                var st = new List<ERow>
                {
                    new("Stretch sideways (X)", Fx(o.Sx), (d, m) => { o.Sx = Math.Clamp(o.Sx * (1f + 0.04f * d * m), 0.05f, 20f); S(o); }, () => { o.Sx = 1f; S(o); }),
                    new("Stretch height (Y)", Fx(o.Sy), (d, m) => { o.Sy = Math.Clamp(o.Sy * (1f + 0.04f * d * m), 0.05f, 20f); S(o); }, () => { o.Sy = 1f; S(o); }),
                    new("Stretch forward (Z)", Fx(o.Sz), (d, m) => { o.Sz = Math.Clamp(o.Sz * (1f + 0.04f * d * m), 0.05f, 20f); S(o); }, () => { o.Sz = 1f; S(o); }),
                };
                if (Math.Abs(o.Sx - 1f) + Math.Abs(o.Sy - 1f) + Math.Abs(o.Sz - 1f) > 0.001f) st.Add(new("Reset the stretch", "", null, () => { o.Sx = o.Sy = o.Sz = 1f; S(o); }));
                r.InsertRange(si + 1, st);
            }
        }
        if (o.W == null) r.Insert(1, new("Object / Collision", "\u25C4 Object \u25BA", (d, m) => custTab = 1, () => custTab = 1));
        global::HankModPack.CustomObjectsStore.RopeMarkFor = o;
        if (o.W is { } ww)
        {
            void Ws(string name, Func<float> g, Action<float> st, float step, float min, float max, string fmt = "0.0") => r.Add(new(name, g().ToString(fmt), (d, m) => { st(Math.Clamp(g() + d * step * m, min, max)); }, null));
            Ws("Winch speed (m/s)", () => ww.Speed, v => ww.Speed = v, 0.5f, 1f, 40f);
            Ws("Pull strength (m/s2)", () => ww.Pull, v => ww.Pull = v, 2f, 5f, 150f, "0");
            Ws("Rope length (m)", () => ww.Len, v => { ww.Len = v; }, 2f, 5f, 400f, "0");
            Ws("Grab distance (m)", () => ww.Grab, v => ww.Grab = v, 0.25f, 1f, 8f, "0.00");
            Ws("Stay at the generator (s)", () => ww.Wait, v => ww.Wait = v, 0.25f, 0f, 20f, "0.00");
            if (o.WinchModel)
            {
                Ws("Rope point: sideways", () => o.RopeAt.X, v => o.RopeAt = new Jibbers.Sdk.Vector3(v, o.RopeAt.Y, o.RopeAt.Z), 0.05f, -50f, 50f, "0.00");
                Ws("Rope point: height", () => o.RopeAt.Y, v => o.RopeAt = new Jibbers.Sdk.Vector3(o.RopeAt.X, v, o.RopeAt.Z), 0.05f, -50f, 50f, "0.00");
                Ws("Rope point: forward", () => o.RopeAt.Z, v => o.RopeAt = new Jibbers.Sdk.Vector3(o.RopeAt.X, o.RopeAt.Y, v), 0.05f, -50f, 50f, "0.00");
                r.Add(new("Rope point: where I look", "", null, () => { global::HankModPack.CustomObjectsStore.SetRopeFromView(o); }));
            }
        }
        if (o.HasLight)
        {
            void Sl(string name, Func<float> g, Action<float> st, float step, float min, float max, string fmt = "0.00") => r.Add(new(name, g().ToString(fmt), (d, m) => { st(Math.Clamp(g() + d * step * m, min, max)); S(o); }, null));
            r.Add(new("Light on", o.LightOn ? "ON" : "OFF", (d, m) => { o.LightOn = d > 0; S(o); }, () => { o.LightOn = !o.LightOn; S(o); }));
            string[] shapes = { "NONE (invisible)", "BALL", "PANEL (square sign)" };
            r.Add(new("Light body", shapes[Math.Clamp(o.Shape, 0, 2)], (d, m) => { o.Shape = ((o.Shape + d) % 3 + 3) % 3; S(o); }, () => { o.Shape = (o.Shape + 1) % 3; S(o); }));
            if (o.Shape == 1) Sl("Ball size (m)", () => o.ShW, v => o.ShW = v, 0.05f, 0.05f, 20f);
            if (o.Shape == 2) { Sl("Panel width (m)", () => o.ShW, v => o.ShW = v, 0.1f, 0.05f, 40f); Sl("Panel height (m)", () => o.ShH, v => o.ShH = v, 0.1f, 0.05f, 40f); }
            r.Add(new("Light preset", global::TimelineFx.TimelineFxMod.LampPresets[Math.Clamp(custPreset, 0, global::TimelineFx.TimelineFxMod.LampPresets.Length - 1)].Name,
                (d, m) => { var n = global::TimelineFx.TimelineFxMod.LampPresets.Length; custPreset = ((custPreset + d) % n + n) % n; global::HankModPack.CustomObjectsStore.ApplyPreset(o, custPreset); },
                () => global::HankModPack.CustomObjectsStore.ApplyPreset(o, custPreset)));
            Sl("Blink rate (Hz, 0 = steady)", () => o.Bk, v => o.Bk = v, 0.1f, 0f, 20f, "0.0");
            if (o.Bk > 0.01f) Sl("Blink: on-time (%)", () => o.Bd, v => o.Bd = v, 5f, 5f, 95f, "0");
            r.Add(new("Shadows", shadows[Math.Clamp(o.Shadows, 0, 2)], (d, m) => { o.Shadows = ((o.Shadows + d) % 3 + 3) % 3; S(o); }, () => { o.Shadows = (o.Shadows + 1) % 3; S(o); }));
            var lens = global::TimelineFx.TimelineFxMod.LensNames;
            r.Add(new("Lens (beam pattern)", lens[Math.Clamp(o.Lens, 0, lens.Length - 1)], (d, m) => { o.Lens = ((o.Lens + d) % lens.Length + lens.Length) % lens.Length; S(o); }, () => { o.Lens = (o.Lens + 1) % lens.Length; S(o); }));
            // the same sliders as the replay editor's lights
            Sl("Intensity", () => o.I, v => o.I = v, 0.5f, 0f, 500f, "0.0");
            Sl("Range (m)", () => o.R, v => o.R = v, 5f, 5f, 3000f, "0");
            Sl("Beam width (deg)", () => o.B, v => o.B = v, 1f, 3f, 170f, "0");
            Sl("Edge softness", () => o.S, v => o.S = v, 0.02f, 0f, 1f);
            Sl("Red", () => o.Cr, v => o.Cr = v, 0.02f, 0f, 1f); Sl("Green", () => o.Cg, v => o.Cg = v, 0.02f, 0f, 1f); Sl("Blue", () => o.Cb, v => o.Cb = v, 0.02f, 0f, 1f);
            Sl("Light height on the object", () => o.Ly, v => o.Ly = v, 0.1f, -50f, 100f); Sl("Light forward", () => o.Lz, v => o.Lz = v, 0.1f, -50f, 50f);
            Sl("Light sideways", () => o.Lx, v => o.Lx = v, 0.1f, -50f, 50f); Sl("Light tilt (deg)", () => o.LPitch, v => o.LPitch = v, 2f, -180f, 180f, "0"); Sl("Light turn (deg)", () => o.LYaw, v => o.LYaw = v, 2f, -180f, 180f, "0");
        }
        if (o.W == null) r.Add(new("Add another light on this object", "", null, () => { if (global::HankModPack.CustomObjectsStore.AddLightTo(o) is { } nl) { Log("custom objects: another light added on " + o.Label); } }));
        r.Add(new("Delete this object", "", null, () => { global::HankModPack.CustomObjectsStore.Remove(o); CloseCustomEdit(); }));
        return r;
    }

    void CloseCustomEdit() { if (!custEdit) return; custEdit = false; global::HankModPack.CustomObjectsStore.EditShown = false; PtrOff(); foreach (var pi in global::HankModPack.CustomObjectsStore.Placed) pi.ColShow = false;   // the boxes are drawn only while editing
         Store.RestoreHand(); overlay.Hide(); overlay.RightSide = false; Log("custom objects: edit window closed"); }

    void CustomEditTick(Pads pad, long now)
    {
        var o = global::HankModPack.CustomObjectsStore.Sel;
        var keys = KeysDown();
        if (!custEditInit) { custEditPrev = pad.Buttons; custEditInit = true; }
        var edges = pad.Buttons & ~custEditPrev; custEditPrev = pad.Buttons;
        bool Hit(PadButton b) => (edges & b) != 0;
        if (o == null || !global::HankModPack.CustomObjectsStore.Placed.Contains(o) || Hit(PadButton.B) || Hit(PadButton.Start) || Hit(PadButton.Back) || keys.Contains(Key.Escape)) { CloseCustomEdit(); return; }
        if (o.W == null && (Hit(PadButton.LeftShoulder) || Hit(PadButton.RightShoulder))) { custTab = custTab == 0 ? 1 : 0; custRow = 0; }   // L1 / R1: the other tab
        global::HankModPack.ObjectCollision.Editing(o);
        var rows = CustomEditRows(o);
        custRow = Math.Clamp(custRow, 0, rows.Count - 1);
        {   // up / down: one row per press; held, it repeats (every 120 ms, every 35 ms with L2 = faster)
            var vd = ((pad.Buttons & PadButton.DpadDown) != 0 ? 1 : 0) - ((pad.Buttons & PadButton.DpadUp) != 0 ? 1 : 0);
            var tr = Environment.TickCount64;
            if (vd == 0) custRowDir = 0;
            else if (vd != custRowDir) { custRowDir = vd; custRowNext = tr + 350; custRow = ((custRow + vd) % rows.Count + rows.Count) % rows.Count; }
            else if (tr >= custRowNext) { custRowNext = tr + (pad.LT > 0.5f ? 35 : 120); custRow = ((custRow + vd) % rows.Count + rows.Count) % rows.Count; }
        }
        // the mouse: a click on a row selects it and acts (left / right part = less / more, the middle of a switch = press); held, it repeats like the pad
        PtrShow();
        { var ew = WheelOver(); if (ew != 0) custRow = Math.Clamp(custRow - ew, 0, rows.Count - 1); }
        if (global::HankModPack.Pointer.Position(out var emx, out var emy) && overlay.HitTest(emx, emy) is { } eh && eh.Row >= 0 && custFirst + eh.Row < rows.Count && eh.Row < custShown)
        {
            var ri = custFirst + eh.Row; var tm = Environment.TickCount64; var rr = rows[ri];
            var wantPress = rr.Press != null && (rr.Adj == null || eh.Fx is > 0.33f and < 0.67f);
            if (global::HankModPack.Pointer.Down(0))
            {
                custRow = ri; mouseRow = ri; mouseSince = tm; mouseNext = tm + 350;
                if (wantPress) rr.Press!(); else rr.Adj?.Invoke(eh.Fx < 0.5f ? -1 : 1, 1f);
            }
            else if (global::HankModPack.Pointer.Held(0) && mouseRow == ri && rr.Adj != null && !wantPress && tm >= mouseNext)
            { mouseNext = tm + 50; rr.Adj(eh.Fx < 0.5f ? -1 : 1, 1 + Math.Min((tm - mouseSince) / 700f, 9f)); }
            rows = CustomEditRows(o); custRow = Math.Clamp(custRow, 0, rows.Count - 1);
        }
        if (!global::HankModPack.Pointer.Held(0)) mouseRow = -1;
        var row = rows[custRow];
        var left = (pad.Buttons & PadButton.DpadLeft) != 0; var right = (pad.Buttons & PadButton.DpadRight) != 0;
        var dir = (right ? 1 : 0) - (left ? 1 : 0);
        if (dir == 0) custHeldDir = 0;
        else if (row.Adj != null)
        {   // the same as the replay editor: the first press = one step, then (after a pause) it repeats and speeds up the longer you hold; L2 = 5x
            var tn = Environment.TickCount64; var boost = pad.LT > 0.5f ? 5f : 1f;
            if (dir != custHeldDir) { custHeldDir = dir; custHeldSince = tn; custNextRep = tn + 350; row.Adj(dir, boost); }
            else if (tn >= custNextRep) { custNextRep = tn + 50; row.Adj(dir, (1 + Math.Min((tn - custHeldSince) / 700f, 9f)) * boost); }
        }
        if (Hit(PadButton.A) && row.Press != null) { row.Press(); }
        rows = CustomEditRows(o); custRow = Math.Clamp(custRow, 0, rows.Count - 1);
        // a window of 10 rows around the cursor
        var nRows = QuickMenuOverlay.FitRows(MenuScale * 0.8f, false, 7, 8, 30);   // as many rows as the screen can hold above the game's HUD
        var first = Math.Clamp(custRow - nRows / 2 + 1, 0, Math.Max(0, rows.Count - nRows)); custFirst = first; custShown = nRows;
        var list = new List<QuickMenuOverlay.Row>();
        var groupStart = new HashSet<string> { "Object / Collision", "Attached to", "Model", "Winch speed (m/s)", "Rope point: sideways", "Light on", "Hue shift (deg)", "Delete this object" };
        for (var i = first; i < Math.Min(rows.Count, first + nRows); i++) list.Add(new(PadBtn.A, rows[i].L, "", false, i == custRow, HasIcon: false, Value: rows[i].V, Divider: i > first && groupStart.Contains(rows[i].L)));
        list.Add(new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.DpadUp, "row (hold)"), (PadBtn.DpadRight, "change"), (PadBtn.A, "switch") }));
        list.Add(new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.LB, ""), (PadBtn.RB, "tab"), (PadBtn.LT, "faster"), (PadBtn.B, "back") }));
        overlay.Show("EDIT " + o.Label, list, CurrentStyle(), MenuScale * 0.8f, MenuOpacity, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook), 700);
    }

    // ---- saved layouts of the placed objects (R3 in the object dropper)
    bool layOpen; int layRow; PadButton layPrev; bool layInit; string layMap = "", layArm = ""; long layArmUntil; string layMsg = "";
    void OpenLayouts() { Store.StashHand(); overlay.RightSide = false; layOpen = true; layRow = 0; layInit = false; layArm = ""; layMsg = ""; layMap = global::TimelineFx.TimelineFxMod.CurrentMapName; Log("custom objects: layouts window (" + layMap + ")"); }
    void CloseLayouts() { if (!layOpen) return; layOpen = false; PtrOff(); Store.RestoreHand(); overlay.Hide(); overlay.RightSide = false; }
    void LayoutsTick(Pads pad)
    {
        if (!layInit) { layPrev = pad.Buttons; layInit = true; }
        var edges = pad.Buttons & ~layPrev; layPrev = pad.Buttons;
        bool Hit(PadButton b) => (edges & b) != 0;
        if (Hit(PadButton.B) || Hit(PadButton.Start) || Hit(PadButton.Back) || KeysDown().Contains(Key.Escape)) { CloseLayouts(); return; }
        var saved = Store.Layouts(layMap);
        var total = 2 + saved.Count;
        var lh = PtrHit(); var lclick = false;
        if (lh is { } lhh && lhh.Row >= 0 && lhh.Row < total) { layRow = lhh.Row; lclick = true; }
        layRow = Math.Clamp(layRow, 0, total - 1);
        { var lw = WheelOver(); if (lw != 0) layRow = Math.Clamp(layRow - lw, 0, total - 1); }
        if (Hit(PadButton.DpadDown)) layRow = (layRow + 1) % total;
        if (Hit(PadButton.DpadUp)) layRow = (layRow + total - 1) % total;
        var now = Environment.TickCount64;
        bool Armed(string key) => layArm == key && now < layArmUntil;
        void Arm(string key, string msg) { layArm = key; layArmUntil = now + 4000; layMsg = msg; }
        if (Hit(PadButton.A) || lclick)
        {
            if (layRow == 0) { var nm = Store.NewLayoutName(layMap); try { var c = Store.Save(layMap, nm); layMsg = $"Saved '{nm}' ({c} objects)"; } catch (Exception e) { layMsg = "Could not save: " + e.Message; Log("layout save failed: " + e); } }
            else if (layRow == 1) { if (Armed("all")) { var c = Store.DeleteAll(); layMsg = $"{c} objects deleted"; layArm = ""; } else Arm("all", "Press Cross again to delete ALL the placed objects"); }
            else { var nm = saved[layRow - 2].Name; var c = Store.LoadLayout(layMap, nm); layMsg = $"Loaded '{nm}' ({c} objects)"; }
        }
        if (layRow >= 2)
        {
            var nm = saved[layRow - 2].Name;
            if (Hit(PadButton.X)) { try { var c = Store.Save(layMap, nm); layMsg = $"'{nm}' overwritten ({c} objects)"; } catch (Exception e) { layMsg = "Could not save: " + e.Message; Log("layout save failed: " + e); } }
            if (Hit(PadButton.Y)) { if (Armed("del:" + nm)) { Store.DeleteLayout(layMap, nm); layMsg = $"'{nm}' deleted"; layArm = ""; } else Arm("del:" + nm, $"Press Triangle again to delete '{nm}'"); }
        }
        saved = Store.Layouts(layMap); total = 2 + saved.Count; layRow = Math.Clamp(layRow, 0, total - 1);
        var rows = new List<QuickMenuOverlay.Row>
        {
            new(PadBtn.A, "Save the placed objects as a new layout", "", false, layRow == 0, HasIcon: false),
            new(PadBtn.A, Armed("all") ? "Press again: delete ALL objects" : "Delete ALL placed objects", "", false, layRow == 1, HasIcon: false, Value: Store.Placed.Count(o => o != Store.Carrying) + " obj"),
        };
        for (var i = 0; i < saved.Count; i++) rows.Add(new(PadBtn.A, saved[i].Name, "", false, layRow == i + 2, HasIcon: false, Value: saved[i].Count + " obj"));
        if (saved.Count == 0) rows.Add(new(PadBtn.A, "No saved layout for this map yet", "", false, false, HasIcon: false, Small: true));
        if (layMsg.Length > 0) rows.Add(new(PadBtn.A, layMsg, "", false, true, HasIcon: false, Small: true));
        rows.Add(new(PadBtn.A, layRow >= 2 ? "Cross: load   Square: overwrite   Triangle: delete" : "Cross: choose", "", false, false, HasIcon: false, Small: true));   // (a row with a Legend shows no text: the hint has its own row)
        rows.Add(new(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.DpadUp, "row"), (PadBtn.Y, "delete"), (PadBtn.B, "back") }));
        overlay.Show("LAYOUTS: " + layMap, rows, CurrentStyle(), MenuScale * 0.8f, MenuOpacity, HudThemes.WithWindow(HankHudMod.Instance?.CurrentLook));
    }
}
