using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Jibbers.Interop.Mujoco;
using Jibbers.Sdk;
using Jibbers.Sdk.Game.Physics;
using Jibbers.Sdk.Interop;

namespace HankModPack;

/// <summary>
/// Collisions for custom objects (the rider, the skis and the board hit them like the map), and a probe that writes into the log how the game builds its
/// own rails and boxes. Opt-in per object, in its .json:  {"collision": "box"}  (one box around the model)  or  {"collision": "mesh"}  (the model's own shape,
/// seen by the physics as ONE convex piece: a straight rail, a box, a ramp; a hollow or bent object needs several objects).
/// The physics (MuJoCo) is rebuilt by the game's own scene recreation, a moment after an object is put down, moved or removed.
/// </summary>
internal static unsafe class ObjectCollision
{
    [StructLayout(LayoutKind.Sequential)] struct UBounds { public Vector3 Center; public Vector3 Extents; }
    internal static int ShapeBox = 3, ShapeMesh = 6, ShapeCapsule = 1;
    static readonly Dictionary<int, string> shapeNames = new();
    static bool shapesRead;
    /// <summary>The real values of Mujoco.MjShapeComponent.ShapeTypes, read from the game (the numbers guessed earlier were wrong: the game's own box colliders log as shape 4).</summary>
    static void ReadShapes()
    {
        if (shapesRead) return; shapesRead = true;
        try
        {
            var k = MjShapeComponent.Class.Class;
            foreach (var en in k.NestedTypes)
            {
                if (en.Name != "ShapeTypes") continue;
                var names = new List<string>();
                foreach (var f in en.Fields)
                {
                    if (!f.IsStatic || f.Name == "value__") continue;
                    var v = f.Get<int>(0); names.Add($"{f.Name}={v}"); shapeNames[v] = f.Name;
                    if (f.Name == "Cylinder") ShapeCylinder = v; if (f.Name == "Capsule") ShapeCapsule = v; if (f.Name == "Box") ShapeBox = v; else if (f.Name == "Mesh") ShapeMesh = v;
                }
                Log("shape types of the game: " + string.Join(", ", names) + $" (box = {ShapeBox})");
                return;
            }
            Log("shape types: enum ShapeTypes not found, using box = " + ShapeBox);
        }
        catch (Exception e) { Log("shape types: " + e.Message); }
    }   // Mujoco.MjShapeComponent.ShapeTypes (the probe logs the real value of the game's own geoms)

    sealed class Col { public List<OwnedGameObject> Gos = new(); public List<OwnedGameObject> Vis = new(); public List<(nint Geom, nint Box)> Parts = new(); public OwnedGameObject? Parent; public bool VisRound; public nint Clone, CloneRail; public int Type = -1; public string Sig = "", VisSig = ""; public Dictionary<int, string> VisSigs = new(); }
    static readonly Dictionary<CustomInstance, Col> cols = new();
    static readonly Dictionary<string, List<float[]>> autoCache = new();
    static bool diagMade; static bool rebuild; static float lastRebuild, changeAt, probeAt; static bool probed; static string? lastErr; static bool markerFailed;
    static void Log(string m) => CustomObjectsStore.LogPublic("custom objects: collision: " + m);
    internal static readonly string[] TypeNames = { "None", "Object", "Rail", "Box" };

    static Quaternion RotOf(CustomInstance i) => i.UseRot ? i.Rot : CustomObjectsStore.Mul(CustomObjectsStore.Euler(0, i.Yaw, 0), CustomObjectsStore.Euler(i.Pitch, 0, i.Roll));
    static List<float[]> Clone(List<float[]> l) => l.Select(b => (float[])b.Clone()).ToList();

    /// <summary>The boxes found from the model's shape (a bench: the seat, each leg, the back).</summary>
    internal static void AutoDetect(CustomInstance i, int maxBoxes = 16)
    {
        var mesh = CustomObjectsStore.MeshOf(i); if (mesh == 0) return;
        var key = i.Name + "|" + maxBoxes;
        if (!autoCache.TryGetValue(key, out var boxes)) { boxes = CollisionAuto.Detect(mesh, maxBoxes); autoCache[key] = boxes; Log($"{i.Name}: {boxes.Count} box(es) found from the shape"); }
        i.ColBoxes = Clone(boxes); i.ColSel = 0;
    }
    /// <summary>One box around the whole model.</summary>
    internal static void FitBox(CustomInstance i, bool add)
    {
        var mesh = CustomObjectsStore.MeshOf(i); if (mesh == 0) return;
        var b = Unity.Call<UBounds>(mesh, "get_bounds");
        var box = new[] { b.Center.X, b.Center.Y, b.Center.Z, Math.Max(0.02f, b.Extents.X * 2), Math.Max(0.02f, b.Extents.Y * 2), Math.Max(0.02f, b.Extents.Z * 2) };
        if (!add) i.ColBoxes.Clear();
        i.ColBoxes.Add(box); i.ColSel = i.ColBoxes.Count - 1;
    }
    /// <summary>When a type is chosen: an object finds its boxes from its shape, a rail or a box starts with one box around the model.</summary>
    internal static void Prepare(CustomInstance i)
    {
        if (i.ColType == 0 || i.ColBoxes.Count > 0) return;
        if (i.ColType == 1) AutoDetect(i); else FitBox(i, false);
    }

    /// <summary>Called every frame: puts the colliders of the placed objects (not the one in hand) where they belong, and asks the game to rebuild its physics when something changed.</summary>
    internal static void Tick(IEnumerable<CustomInstance> placed, CustomInstance? carrying)
    {
        if (hl != null && RealNow - hlStamp > 0.2f) { try { hl.Dispose(); } catch { } hl = null; }   // the placer is not asking for it any more (closed, in the game, edit window)
        try
        {
            var list = placed.ToList();
            foreach (var gone in cols.Keys.Where(k => !list.Contains(k)).ToList()) Drop(gone, true);
            foreach (var i in list)
            {
                if (i.Name == CustomObjectsStore.LightOnly || i.Root == null || Unity.IsNull(i.Root.Target)) continue;
                // the winch: one solid box around its body (the generator), made once from the model's bounds
                if (i.W != null && i.ColBoxes.Count == 0 && Winch.BodyBox(out var wb)) { i.ColBoxes.Add(wb); i.ColType = 1; }
                if (i.W != null && i.ColBoxes.Count == 0) continue;
                var type = i == carrying ? 0 : i.ColType;
                var shown = i.Visible;   // hidden model: the collider stays
                if (type != 0) Prepare(i);
                var sb = new System.Text.StringBuilder();
                sb.Append(type).Append('|').Append($"{i.Pos.X:F2},{i.Pos.Y:F2},{i.Pos.Z:F2}|").Append(i.UseRot ? $"{i.Rot.X:F3},{i.Rot.Y:F3},{i.Rot.Z:F3},{i.Rot.W:F3}" : $"{i.Yaw:F1},{i.Pitch:F1},{i.Roll:F1}").Append($"|{i.Scale:F3},{i.Sx:F3},{i.Sy:F3},{i.Sz:F3}|{shown}|");
                foreach (var bx in i.ColBoxes) foreach (var f in bx) sb.Append(f.ToString("F3")).Append(',');
                var sig = sb.ToString();
                if (!cols.TryGetValue(i, out var c)) c = cols[i] = new Col();
                if (type == 0 || !shown) { if (c.Gos.Count > 0 || c.Clone != 0) { DisposeCol(c); c.Sig = ""; rebuild = true; } }
                else if (c.Sig != sig || c.Gos.Any(g => Unity.IsNull(g.Target)))
                {
                    // moving or resizing a box: the existing colliders are moved in place (no new objects each frame), the physics is rebuilt once the gesture is over
                    if (c.Type == type && c.Sig != "" && c.Gos.Count == Pieces(i).Count && c.Parts.Count == c.Gos.Count && c.Parent != null && !Unity.IsNull(c.Parent.Target) && !c.Gos.Any(g => Unity.IsNull(g.Target)) && (c.Clone == 0 || !Unity.IsNull(c.Clone)))
                    {
                        try { Move(i, c); c.Sig = sig; rebuild = true; changeAt = Unity.Time; VisTick(i, c); continue; } catch (Exception e) { Log("move: " + e.Message); }
                    }
                    DisposeCol(c);
                    try { Make(i, c, sig); } catch (Exception e) { c.Sig = sig; if (lastErr != e.Message) { lastErr = e.Message; Log("make: " + e.Message); } }   // the see-through boxes below are shown even when the physics part fails
                }
                VisTick(i, c);
            }
            if (rebuild && Unity.Time - lastRebuild > 0.6f && Unity.Time - changeAt > 0.5f)
            {
                rebuild = false; lastRebuild = Unity.Time;
                if (Scene.First() is { IsNull: false } sc) { sc.SceneRecreationRequested = true; Log($"physics rebuild requested ({cols.Values.Sum(x => x.Gos.Count)} box collider(s))"); }
                else Log("no physics scene found");
            }
            if (savePending != null && Unity.Time - editAt > 0.6f) { var sp = savePending; savePending = null; CustomObjectsStore.SaveCollision(sp); }   // the editor was left: the collision goes into the object's folder
            SeedFollowUp();
            ProbeTick();
        }
        catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("tick: " + e.Message); } }
    }

    static void DisposeCol(Col c) { DestroyClone(c); DisposeAll(c.Gos); c.Parts.Clear(); try { c.Parent?.Dispose(); } catch { } c.Parent = null; c.Type = -1; }
    static void DisposeAll(List<OwnedGameObject> l) { foreach (var g in l) { try { g.Dispose(); } catch { } } l.Clear(); }
    static void Drop(CustomInstance i, bool request)
    {
        var had = false;
        if (cols.TryGetValue(i, out var c)) { had = c.Gos.Count > 0 || c.Clone != 0; DisposeCol(c); DisposeAll(c.Vis); cols.Remove(i); }
        if (request && had) rebuild = true;   // only an object that had colliders changes the physics (swapping the object in hand, without any, must not rebuild it: 0.1 s each time)
    }

    /// <summary>One physics box (a MuJoCo geom) for each box of the object.</summary>
    static void Make(CustomInstance i, Col c, string sig)
    {
        ReadShapes();
        var rot = RotOf(i);
        // like the game's objects: one parent carrying the game's own "bo" script (what lets the rider magnetize on a rail, stabilize and land on it), the colliders under it
        var parent = OwnedGameObject.Create("Hank.CustomObject " + i.Id); c.Parent = parent; c.Type = i.ColType;
        // named like the game's own objects ("rail_long2(Clone)", "flat_box(Clone)"...), under their "PlacedObjects" root when the map has one: the game may recognize a rail by its name or place
        try
        {
            var gname = i.ColType == 2 ? "rail_long2(Clone)" : i.ColType == 3 ? "flat_box(Clone)" : "snowcannon(Clone)";
            Il2Cpp.ClassOf(parent.Target).Method("set_name", 1).Invoke(parent.Target, Il2Cpp.String(gname));
            var po = Unity.Class("UnityEngine.GameObject").Method("Find", 1).Invoke(0, Il2Cpp.String("PlacedObjects"));
            if (po != 0 && !Unity.IsNull(po)) { var keep0 = (byte)1; Unity.Call(parent.Transform, "SetParent", Unity.Transform(po), (nint)(&keep0)); if (!diagMade) Log("parent put under PlacedObjects"); }
            else if (!diagMade) Log("no PlacedObjects root found in the scene");
        }
        catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("parent name/root: " + e.Message); } }
        { var off = (byte)0; Unity.Call(parent.Target, "SetActive", (nint)(&off)); }   // inactive while it is built: the game's script wakes up with its settings and its colliders already in place
        try
        {
            var bo = Il2Cpp.RequireClass("Assembly-CSharp.dll", "bp"); var comp = Il2Cpp.ClassOf(parent.Target).Method("AddComponent", "System.Type").Invoke(parent.Target, bo.SystemType);
            if (comp != 0 && !Unity.IsNull(comp))
            {
                var k = Il2Cpp.ClassOf(comp); var rail = i.ColType == 2; var box = i.ColType == 3;
                void B(string n, bool v) { *(byte*)(comp + k.Field(n).Offset) = (byte)(v ? 1 : 0); }
                B("canAssistLanding", true); B("canStabilize", true); B("canRotate", !box); B("canMagnetize", !box);
                *(int*)(comp + k.Field("intendedUpMethod").Offset) = rail ? 4 : box ? 0 : 2;
                *(float*)(comp + k.Field("minUpDot").Offset) = 0.1f;   // all read from the game's rail_long2, flat_box and snowcannon

                // the game's own objects also carry a "dj" script next to "bo" (its list of custom parameters, empty on a rail): without it the game may stop short of magnetizing
                try { var dj = Il2Cpp.RequireClass("Assembly-CSharp.dll", "dn"); Il2Cpp.ClassOf(parent.Target).Method("AddComponent", "System.Type").Invoke(parent.Target, dj.SystemType); }
                catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("dj script: " + e.Message); } }
            }
        }
        catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("bo script: " + e.Message); } }
        if (i.ColType == 2 && PiecesAll(i).Any(p => p.Capsule))
        {
            try { MakeClone(i, c); }
            catch (Exception e) { Log("rail copy: " + e.Message); DestroyClone(c); }
        }
        SetParentPose(i, c);
        if (c.Clone != 0) { try { MoveClone(i, c); } catch (Exception e) { Log("rail copy move: " + e.Message); DestroyClone(c); } }
        foreach (var (b, asCap) in Pieces(i))
        {
            var go = OwnedGameObject.Create("Hank.CustomCollider " + i.Id);
            try { var keep = (byte)1; Unity.Call(go.Transform, "SetParent", parent.Transform, (nint)(&keep)); } catch { }
            nint geom = 0;
            try { geom = Il2Cpp.ClassOf(go.Target).Method("AddComponent", "System.Type").Invoke(go.Target, MjGeom.Class.Class.SystemType); }   // the physics classes are in Mujoco.Runtime.dll, not in a UnityEngine image
            catch (Exception e) { Log("AddComponent MjGeom: " + e.Message); }
            if (geom == 0 || Unity.IsNull(geom)) { go.Dispose(); Log("could not add a MjGeom component"); break; }
            SetFilter(geom, i.ColType);
            var shape = new MjShapeComponent(geom); var tr = go.Transform;
            var one = new Vector3(1, 1, 1);
            var brot = BoxRot(b, rot); var rail = asCap; var (grot, rad, half) = RailShape(b, i.Scale, brot);
            var pos = PiecePos(i, b, rot, asCap, rad);
            var useRot = rail ? grot : brot;
            Unity.Call(tr, "set_position", (nint)(&pos)); Unity.Call(tr, "set_rotation", (nint)(&useRot)); Unity.Call(tr, "set_localScale", (nint)(&one));
            if (rail)
            {
                // a rail is a capsule along the box's long side, like the game's own rails (what the rider magnetizes on)
                shape.ShapeType = ShapeCapsule;
                var cap = shape.Capsule; if (cap.IsNull) { cap = MjCapsuleShape.New(); shape.Capsule = cap; }
                cap.Radius = rad; cap.HalfHeight = half;
            }
            else
            {
                shape.ShapeType = ShapeBox;
                var box = shape.Box; if (box.IsNull) { box = MjBoxShape.New(); shape.Box = box; }
                box.Extents = new Vector3(Math.Max(0.01f, b[3] * i.Scale * i.Sx / 2), Math.Max(0.01f, b[4] * i.Scale * i.Sy / 2), Math.Max(0.01f, b[5] * i.Scale * i.Sz / 2));
            }
            // like the game's own colliders: layer 6, a Unity collider of the same size next to the physics geom (what the rider's grind and landing checks look for), and the game's "bmw" marker
            try
            {
                var layer = 6; Unity.Call(go.Target, "set_layer", (nint)(&layer)); Unity.Call(parent.Target, "set_layer", (nint)(&layer));
                var bc = go.AddComponent(rail ? "UnityEngine.CapsuleCollider" : "UnityEngine.BoxCollider"); c.Parts.Add((geom, bc));
                if (bc != 0 && rail) { var dir = 1; var h = half * 2 + rad * 2; Unity.Call(bc, "set_radius", (nint)(&rad)); Unity.Call(bc, "set_height", (nint)(&h)); Unity.Call(bc, "set_direction", (nint)(&dir)); }
                else if (bc != 0) { var sz = new Vector3(Math.Max(0.02f, b[3] * i.Scale * i.Sx), Math.Max(0.02f, b[4] * i.Scale * i.Sy), Math.Max(0.02f, b[5] * i.Scale * i.Sz)); Unity.Call(bc, "set_size", (nint)(&sz)); }
                if (!markerFailed) { try { var mk = Il2Cpp.RequireClass("Assembly-CSharp.dll", "bvr"); var addc = Il2Cpp.ClassOf(go.Target).Method("AddComponent", "System.Type"); addc.Invoke(go.Target, mk.SystemType); } catch (Exception e) { markerFailed = true; Log("bmw marker: " + e.Message); } }
                // the game's "bmw" script brings its own capsule collider (0.5 m wide, 2 m tall, in the middle of the object): an invisible obstacle, so it is shrunk to nothing (a capsule piece keeps only its own)
                try
                {
                    var tiny = 0.01f; var tinyH = 0.02f;
                    foreach (var cc in Unity.GetComponentsInChildren(go.Target, Unity.Class("UnityEngine.CapsuleCollider"), true))
                    {
                        if (cc == 0 || Unity.IsNull(cc) || (rail && cc == bc)) continue;
                        Unity.Call(cc, "set_radius", (nint)(&tiny)); Unity.Call(cc, "set_height", (nint)(&tinyH));
                    }
                }
                catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("capsule shrink: " + e.Message); } }
            }
            catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("collider extras: " + e.Message); } }
            if (c.Parts.Count <= c.Gos.Count) c.Parts.Add((geom, 0));
            c.Gos.Add(go);
        }
        { var on = (byte)1; Unity.Call(parent.Target, "SetActive", (nint)(&on)); }
        SyncPhysics();
        if (!diagMade)
        {
            diagMade = true;
            try
            {
                string Comps(nint obj) => string.Join(",", Unity.GetComponentsInChildren(obj, Unity.Class("UnityEngine.Component"), true).Where(x => Unity.Call(x, "get_gameObject") == obj).Select(x => Il2Cpp.ClassOf(x).FullName.Replace("UnityEngine.", "")));
                Log($"built: parent components [{Comps(parent.Target)}]" + (c.Gos.Count > 0 ? $", first collider [{Comps(c.Gos[0].Target)}]" : ""));
                try { foreach (var cc in Unity.GetComponentsInChildren(c.Gos[0].Target, Unity.Class("UnityEngine.Component"), true).Where(x => Il2Cpp.ClassOf(x).FullName.EndsWith("Collider"))) { Log("built: our " + Il2Cpp.ClassOf(cc).FullName + ": " + ColDesc(cc)); } try { var gd = Inspect.Describe(c.Parts[0].Geom, 3).ToJsonString(); Log("built: our full geom: " + (gd.Length > 3800 ? gd[..3800] : gd)); } catch (Exception ex2) { Log("built: geom dump: " + ex2.Message); } } catch (Exception ex) { Log("built: collider dump: " + ex.Message); }
            }
            catch (Exception e) { Log("built diag: " + e.Message); }
        }
        c.Sig = sig; rebuild = true; changeAt = Unity.Time;
        Log($"{i.Label}: {c.Gos.Count} box(es) ({TypeNames[Math.Clamp(i.ColType, 0, 3)]})");
    }

    /// <summary>What is built for the object: each box as a solid box; a rail also gets, on top of each long box (1 m or more, lying flat), a capsule along it, like the game's own rails (what the rider magnetizes on).</summary>
    /// <summary>The pieces the mod builds itself: without the rail's own, when it is a copy of a game rail.</summary>
    static List<(float[] Box, bool Capsule)> Pieces(CustomInstance i)
    {
        var l = PiecesAll(i);
        if (cols.TryGetValue(i, out var cc) && cc.Clone != 0) { var k = l.FindIndex(p => p.Capsule); if (k >= 0) l.RemoveAt(k); }
        return l;
    }
    static List<(float[] Box, bool Capsule)> PiecesAll(CustomInstance i)
    {
        var l = new List<(float[], bool)>();
        // a rail is its long bar: the short pieces found from the shape (the feet, the cross plates) are left out, the rider would hit them in the middle of a slide
        var longest = i.ColType == 2 ? i.ColBoxes.Select(b => Math.Max(b[3], b[5]) * i.Scale).DefaultIfEmpty(0f).Max() : 0f;
        foreach (var b in i.ColBoxes)
        {
            if (i.ColType == 2 && Math.Max(b[3], b[5]) * i.Scale < longest * 0.4f) continue;
            // like the game's rails: a capsule along the bar and nothing else (a solid box around it is the invisible wall the rider hit in the middle); a short or tall box keeps being a box
            if (i.ColType == 2 && Math.Max(b[3], b[5]) * i.Scale >= 1f && Math.Max(b[3], b[5]) >= b[4]) { l.Add((b, true)); continue; }
            l.Add((b, false));
        }
        return l;
    }
    static int ShapeCylinder = 3; static nint tmplCache; static float tmplRetryAt; static readonly HashSet<nint> ourClones = new();
    /// <summary>A rail of the game to copy: one placed in the map, or else one kept in memory (prefab).</summary>
    /// <summary>What a candidate rail holds: its geoms and their shape types (the copy needs a cylinder or a capsule).</summary>
    static bool RailCandidate(nint go, out string info)
    {
        var l = new List<string>(); var ok = false;
        try { foreach (var g in Unity.GetComponentsInChildren(go, MjGeom.Class.Class, true)) { var st = new MjShapeComponent(g).ShapeType; l.Add(Unity.Name(Unity.Call(g, "get_gameObject")) + ":" + st); if (st == ShapeCapsule || st == ShapeCylinder) ok = true; } }
        catch (Exception e) { l.Add("(" + e.Message + ")"); }
        info = l.Count == 0 ? "no geom" : string.Join(",", l); return ok;
    }
    static nint FindRailTemplate()
    {
        if (tmplCache != 0 && !Unity.IsNull(tmplCache)) return tmplCache;
        tmplCache = 0;
        if (RealNow < tmplRetryAt) return 0;   // searched a moment ago, nothing: not at every move
        tmplRetryAt = RealNow + 20f;
        foreach (var g in MjGeom.Live())
        {
            if (g.IsNull || Unity.IsNull(g.Ptr)) continue;
            var go = Unity.Call(g.Ptr, "get_gameObject"); if (Unity.Name(go).StartsWith("Hank.")) continue;
            var par = Unity.Call(Unity.Transform(go), "get_parent"); if (par == 0 || Unity.IsNull(par)) continue;
            var pgo = Unity.Call(par, "get_gameObject"); var nm = Unity.Name(pgo);
            if (nm.StartsWith("Hank.") || !nm.ToLowerInvariant().Contains("rail") || ourClones.Contains(pgo)) continue;
            if (!RailCandidate(pgo, out var inf0)) { Log($"rail {nm} in the map skipped: {inf0}"); continue; }
            Log($"rail to copy: {nm} (in the map: {inf0})"); tmplRetryAt = 0; return tmplCache = pgo;
        }
        var all = Il2Cpp.ArrayObjects(Unity.Class("UnityEngine.Resources").Method("FindObjectsOfTypeAll", 1).Invoke(0, Il2Cpp.RequireClass("Assembly-CSharp.dll", "bp").SystemType));
        foreach (var b in all)
        {
            var go = Unity.Call(b, "get_gameObject"); var nm = Unity.Name(go);
            if (nm.StartsWith("Hank.") || !nm.ToLowerInvariant().Contains("rail") || ourClones.Contains(go)) continue;
            if (!RailCandidate(go, out var inf1)) { Log($"rail {nm} in memory skipped: {inf1}"); continue; }
            Log($"rail to copy: {nm} (in memory: {inf1})"); tmplRetryAt = 0; return tmplCache = go;
        }
        // any loaded object named like a rail (the game's prefab, not yet placed)
        try
        {
            var gos = Il2Cpp.ArrayObjects(Unity.Class("UnityEngine.Resources").Method("FindObjectsOfTypeAll", 1).Invoke(0, Unity.Class("UnityEngine.GameObject").SystemType));
            foreach (var go in gos)
            {
                var nm = Unity.Name(go); if (nm.StartsWith("Hank.") || !nm.ToLowerInvariant().Contains("rail") || ourClones.Contains(go)) continue;
                if (!RailCandidate(go, out var inf2)) continue;
                Log($"rail to copy: {nm} (a loaded object: {inf2})"); tmplRetryAt = 0; return tmplCache = go;
            }
        }
        catch (Exception e) { Log("rail search (objects): " + e.Message); }
        Log($"no game rail to copy ({all.Length} bo objects in memory): the mod builds its own, and a hidden game rail is asked from the placer"); SeedRail(); return 0;
    }
    /// <summary>The rail of the mod is a copy of a game rail (same scripts, same colliders: what the rider magnetizes on), resized and moved to the box.</summary>
    static void MakeClone(CustomInstance i, Col c)
    {
        var tmpl = FindRailTemplate(); if (tmpl == 0) return;
        var copy = Unity.Instantiate(tmpl); if (copy == 0 || Unity.IsNull(copy)) throw new Exception("Instantiate failed");
        ourClones.Add(copy); c.Clone = copy;
        { var one = new Vector3(1, 1, 1); Unity.Call(Unity.Transform(copy), "set_localScale", (nint)(&one)); }   // a seeded rail is tiny: the copy must be full size
        var on = (byte)1; Unity.Call(copy, "SetActive", (nint)(&on));
        nint rail = 0;
        foreach (var g in Unity.GetComponentsInChildren(copy, MjGeom.Class.Class, true))
        {
            var gg = Unity.Call(g, "get_gameObject"); var st = new MjShapeComponent(g).ShapeType;
            if (rail == 0 && (st == ShapeCapsule || st == ShapeCylinder)) rail = gg;
            else { var off = (byte)0; Unity.Call(gg, "SetActive", (nint)(&off)); }   // the post under the game's rail, the feet...
        }
        if (rail == 0) throw new Exception("no cylinder or capsule in the game rail");
        // the copy is only there for its scripts and colliders: the game's rail model must not show
        try { foreach (var rd in Unity.GetComponentsInChildren(copy, Unity.Class("UnityEngine.Renderer"), true)) { var no = (byte)0; Unity.Call(rd, "set_enabled", (nint)(&no)); } }
        catch (Exception e) { Log("rail copy: renderers: " + e.Message); }
        c.CloneRail = rail;
        Log($"rail copy made for {i.Name} #{i.Id}");
    }
    static void MoveClone(CustomInstance i, Col c)
    {
        if (c.Clone == 0 || Unity.IsNull(c.Clone) || c.CloneRail == 0 || Unity.IsNull(c.CloneRail)) throw new Exception("copy lost");
        var rot = RotOf(i); var pc = PiecesAll(i).First(p => p.Capsule);
        var (grot, rad, half) = RailShape(pc.Box, i.Scale, BoxRot(pc.Box, rot)); var pos = PiecePos(i, pc.Box, rot, true, rad);
        var tr = Unity.Transform(c.CloneRail); Unity.Call(tr, "set_position", (nint)(&pos)); Unity.Call(tr, "set_rotation", (nint)(&grot));
        var geom = Unity.GetComponent(c.CloneRail, MjGeom.Class.Class); var shape = new MjShapeComponent(geom);
        if (shape.ShapeType == ShapeCylinder) { var cy = shape.Cylinder; cy.Radius = rad; cy.HalfHeight = half + rad; }
        else { var cap = shape.Capsule; cap.Radius = rad; cap.HalfHeight = half; }
        float r = rad, h = 2f * (half + rad);
        foreach (var cc in Unity.GetComponentsInChildren(c.CloneRail, Unity.Class("UnityEngine.CapsuleCollider"), true)) { Unity.Call(cc, "set_radius", (nint)(&r)); Unity.Call(cc, "set_height", (nint)(&h)); }
    }
    static void DestroyClone(Col c)
    {
        if (c.Clone == 0) return;
        try { ourClones.Remove(c.Clone); if (!Unity.IsNull(c.Clone)) Unity.Destroy(c.Clone); } catch { }
        c.Clone = 0; c.CloneRail = 0;
    }

    static bool seedTried; static float railRetryAt; static Vector3 seedPos;
    /// <summary>No game rail anywhere: one is made with the game's own object placer, far from the map (high in the air), very small and invisible, only to be copied.</summary>
    static void SeedRail()
    {
        if (seedTried) return; seedTried = true;
        try
        {
            var pk = Il2Cpp.RequireClass("Assembly-CSharp.dll", "ObjectPlacer");
            var finder = Unity.Class("UnityEngine.Object").Method("FindObjectsByType", "System.Type", "UnityEngine.FindObjectsInactive", "UnityEngine.FindObjectsSortMode");
            int inc = 1, srt = 0; var arr = Il2Cpp.ArrayObjects(finder.Invoke(0, pk.SystemType, (nint)(&inc), (nint)(&srt)));
            if (arr.Length == 0) { Log("rail seed: no object placer in the scene"); return; }
            var placer = arr[0];
            var reK = Il2Cpp.RequireClass("Assembly-CSharp.dll", "vw"); var rec = reK.New();
            try { reK.Method(".ctor", 0).Invoke(rec); } catch { }
            var me = cols.Values.FirstOrDefault(x => x.Parent != null && !Unity.IsNull(x.Parent.Target));
            var basePos = me != null ? Unity.Position(me.Parent!.Transform) : new Vector3(0, 0, 0);
            seedPos = new Vector3(basePos.X, basePos.Y - 200f, basePos.Z);   // far under the map
            var k = Il2Cpp.ClassOf(rec);
            k.Field("bcap").SetObject(rec, Il2Cpp.String("rail_long"));
            k.Field("bcaq").Set(rec, seedPos); k.Field("bcar").Set(rec, new Vector3(0, 0, 0)); k.Field("bcas").Set(rec, new Vector3(1f, 1f, 1f));
            var ok = Il2Cpp.ClassOf(placer).Method("Spawn", 1).Invoke(placer, rec);
            Log($"rail seed: Spawn asked at {seedPos.X:0},{seedPos.Y:0},{seedPos.Z:0} (result {ok})");
            railRetryAt = RealNow + 2.5f;
        }
        catch (Exception e) { Log("rail seed: " + e.Message); }
    }
    /// <summary>Once the hidden rail exists: its model is hidden, and the rails already built (without a copy) are made again.</summary>
    static void SeedFollowUp()
    {
        if (railRetryAt == 0 || RealNow < railRetryAt) return;
        railRetryAt = 0; tmplRetryAt = 0; tmplCache = 0;
        try
        {
            foreach (var g in MjGeom.Live())
            {
                if (g.IsNull || Unity.IsNull(g.Ptr)) continue;
                var tr = Unity.Transform(Unity.Call(g.Ptr, "get_gameObject")); var par = Unity.Call(tr, "get_parent"); if (par == 0 || Unity.IsNull(par)) continue;
                var pgo = Unity.Call(par, "get_gameObject"); var nm = Unity.Name(pgo);
                if (nm.StartsWith("Hank.") || !nm.ToLowerInvariant().Contains("rail") || ourClones.Contains(pgo)) continue;
                var p = Unity.Position(par); if (Math.Abs(p.Y - seedPos.Y) > 5f) continue;
                foreach (var rd in Unity.GetComponentsInChildren(pgo, Unity.Class("UnityEngine.Renderer"), true)) { var no = (byte)0; Unity.Call(rd, "set_enabled", (nint)(&no)); }
                Log($"rail seed: {nm} found at {p.X:0},{p.Y:0},{p.Z:0}, its model is hidden"); break;
            }
        }
        catch (Exception e) { Log("rail seed follow-up: " + e.Message); }
        foreach (var c in cols.Values.Where(x => x.Type == 2 && x.Clone == 0).ToList()) { DisposeCol(c); c.Sig = ""; }   // built again at the next tick, now with a game rail to copy
    }
    /// <summary>A box can be turned on its own (yaw, pitch, roll in degrees, entries 6 to 8): to tilt a rail, for instance.</summary>
    static Quaternion BoxRot(float[] b, Quaternion rot) => b.Length >= 9 && (b[6] != 0 || b[7] != 0 || b[8] != 0) ? CustomObjectsStore.Mul(rot, CustomObjectsStore.Mul(CustomObjectsStore.Euler(0, b[6], 0), CustomObjectsStore.Euler(b[7], 0, b[8]))) : rot;
    static Vector3 PiecePos(CustomInstance i, float[] b, Quaternion rot, bool cap, float rad)
        => i.Pos + CustomObjectsStore.Rotate(rot, new Vector3(b[0] * i.Scale * i.Sx, b[1] * i.Scale * i.Sy, b[2] * i.Scale * i.Sz)) + (cap ? CustomObjectsStore.Rotate(BoxRot(b, rot), new Vector3(0, b[4] * i.Scale * i.Sy / 2 - rad, 0)) : default);

    /// <summary>A rail's capsule: along the longest side of the box, as thick as the box is (between 3 and 12 cm of radius); returns its rotation, radius and half length.</summary>
    static (Quaternion Rot, float Radius, float Half) RailShape(float[] b, float scale, Quaternion rot)
    {
        float sx = Math.Max(0.02f, b[3] * scale), sy = Math.Max(0.02f, b[4] * scale), sz = Math.Max(0.02f, b[5] * scale);
        var axis = b.Length >= 10 && b[9] > 0.5f ? Math.Clamp((int)(b[9] + 0.5f) - 1, 0, 2) : sx >= sy && sx >= sz ? 0 : sy >= sz ? 1 : 2;   // b[9]: the axis fixed once the box is edited, so a box made thicker than long does not turn the rail by 90 degrees
        var longHalf = (axis == 0 ? sx : axis == 1 ? sy : sz) / 2; var o1 = axis == 0 ? sy : sx; var o2 = axis == 2 ? sy : sz;
        var rad = Math.Clamp(Math.Min(o1, o2) / 2, 0.03f, 0.3f); rad = Math.Min(rad, longHalf);
        // the capsule of the game lies along its own Y axis (seen in the videos: it stood upright when it was set along Z)
        var r = axis == 1 ? rot : axis == 2 ? CustomObjectsStore.Mul(rot, CustomObjectsStore.Euler(90, 0, 0)) : CustomObjectsStore.Mul(rot, CustomObjectsStore.Euler(0, 0, -90));
        return (r, rad, Math.Max(0.01f, longHalf - rad));
    }

    static bool syncFailed;
    /// <summary>The colliders of Unity are only updated to the new position of their transform when its physics steps (or when asked): the game's queries (landing, magnet) would still see them where they were.</summary>
    static void SyncPhysics()
    {
        if (syncFailed) return;
        try { Unity.CallStatic(Unity.Class("UnityEngine.Physics"), "SyncTransforms"); }
        catch (Exception e) { syncFailed = true; Log("SyncTransforms: " + e.Message); }
    }

    /// <summary>The game's objects have their parent (the one with the "bo" script) at the middle of the object, with its Z axis along the rail: the same here, since the magnetism probably reads the parent's position and direction (seen in the logs: the rail's box is long along the parent's Z).</summary>
    static void SetParentPose(CustomInstance i, Col c)
    {
        try
        {
            var rot = RotOf(i); var pos = i.Pos; var q = rot;
            if (i.ColType == 2)
            {
                var pcs = PiecesAll(i);
                for (var k = 0; k < pcs.Count; k++)
                {
                    if (!pcs[k].Capsule) continue;
                    var (grot, rad, half) = RailShape(pcs[k].Box, i.Scale, BoxRot(pcs[k].Box, rot));
                    pos = PiecePos(i, pcs[k].Box, rot, true, rad);
                    var f = CustomObjectsStore.Rotate(grot, new Vector3(0, 1, 0));
                    if (f.X * f.X + f.Z * f.Z < 1e-6f) { q = grot; break; }   // a vertical rail: nothing better than its own orientation
                    var fl = MathF.Sqrt(f.X * f.X + f.Y * f.Y + f.Z * f.Z); f = new Vector3(f.X / fl, f.Y / fl, f.Z / fl);
                    var up = new Vector3(0, 1, 0);
                    var r = new Vector3(up.Y * f.Z - up.Z * f.Y, up.Z * f.X - up.X * f.Z, up.X * f.Y - up.Y * f.X); var rl = MathF.Sqrt(r.X * r.X + r.Y * r.Y + r.Z * r.Z); r = new Vector3(r.X / rl, r.Y / rl, r.Z / rl);
                    var u = new Vector3(f.Y * r.Z - f.Z * r.Y, f.Z * r.X - f.X * r.Z, f.X * r.Y - f.Y * r.X);
                    // rotation matrix with columns r, u, f -> quaternion
                    float m00 = r.X, m01 = u.X, m02 = f.X, m10 = r.Y, m11 = u.Y, m12 = f.Y, m20 = r.Z, m21 = u.Z, m22 = f.Z;
                    var tr = m00 + m11 + m22; float qx, qy, qz, qw;
                    if (tr > 0) { var sq = MathF.Sqrt(tr + 1f) * 2; qw = 0.25f * sq; qx = (m21 - m12) / sq; qy = (m02 - m20) / sq; qz = (m10 - m01) / sq; }
                    else if (m00 > m11 && m00 > m22) { var sq = MathF.Sqrt(1f + m00 - m11 - m22) * 2; qw = (m21 - m12) / sq; qx = 0.25f * sq; qy = (m01 + m10) / sq; qz = (m02 + m20) / sq; }
                    else if (m11 > m22) { var sq = MathF.Sqrt(1f + m11 - m00 - m22) * 2; qw = (m02 - m20) / sq; qx = (m01 + m10) / sq; qy = 0.25f * sq; qz = (m12 + m21) / sq; }
                    else { var sq = MathF.Sqrt(1f + m22 - m00 - m11) * 2; qw = (m10 - m01) / sq; qx = (m02 + m20) / sq; qy = (m12 + m21) / sq; qz = 0.25f * sq; }
                    q = new Quaternion(qx, qy, qz, qw); break;
                }
            }
            var t = c.Parent.Transform;
            Unity.Call(t, "set_position", (nint)(&pos)); Unity.Call(t, "set_rotation", (nint)(&q));
            if (c.Clone != 0 && !Unity.IsNull(c.Clone)) { var ct = Unity.Transform(c.Clone); Unity.Call(ct, "set_position", (nint)(&pos)); Unity.Call(ct, "set_rotation", (nint)(&q)); }
        }
        catch (Exception e) { if (lastErr != e.Message) { lastErr = e.Message; Log("parent pose: " + e.Message); } }
    }

    /// <summary>Moves and resizes the colliders that already exist (the box being dragged): no object is created or destroyed.</summary>
    static void Move(CustomInstance i, Col c)
    {
        SetParentPose(i, c);
        if (c.Clone != 0) MoveClone(i, c);
        var rot = RotOf(i); var pcs = Pieces(i);
        for (var k = 0; k < pcs.Count; k++)
        {
            var (b, rail) = pcs[k]; var tr = c.Gos[k].Transform;
            var brot = BoxRot(b, rot); var (grot, rad, half) = RailShape(b, i.Scale, brot); var useRot = rail ? grot : brot;
            var pos = PiecePos(i, b, rot, rail, rad);
            Unity.Call(tr, "set_position", (nint)(&pos)); Unity.Call(tr, "set_rotation", (nint)(&useRot));
            var (geom, bc) = c.Parts[k];
            var shape = new MjShapeComponent(geom);
            if (rail)
            {
                var cap = shape.Capsule; if (!cap.IsNull) { cap.Radius = rad; cap.HalfHeight = half; }
                if (bc != 0 && !Unity.IsNull(bc)) { var h = half * 2 + rad * 2; Unity.Call(bc, "set_radius", (nint)(&rad)); Unity.Call(bc, "set_height", (nint)(&h)); }
                continue;
            }
            var box = shape.Box;
            if (!box.IsNull) box.Extents = new Vector3(Math.Max(0.01f, b[3] * i.Scale * i.Sx / 2), Math.Max(0.01f, b[4] * i.Scale * i.Sy / 2), Math.Max(0.01f, b[5] * i.Scale * i.Sz / 2));
            if (bc != 0 && !Unity.IsNull(bc)) { var sz = new Vector3(Math.Max(0.02f, b[3] * i.Scale * i.Sx), Math.Max(0.02f, b[4] * i.Scale * i.Sy), Math.Max(0.02f, b[5] * i.Scale * i.Sz)); Unity.Call(bc, "set_size", (nint)(&sz)); }
        }
        SyncPhysics();
    }

    // The game's own static colliders (the snow, the objects of the maps) filter with contype 8 / conaffinity 63 (read from the probe): the same here, so the rider collides with them.
    static nint FieldAddr(nint obj, bool inline, Il2CppField f) => inline ? obj + f.Offset - 16 : obj + f.Offset;
    static void SetFilter(nint geom, int type)
    {
        try
        {
            var g = MjGeom.Class.Class; var fSet = g.Field("Settings");
            var a = FieldAddr(geom, false, fSet); var inl = fSet.TypeClass.IsValueType; var k = fSet.TypeClass;
            var setObj = inl ? a : *(nint*)a; if (setObj == 0) { Log("filter: no settings object"); return; }
            var fFil = k.Field("Filtering"); var a2 = FieldAddr(setObj, inl, fFil); var inl2 = fFil.TypeClass.IsValueType; var k2 = fFil.TypeClass;
            var filObj = inl2 ? a2 : *(nint*)a2; if (filObj == 0) { Log("filter: no filtering object"); return; }
            // read from the game's own objects (probe near rail_long2, flat_box, snowcannon): rails 1 / 2, boxes and objects 1 / 1, all in group 3
            *(int*)FieldAddr(filObj, inl2, k2.Field("Contype")) = 1;
            *(int*)FieldAddr(filObj, inl2, k2.Field("Conaffinity")) = type == 2 ? 2 : 1;
            *(int*)FieldAddr(filObj, inl2, k2.Field("Group")) = 3;
            // the surface: an object grips like the snow, a box is slippery, a rail slides almost without friction (the game's slippery contact settings use 0.0001)
            var fFr = k.Field("Friction"); var a3 = FieldAddr(setObj, inl, fFr); var inl3 = fFr.TypeClass.IsValueType; var k3 = fFr.TypeClass;
            var frObj = inl3 ? a3 : *(nint*)a3;
            if (frObj != 0)
            {
                *(float*)FieldAddr(frObj, inl3, k3.Field("Sliding")) = 0.0001f;   // every placed object of the game is this slippery
                *(float*)FieldAddr(frObj, inl3, k3.Field("Torsional")) = 0.0001f;
                *(float*)FieldAddr(frObj, inl3, k3.Field("Rolling")) = 0.0001f;
            }
            // contact starts a little before the surface: the rider no longer sinks into the boxes
            var fSv = k.Field("Solver"); var a4 = FieldAddr(setObj, inl, fSv); var inl4 = fSv.TypeClass.IsValueType; var k4 = fSv.TypeClass;
            var svObj = inl4 ? a4 : *(nint*)a4;
            if (svObj != 0) *(float*)FieldAddr(svObj, inl4, k4.Field("Margin")) = 0f;
        }
        catch (Exception e) { Log("filter: " + e.Message); }
    }

    /// <summary>The boxes shown as see-through blocks while "Show the boxes" is on (the chosen box in a stronger colour), to size them by eye.</summary>
    static CustomInstance? editSel; static float editAt;
    /// <summary>Called every frame by the edit window: the boxes of this object may be drawn.</summary>
    static CustomInstance? savePending;
    internal static void Editing(CustomInstance o) { editSel = o; editAt = Unity.Time; savePending = o; }
    static void VisTick(CustomInstance i, Col c)
    {
        var want = i.ColShow && i.ColType != 0 && i.Visible && i.W == null && editSel == i && Unity.Time - editAt < 0.3f;   // drawn only while this object is open in the edit window
        if (!want) { if (c.Vis.Count > 0) DisposeAll(c.Vis); c.VisSig = ""; return; }
        if (c.Vis.Count != i.ColBoxes.Count || c.VisRound != (i.ColType == 2) || c.Vis.Any(v => Unity.IsNull(v.Target))) { DisposeAll(c.Vis); c.VisSig = ""; c.VisRound = i.ColType == 2; foreach (var _ in i.ColBoxes) { if (MakeVis(c.VisRound) is { } v) c.Vis.Add(v); } }
        var rot = RotOf(i); var colorDirty = c.VisSig != "x"; c.VisSig = "x"; if (colorDirty) c.VisSigs.Clear();
        for (var k = 0; k < c.Vis.Count && k < i.ColBoxes.Count; k++)
        {
            var b = i.ColBoxes[k];
            var pos = i.Pos + CustomObjectsStore.Rotate(rot, new Vector3(b[0] * i.Scale * i.Sx, b[1] * i.Scale * i.Sy, b[2] * i.Scale * i.Sz));
            var size = new Vector3(Math.Max(0.01f, b[3] * i.Scale * i.Sx), Math.Max(0.01f, b[4] * i.Scale * i.Sy), Math.Max(0.01f, b[5] * i.Scale * i.Sz));
            if (c.VisRound)
            {   // a rail is round (a capsule along the box's long side): drawn as a round tube of the same radius and length, not as the box
                var (grot, rad, half) = RailShape(b, i.Scale, BoxRot(b, rot)); var cpos = PiecePos(i, b, rot, true, rad); var csize = new Vector3(rad * 2f, half + rad, rad * 2f);
                Unity.Call(c.Vis[k].Transform, "set_position", (nint)(&cpos)); Unity.Call(c.Vis[k].Transform, "set_rotation", (nint)(&grot)); Unity.Call(c.Vis[k].Transform, "set_localScale", (nint)(&csize));
            }
            else
            { Unity.Call(c.Vis[k].Transform, "set_position", (nint)(&pos)); var vrot = BoxRot(b, rot); Unity.Call(c.Vis[k].Transform, "set_rotation", (nint)(&vrot)); Unity.Call(c.Vis[k].Transform, "set_localScale", (nint)(&size)); }
            var sel = k == i.ColSel; var a0 = sel ? 0.55f : 0.28f;
            var col = i.ColType == 2 ? new Color(1f, 0.5f, 0.05f, a0) : i.ColType == 3 ? new Color(0.2f, 0.55f, 1f, a0) : new Color(0.2f, 0.9f, 0.3f, a0);   // rail orange, box blue, object green
            var csig = $"{i.ColType}|{sel}|{k}"; if (c.VisSig.Length > 0 && c.VisSigs.TryGetValue(k, out var old) && old == csig && !colorDirty) continue;
            c.VisSigs[k] = csig;
            try { var rend = Unity.GetComponentsInChildren(c.Vis[k].Target, Unity.Class("UnityEngine.Renderer"), true); if (rend.Length > 0) { var m = Unity.Call(rend[0], "get_sharedMaterial"); if (m != 0) Unity.Call(m, "set_color", (nint)(&col)); } } catch { }
        }
    }
    // ---------------------------------------------------------------- highlight of the aimed (selectable) placed object
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Bnd { public Vector3 C, E; }
    static OwnedGameObject? hl; static float hlStamp;
    /// <summary>The placed object that can be selected (aimed at) is wrapped in a soft glowing box; null removes it.</summary>
    internal static void Highlight(CustomInstance? o)
    {
        if (o == null || o.Root == null || Unity.IsNull(o.Root.Target) || !o.Visible) { if (hl != null) { try { hl.Dispose(); } catch { } hl = null; } return; }
        if (Unity.Time - editAt < 0.3f) { if (hl != null) { try { hl.Dispose(); } catch { } hl = null; } return; }   // hidden while the object is edited
        hlStamp = RealNow;
        if (hl == null || Unity.IsNull(hl.Target)) { hl = MakeVis(); if (hl == null) return; }
        Vector3 mn = new(float.MaxValue, float.MaxValue, float.MaxValue), mx = new(float.MinValue, float.MinValue, float.MinValue); var any = false;
        foreach (var r in Unity.GetComponentsInChildren(o.Root.Target, Unity.Class("UnityEngine.Renderer"), true))
        {
            try
            {
                var b = Unity.Call<Bnd>(r, "get_bounds");
                mn = new(Math.Min(mn.X, b.C.X - b.E.X), Math.Min(mn.Y, b.C.Y - b.E.Y), Math.Min(mn.Z, b.C.Z - b.E.Z));
                mx = new(Math.Max(mx.X, b.C.X + b.E.X), Math.Max(mx.Y, b.C.Y + b.E.Y), Math.Max(mx.Z, b.C.Z + b.E.Z)); any = true;
            }
            catch { }
        }
        if (!any) { mn = new(o.Pos.X - 0.3f, o.Pos.Y - 0.3f, o.Pos.Z - 0.3f); mx = new(o.Pos.X + 0.3f, o.Pos.Y + 0.3f, o.Pos.Z + 0.3f); }
        var pad = 0.04f;
        var pos = new Vector3((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, (mn.Z + mx.Z) / 2);
        var size = new Vector3(Math.Max(0.1f, mx.X - mn.X + pad), Math.Max(0.1f, mx.Y - mn.Y + pad), Math.Max(0.1f, mx.Z - mn.Z + pad));
        var id = new Quaternion(0, 0, 0, 1);
        Unity.Call(hl.Transform, "set_position", (nint)(&pos)); Unity.Call(hl.Transform, "set_rotation", (nint)(&id)); Unity.Call(hl.Transform, "set_localScale", (nint)(&size));
        try
        {
            var a = 0.16f + 0.09f * (float)Math.Sin(RealNow * 6f); var col = new Color(0.35f, 0.85f, 1f, a);
            var rend = Unity.GetComponentsInChildren(hl.Target, Unity.Class("UnityEngine.Renderer"), true);
            if (rend.Length > 0) { var m = Unity.Call(rend[0], "get_sharedMaterial"); if (m != 0) Unity.Call(m, "set_color", (nint)(&col)); }
        }
        catch { }
    }
    static OwnedGameObject? MakeVis(bool round = false)
    {
        var type = round ? 2 : 3;   // a cylinder for a rail, a cube for the others
        var raw = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&type));
        if (raw == 0 || Unity.IsNull(raw)) return null;
        foreach (var k in Unity.GetComponentsInChildren(raw, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(k); } catch { } }
        var rend = Unity.GetComponent(raw, Unity.Class("UnityEngine.Renderer"));
        var sh = Unity.Class("UnityEngine.Shader").Method("Find", 1).Invoke(0, Il2Cpp.String("Sprites/Default"));
        if (rend != 0 && sh != 0 && !Unity.IsNull(sh))
        {
            var mk = Unity.Class("UnityEngine.Material"); var m = mk.New(); mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
            Unity.Call(rend, "set_sharedMaterial", m);
            var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off));
        }
        var root = OwnedGameObject.Create("Hank.CollisionBox");   // the cube lives under it: it goes when the root goes
        var no = (byte)0; var tr = Unity.Transform(raw); Unity.Call(tr, "SetParent", root.Transform, (nint)(&no));
        var zero = new Vector3(0, 0, 0); var one = new Vector3(1, 1, 1); var id = new Quaternion(0, 0, 0, 1);
        Unity.Call(tr, "set_localPosition", (nint)(&zero)); Unity.Call(tr, "set_localScale", (nint)(&one)); Unity.Call(tr, "set_localRotation", (nint)(&id));
        return root;
    }

    // ---------------------------------------------------------------- what the game's own geoms look like (to make rails grindable like the game's)
    internal static void ProbeReset() { probed = false; probeAt = 0; }
    /// <summary>A new scene: every pointer to an object of the old scene is forgotten (the old objects are gone, using them again crashes the game).</summary>
    internal static void SceneReset()
    {
        try
        {
            cols.Clear(); tmplCache = 0; tmplRetryAt = 0; ourClones.Clear(); railSeen.Clear(); railScanAt = 0; cloned = false; prefabTried = false;
            seedTried = false; railRetryAt = 0; editSel = null; savePending = null; rebuild = false; hl = null; hlStamp = 0; probed = false; probeAt = 0; autoCache.Clear();
        }
        catch (Exception e) { Log("scene reset: " + e.Message); }
    }
    static bool cloned, prefabTried;
    static readonly HashSet<nint> railSeen = new(); static float railScanAt;
    /// <summary>A rail of the game placed in the map (with the game's own Object Placer) is written into the log once: where it is, its scripts and its colliders, to copy how it works.</summary>
    /// <summary>Real seconds (the game's own clock stops while it is paused or in free look).</summary>
    static float RealNow => Environment.TickCount64 / 1000f;
    static void RailWatch()
    {
        if (RealNow < railScanAt || railSeen.Count >= 4) return;
        railScanAt = RealNow + 5f;
        if (!cloned && !prefabTried)
        {
            var mine = cols.Values.FirstOrDefault(x => x.Type == 2 && x.Parent != null && !Unity.IsNull(x.Parent.Target));
            if (mine != null)
            {
                prefabTried = true;
                try
                {
                    // no game rail in the map: look for the game's rail objects in memory (prefabs included) and copy one next to ours
                    var all = Il2Cpp.ArrayObjects(Unity.Class("UnityEngine.Resources").Method("FindObjectsOfTypeAll", 1).Invoke(0, Il2Cpp.RequireClass("Assembly-CSharp.dll", "bp").SystemType));
                    var names = new List<string>(); nint pick = 0;
                    foreach (var b in all) { var g = Unity.Call(b, "get_gameObject"); var nm = Unity.Name(g); names.Add(nm); if (pick == 0 && nm.ToLowerInvariant().Contains("rail") && !nm.StartsWith("Hank.") && Unity.Call(Unity.Transform(g), "get_parent") is var pp && (pp == 0 || Unity.IsNull(pp) || !Unity.Name(pp).StartsWith("Hank."))) pick = g; }
                    Log($"bo objects in memory ({all.Length}): " + string.Join(", ", names.Distinct().Take(40)));
                    if (pick != 0)
                    {
                        var copy = Unity.Instantiate(pick); var on = (byte)1; Unity.Call(copy, "SetActive", (nint)(&on));
                        var ct = Unity.Transform(copy); var mp = Unity.Position(mine.Parent.Transform); var cp = new Vector3(mp.X + 6f, mp.Y + 1f, mp.Z + 6f);
                        Unity.Call(ct, "set_position", (nint)(&cp));
                        cloned = true; rebuild = true; changeAt = Unity.Time - 1f; lastRebuild = Unity.Time - 1f;
                        Log($"rail copy of '{Unity.Name(pick)}' made from memory at {cp.X:0.0},{cp.Y:0.0},{cp.Z:0.0}; physics rebuild asked");
                    }
                    else Log("no game rail found in memory");
                }
                catch (Exception e) { Log("rail copy from memory: " + e.Message); }
            }
        }
        foreach (var g in MjGeom.Live())
        {
            if (g.IsNull || Unity.IsNull(g.Ptr)) continue;
            var go = Unity.Call(g.Ptr, "get_gameObject"); var tr = Unity.Transform(go);
            var par = Unity.Call(tr, "get_parent"); if (par == 0 || Unity.IsNull(par)) continue;
            var name = Unity.Name(par);
            if (Unity.Name(go).StartsWith("Hank.") || name.StartsWith("Hank.") || !name.ToLowerInvariant().Contains("rail") || railSeen.Contains(par)) continue;
            railSeen.Add(par);
            var p = Unity.Position(tr);
            Log($"game rail seen: {name} at {p.X:0.0},{p.Y:0.0},{p.Z:0.0}: written to the log");
            ProbeNear(p, 6f, name);
            // experiment: a copy of this very rail, 6 m to the side. If the rider magnetizes on the copy, the components are enough (and ours lack something); if not, the game registers its rails at placement time.
            if (!cloned)
            {
                cloned = true;
                try
                {
                    var rootGo = Unity.Call(par, "get_gameObject"); var copy = Unity.Instantiate(rootGo);
                    var ct = Unity.Transform(copy); var cp = Unity.Position(ct); cp = new Vector3(cp.X + 6f, cp.Y, cp.Z + 6f);
                    Unity.Call(ct, "set_position", (nint)(&cp));
                    Log($"rail copy made 6 m beside {name} (at {cp.X:0.0},{cp.Y:0.0},{cp.Z:0.0}); physics rebuild asked");
                    rebuild = true; changeAt = Unity.Time - 1f;
                }
                catch (Exception e) { Log("rail copy: " + e.Message); }
            }
            break;
        }
    }
    static string ColDesc(nint c)
    {
        var n = Il2Cpp.ClassOf(c).FullName; var r = "";
        void Try(string label, Func<string> f) { try { r += " " + label + " " + f(); } catch (Exception e) { r += " " + label + " ?"; } }
        Try("enabled", () => Unity.Call<bool>(c, "get_enabled").ToString()); Try("trigger", () => Unity.Call<bool>(c, "get_isTrigger").ToString());
        if (n.EndsWith("CapsuleCollider")) { Try("dir", () => Unity.Call<int>(c, "get_direction").ToString()); Try("radius", () => Unity.Call<float>(c, "get_radius").ToString("0.###")); Try("height", () => Unity.Call<float>(c, "get_height").ToString("0.###")); Try("center", () => { var ce = Unity.Call<Vector3>(c, "get_center"); return $"{ce.X:0.##},{ce.Y:0.##},{ce.Z:0.##}"; }); }
        else if (n.EndsWith("BoxCollider")) Try("size", () => { var sz = Unity.Call<Vector3>(c, "get_size"); return $"{sz.X:0.##},{sz.Y:0.##},{sz.Z:0.##}"; });
        Try("material", () => { var m = Unity.Call(c, "get_sharedMaterial"); return m == 0 || Unity.IsNull(m) ? "none" : Unity.Name(m); });
        return r;
    }
    static void ProbeTick()
    {
        if (probed) return;
        if (probeAt == 0) probeAt = RealNow + 25f;
        if (RealNow < probeAt) return;
        probed = true;
        try { Probe(); } catch (Exception e) { Log("probe: " + e.Message); }
    }
    /// <summary>Writes into the log the physics geoms of the map grouped by name, with their components and settings: rails and boxes first.</summary>
    internal static void Probe()
    {
        var geoms = MjGeom.Live();
        Log($"probe: {geoms.Length} physics geoms in the scene");
        var groups = new Dictionary<string, (int N, nint G)>();
        foreach (var g in geoms)
        {
            if (g.IsNull || Unity.IsNull(g.Ptr)) continue;
            var go = Unity.Call(g.Ptr, "get_gameObject"); var key = Stem(Unity.Name(go)) + " | parent " + Stem(Unity.Name(Unity.Call(Unity.Call(Unity.Transform(go), "get_parent") is var p && p != 0 ? p : Unity.Transform(go), "get_gameObject")));
            groups[key] = groups.TryGetValue(key, out var e) ? (e.N + 1, e.G) : (1, g.Ptr);
        }
        bool Hot(string k) { var s = k.ToLowerInvariant(); return s.Contains("rail") || s.Contains("box") || s.Contains("grind") || s.Contains("pipe") || s.Contains("bar") || s.Contains("ledge") || s.Contains("curb") || s.Contains("fun"); }
        var shown = 0;
        foreach (var kv in groups.OrderByDescending(k => Hot(k.Key)).ThenByDescending(k => k.Value.N))
        {
            if (shown++ >= (Hot(kv.Key) ? 40 : 15)) { if (!Hot(kv.Key)) break; else continue; }
            var go = Unity.Call(kv.Value.G, "get_gameObject");
            var comps = Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Component"), true).Where(c => Unity.Call(c, "get_gameObject") == go).Select(c => Il2Cpp.ClassOf(c).FullName);
            string desc; try { desc = Inspect.Describe(kv.Value.G, 3).ToJsonString(); } catch (Exception e) { desc = "(" + e.Message + ")"; }
            if (desc.Length > 1800) desc = desc[..1800] + "...";
            Log($"probe: [{kv.Value.N}x] {kv.Key} | layer {Unity.Call<int>(go, "get_layer")} | components: {string.Join(", ", comps)} | geom: {desc}");
        }
        Log("probe: done. Send this log to adapt rails.");
    }
    /// <summary>Writes into the log every physics geom of the game within <paramref name="radius"/> metres of a point (put the object next to a rail or a box of the game): where it is, its place in the hierarchy,
    /// the components of the object and of its parents, the shape, the filtering and the friction. This is how the game's own rails and boxes are copied.</summary>
    internal static void ProbeNear(Vector3 centre, float radius, string label)
    {
        try
        {
            var found = new List<(float D, nint G)>();
            foreach (var g in MjGeom.Live())
            {
                if (g.IsNull || Unity.IsNull(g.Ptr)) continue;
                var go = Unity.Call(g.Ptr, "get_gameObject"); var name = Unity.Name(go);
                if (name.StartsWith("Hank.")) continue;
                var tr = Unity.Transform(go); var p = Unity.Position(tr);
                var d = MathF.Sqrt((p.X - centre.X) * (p.X - centre.X) + (p.Y - centre.Y) * (p.Y - centre.Y) + (p.Z - centre.Z) * (p.Z - centre.Z));
                if (d > radius) continue;
                found.Add((d, g.Ptr));
            }
            Log($"probe near {label}: {found.Count} game geom(s) within {radius:0} m of {centre.X:0.0},{centre.Y:0.0},{centre.Z:0.0}");
            var n = 0;
            foreach (var (d, g) in found.OrderBy(f => f.D))
            {
                if (n++ >= 60) break;
                var go = Unity.Call(g, "get_gameObject"); var tr = Unity.Transform(go);
                var path = new List<string>(); var t = tr; for (var k = 0; k < 5 && t != 0 && !Unity.IsNull(t); k++) { path.Insert(0, Unity.Name(t)); t = Unity.Call(t, "get_parent"); }
                string Comps(nint obj) => string.Join(",", Unity.GetComponentsInChildren(obj, Unity.Class("UnityEngine.Component"), true).Where(c => Unity.Call(c, "get_gameObject") == obj).Select(c => Il2Cpp.ClassOf(c).FullName.Replace("UnityEngine.", "").Replace("Mujoco.", "Mj.")));
                var par = Unity.Call(tr, "get_parent"); var parGo = par != 0 && !Unity.IsNull(par) ? Unity.Call(par, "get_gameObject") : 0;
                var root = Unity.Call(tr, "get_root"); var rootGo = root != 0 && !Unity.IsNull(root) ? Unity.Call(root, "get_gameObject") : 0;
                string desc; try { desc = Inspect.Describe(g, 3).ToJsonString(); } catch (Exception e) { desc = "(" + e.Message + ")"; }
                string Pick(string key) { var m = System.Text.RegularExpressions.Regex.Match(desc, "\"" + key + "\":\\{[^{}]*(\\{[^{}]*\\}[^{}]*)*\\}"); return m.Success ? m.Value.Replace("\"$type\":", "").Replace("\"UnityEngine.", "\"") : "?"; }
                var st = System.Text.RegularExpressions.Regex.Match(desc, "\"ShapeType\":(\\d+)"); var si = st.Success ? int.Parse(st.Groups[1].Value) : -1;
                ReadShapes(); var shapeKey = shapeNames.TryGetValue(si, out var shn) ? shn : si switch { 0 => "Sphere", 1 => "Capsule", 2 => "Cylinder", 3 => "Box", 4 => "Ellipsoid", 5 => "Plane", 6 => "Mesh", _ => "Box" };
                var q = Unity.Call<Quaternion>(tr, "get_rotation"); var sc = Unity.Call<Vector3>(tr, "get_lossyScale"); var pos = Unity.Position(tr);
                Log($"probe near: #{n} {d:0.0} m | {string.Join("/", path)} | layer {Unity.Call<int>(go, "get_layer")} | pos {pos.X:0.00},{pos.Y:0.00},{pos.Z:0.00} rot {q.X:0.00},{q.Y:0.00},{q.Z:0.00},{q.W:0.00} scale {sc.X:0.00},{sc.Y:0.00},{sc.Z:0.00} | "
                    + $"components: {Comps(go)} | parent components: {(parGo != 0 ? Comps(parGo) : "-")} | root components: {(rootGo != 0 ? Comps(rootGo) : "-")} | shape {si} {shapeKey} {Pick(shapeKey)} | {Pick("Filtering")} | {Pick("Friction")} | Margin {System.Text.RegularExpressions.Regex.Match(desc, "\"Margin\":([-0-9.eE]+)").Groups[1].Value}");
                if (label.StartsWith("rail")) Log($"probe near: #{n} full geom: " + (desc.Length > 3800 ? desc[..3800] : desc));
                // the game's own scripts on the object and its parent (obfuscated names): their fields
                foreach (var host in new[] { go, parGo })
                {
                    if (host == 0) continue;
                    foreach (var c in Unity.GetComponentsInChildren(host, Unity.Class("UnityEngine.Component"), true).Where(c => Unity.Call(c, "get_gameObject") == host))
                    {
                        var cn = Il2Cpp.ClassOf(c).FullName; if ((cn.StartsWith("UnityEngine.") && !cn.EndsWith("Collider")) || cn.StartsWith("Mujoco.")) continue;
                        string cd; try { cd = cn.EndsWith("Collider") ? ColDesc(c) : Inspect.Describe(c, 2).ToJsonString(); } catch (Exception e) { cd = "(" + e.Message + ")"; }
                        if (cd.Length > 900) cd = cd[..900] + "...";
                        Log($"probe near: #{n} script {cn}: {cd}");
                    }
                }
            }
            Log("probe near: done");
        }
        catch (Exception e) { Log("probe near: " + e.Message); }
    }
    static string Stem(string s) { s = System.Text.RegularExpressions.Regex.Replace(s ?? "", @"\(Clone\)|[\s_\-\.]*\d+", ""); return s.Length == 0 ? "(no name)" : s; }
}
