using System.Runtime.InteropServices;
using Jibbers.Interop.Game;
using Jibbers.Interop.Mujoco;
using Jibbers.Sdk;
using Jibbers.Sdk.Interop;
using Jibbers.Sdk.Runtime;
using Jibbers.Sdk.Symbols;

namespace HankModPack;

/// <summary>
/// The winch (tow rope): a custom object with a drum, a flat strap (a simulated rope that sags and lies on the snow) and a tow handle.
/// Walk up to the handle and press L1 or R1: you hold it and the winch reels you in at the speed set in the object's settings
/// (R2 in the object dropper). L1 / R1 again lets go; at the winch you are let go too and the handle goes back out to where it was.
/// The rope goes out of the winch along the object's forward direction (the way the object faces when it is placed).
/// The pull is applied to the rider's own bodies in the physics engine (MuJoCo) every physics step, as an acceleration along the rope.
/// </summary>
internal sealed unsafe class WinchState
{
    public float Speed = 8f, Pull = 40f, Len = 40f, Grab = 3.5f, Wait = 2f;   // Wait: seconds the let-go handle stays at the winch before going back out
    public int Hand = 2;                           // 0 left hand, 1 right hand, 2 both
    public const int N = 40;                       // strap segments
    public bool Built;
    public nint DrumPivot, HandleTr;
    public nint[] Seg = new nint[N];
    public nint TubeMesh;                          // the rope: one continuous tube rebuilt every frame (no joints)
    public Vector3[] TubeV = new Vector3[(N + 1) * (Tube.S + 1)], TubeN = new Vector3[(N + 1) * (Tube.S + 1)]; public Vector2[] TubeUv = new Vector2[(N + 1) * (Tube.S + 1)];
    public OwnedGameObject? Handle, Rope, Marker;
    public Vector3[] P = new Vector3[N + 1], Prev = new Vector3[N + 1];
    public bool RopeInit; public float VY, FallT; public bool Reeled; public float ReeledAt;   // Reeled: the let-go handle has reached the winch and now goes back out
    public int Mode;                               // 0 idle, 1 pulling, 2 handle going back out
    public Vector3 Lean; public readonly List<(Vector3 Hip, Vector3 Top, Vector3 Lean, float Blend, float Drum, bool Back)> Rec = new(); public float Blend, DrumAngle, DrumRate, GrabTime, HintAt = -99f, LastDist;
    public Vector3 Top, LastRider;
    public bool TopInit;
    public void Dispose0()
    {
        try { Handle?.Dispose(); } catch { }
        try { Rope?.Dispose(); } catch { }
        try { Marker?.Dispose(); } catch { }
        Handle = null; Rope = null; Marker = null; Built = false; HandleTr = 0;
        if (TubeMesh != 0) { try { Unity.Destroy(TubeMesh); } catch { } TubeMesh = 0; }
    }
    public void Dispose()
    {
        Dispose0(); DrumPivot = 0;
        if (Mode == 1) Winch.Release("removed");
        Mode = 0;
    }
}

/// <summary>The rope as ONE tube along the simulated points: round section, texture running along it, so there is no joint to see.</summary>
internal static unsafe class Tube
{
    internal const int S = 8; const float Radius = 0.012f, TexLen = 0.12f;
    internal static nint Create(WinchState w)
    {
        try
        {
            var N = WinchState.N; var tri = new List<int>();
            for (var i = 0; i < N; i++)
                for (var k = 0; k < S; k++)
                {
                    int a = i * (S + 1) + k, b = a + 1, c = a + S + 1, d = c + 1;
                    tri.AddRange(new[] { a, c, b, b, c, d, a, b, c, b, d, c });   // both windings: seen from any side
                }
            var mk = Unity.Class("UnityEngine.Mesh"); var mesh = mk.New(); mk.Method(".ctor", 0).Invoke(mesh);
            Unity.Call(mesh, "MarkDynamic");
            var vc = (N + 1) * (S + 1);
            CustomObjectsStore.SetArr(mesh, "set_vertices", Unity.Class("UnityEngine.Vector3"), new Vector3[vc]);
            CustomObjectsStore.SetArr(mesh, "set_triangles", Il2Cpp.RequireClass("mscorlib.dll", "System.Int32"), tri.ToArray());
            return mesh;
        }
        catch (Exception e) { CustomObjectsStore.LogPublic("winch: rope tube: " + e.Message); return 0; }
    }
    static Vector3 Cross(Vector3 a, Vector3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static Vector3 Nrm(Vector3 v, Vector3 d) { var l = MathF.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z); return l < 1e-6f ? d : new Vector3(v.X / l, v.Y / l, v.Z / l); }
    internal static void Update(WinchState w)
    {
        if (w.TubeMesh == 0 || Unity.IsNull(w.TubeMesh)) return;
        var N = WinchState.N; var along = 0f; Vector3 prevRight = new(1, 0, 0);
        for (var i = 0; i <= N; i++)
        {
            var p0 = w.P[Math.Max(i - 1, 0)]; var p1 = w.P[Math.Min(i + 1, N)];
            var t = Nrm(new Vector3(p1.X - p0.X, p1.Y - p0.Y, p1.Z - p0.Z), new Vector3(0, 0, 1));
            // a frame carried along the rope (no sudden twist): the previous "right" made perpendicular to the new direction
            var r = new Vector3(prevRight.X - t.X * (prevRight.X * t.X + prevRight.Y * t.Y + prevRight.Z * t.Z), prevRight.Y - t.Y * (prevRight.X * t.X + prevRight.Y * t.Y + prevRight.Z * t.Z), prevRight.Z - t.Z * (prevRight.X * t.X + prevRight.Y * t.Y + prevRight.Z * t.Z));
            r = Nrm(r, Nrm(Cross(new Vector3(0, 1, 0), t), new Vector3(1, 0, 0)));
            prevRight = r; var u = Cross(t, r);
            if (i > 0) { var q = w.P[i - 1]; var d = w.P[i]; along += MathF.Sqrt((d.X - q.X) * (d.X - q.X) + (d.Y - q.Y) * (d.Y - q.Y) + (d.Z - q.Z) * (d.Z - q.Z)); }
            for (var k = 0; k <= S; k++)
            {
                var ang = k * 2f * MathF.PI / S; var c = MathF.Cos(ang); var sn = MathF.Sin(ang);
                var n = new Vector3(r.X * c + u.X * sn, r.Y * c + u.Y * sn, r.Z * c + u.Z * sn);
                var id = i * (S + 1) + k;
                w.TubeV[id] = new Vector3(w.P[i].X + n.X * Radius, w.P[i].Y + n.Y * Radius, w.P[i].Z + n.Z * Radius);
                w.TubeN[id] = n; w.TubeUv[id] = new Vector2(k / (float)S, along / TexLen);
            }
        }
        var m = w.TubeMesh;
        CustomObjectsStore.SetArr(m, "set_vertices", Unity.Class("UnityEngine.Vector3"), w.TubeV);
        CustomObjectsStore.SetArr(m, "set_normals", Unity.Class("UnityEngine.Vector3"), w.TubeN);
        CustomObjectsStore.SetArr(m, "set_uv", Unity.Class("UnityEngine.Vector2"), w.TubeUv);
        Unity.Call(m, "RecalculateBounds");
        // the tube is in world coordinates: its object stays at the origin
        var tr = w.Seg[0]; if (tr != 0 && !Unity.IsNull(tr))
        { var z = new Vector3(0, 0, 0); var q = new Quaternion(0, 0, 0, 1); var one = new Vector3(1, 1, 1); Unity.Call(tr, "set_position", (nint)(&z)); Unity.Call(tr, "set_rotation", (nint)(&q)); Unity.Call(tr, "set_localScale", (nint)(&one)); }
    }
}

internal static unsafe class Winch
{
    internal const string Name = "Winch (tow rope)";
    static void Log(string m) => CustomObjectsStore.LogPublic("winch: " + m);

    // ------------------------------------------------------------------ small maths
    static float Dot(Vector3 a, Vector3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    static Vector3 Cross(Vector3 a, Vector3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    static float Len(Vector3 a) => MathF.Sqrt(Dot(a, a));
    static Vector3 Norm(Vector3 a, Vector3 fallback) { var l = Len(a); return l < 1e-5f ? fallback : new Vector3(a.X / l, a.Y / l, a.Z / l); }
    static Vector3 Lerp(Vector3 a, Vector3 b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
    static Quaternion LookRot(Vector3 d)
    {
        var n = Norm(d, new Vector3(0, 0, 1));
        var yaw = MathF.Atan2(n.X, n.Z) * 180f / MathF.PI; var pitch = -MathF.Asin(Math.Clamp(n.Y, -1f, 1f)) * 180f / MathF.PI;
        return CustomObjectsStore.Mul(CustomObjectsStore.Euler(0, yaw, 0), CustomObjectsStore.Euler(pitch, 0, 0));
    }
    /// <summary>The rotation whose local X / Y / Z axes are x, y, z (unit, perpendicular, right handed).</summary>
    static Quaternion FromBasis(Vector3 x, Vector3 y, Vector3 z)
    {
        float m00 = x.X, m10 = x.Y, m20 = x.Z, m01 = y.X, m11 = y.Y, m21 = y.Z, m02 = z.X, m12 = z.Y, m22 = z.Z;
        var tr = m00 + m11 + m22; float qx, qy, qz, qw;
        if (tr > 0f) { var s = MathF.Sqrt(tr + 1f) * 2f; qw = 0.25f * s; qx = (m21 - m12) / s; qy = (m02 - m20) / s; qz = (m10 - m01) / s; }
        else if (m00 > m11 && m00 > m22) { var s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f; qw = (m21 - m12) / s; qx = 0.25f * s; qy = (m01 + m10) / s; qz = (m02 + m20) / s; }
        else if (m11 > m22) { var s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f; qw = (m02 - m20) / s; qx = (m01 + m10) / s; qy = 0.25f * s; qz = (m12 + m21) / s; }
        else { var s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f; qw = (m10 - m01) / s; qx = (m02 + m20) / s; qy = (m12 + m21) / s; qz = 0.25f * s; }
        return new Quaternion(qx, qy, qz, qw);
    }

    // ------------------------------------------------------------------ the pieces (unlit flat colours, like the other custom objects)
    static readonly Dictionary<int, nint> mats = new();
    internal static nint MatShape(float r, float g, float b) => Mat(r, g, b);
    internal static nint PrimShape(nint parent, int type, out nint rend)
    {
        var tr = Prim(parent, type, new Vector3(0, 0, 0), new Vector3(1, 1, 1), Id, (0.5f, 0.5f, 0.5f)); rend = 0;
        if (tr != 0) { var go = Unity.Call(tr, "get_gameObject"); rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer")); }
        return tr;
    }
    static nint Mat(float r, float g, float b)
    {
        var key = ((int)(r * 255) << 16) | ((int)(g * 255) << 8) | (int)(b * 255);
        if (mats.TryGetValue(key, out var m) && m != 0 && !Unity.IsNull(m)) return m;
        var sh = Unity.Class("UnityEngine.Shader").Method("Find", 1).Invoke(0, Il2Cpp.String("Sprites/Default"));
        if (sh == 0 || Unity.IsNull(sh)) return 0;
        var mk = Unity.Class("UnityEngine.Material"); m = mk.New(); mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
        var c = new Color(r, g, b, 1f); Unity.Call(m, "set_color", (nint)(&c));
        return mats[key] = m;
    }
    /// <summary>A primitive (0 sphere, 2 cylinder, 3 cube) under <paramref name="parent"/>; returns its transform.</summary>
    static nint Prim(nint parent, int type, Vector3 pos, Vector3 scale, Quaternion rot, (float R, float G, float B) col, bool visible = true)
    {
        var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&type));
        if (go == 0 || Unity.IsNull(go)) return 0;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }
        var tr = Unity.Transform(go); var no = (byte)0;
        Unity.Call(tr, "SetParent", parent, (nint)(&no));
        Unity.Call(tr, "set_localPosition", (nint)(&pos)); Unity.Call(tr, "set_localScale", (nint)(&scale)); Unity.Call(tr, "set_localRotation", (nint)(&rot));
        var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
        if (rend != 0)
        {
            var m = Mat(col.R, col.G, col.B); if (m != 0) Unity.Call(rend, "set_sharedMaterial", m);
            var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off));
            if (!visible) { var f = (byte)0; Unity.Call(rend, "set_enabled", (nint)(&f)); }
        }
        return tr;
    }
    static readonly Quaternion Id = new(0, 0, 0, 1);
    static readonly (float, float, float) Dark = (0.13f, 0.13f, 0.14f), Steel = (0.42f, 0.44f, 0.47f), Yellow = (0.96f, 0.76f, 0.08f), Strap = (0.95f, 0.55f, 0.08f), Orange = (1.0f, 0.36f, 0.04f), Wood = (0.27f, 0.15f, 0.07f), Black = (0.04f, 0.04f, 0.05f);

    // ---- the models of the winch and of the rope (embedded in the mod: textured .obj + .jpg)
    static nint bodyMesh, drumMesh, ropeMesh, winchMat, ropeMat;
    const float DrumY = 0.5827f, DrumR = 0.5414f, RopeT = 0.028f, ExitY = 0.65f, ExitZ = -1.56f;   // the rope comes out of the red end of the winch
    static string[] ResLines(string name)
    {
        using var st = typeof(Winch).Assembly.GetManifestResourceStream("HankModPack.winch." + name)!;
        using var rd = new System.IO.StreamReader(st); return rd.ReadToEnd().Split('\n');
    }
    static byte[] ResBytes(string name)
    {
        using var st = typeof(Winch).Assembly.GetManifestResourceStream("HankModPack.winch." + name)!;
        using var ms = new System.IO.MemoryStream(); st.CopyTo(ms); return ms.ToArray();
    }
    static nint TexMat(string jpg)
    {
        var tex = CustomObjectsStore.LoadPng(ResBytes(jpg)); if (tex == 0) return 0;
        // an opaque shader (the transparent "Sprites/Default" drew the inside faces over the outside ones, so the models looked see-through and glitchy)
        var find = Unity.Class("UnityEngine.Shader").Method("Find", 1); nint sh = 0; var name = "";
        foreach (var n in new[] { "Universal Render Pipeline/Unlit", "Unlit/Texture", "Sprites/Default" })
        { sh = find.Invoke(0, Il2Cpp.String(n)); if (sh != 0 && !Unity.IsNull(sh)) { name = n; break; } sh = 0; }
        if (sh == 0) return 0;
        var mk = Unity.Class("UnityEngine.Material"); var m = mk.New(); mk.Method(".ctor", "UnityEngine.Shader").Invoke(m, sh);
        Unity.Call(m, "set_mainTexture", tex);
        try { mk.Method("SetTexture", "System.String", "UnityEngine.Texture").Invoke(m, Il2Cpp.String("_BaseMap"), tex); } catch { }
        try { var zero = 0f; mk.Method("SetFloat", "System.String", "System.Single").Invoke(m, Il2Cpp.String("_Cull"), (nint)(&zero)); } catch { }   // both sides drawn, whatever the winding
        Log("model shader: " + name);
        return m;
    }
    static bool Ok(nint p) => p != 0 && !Unity.IsNull(p);
    static void LoadAssets()
    {
        try
        {
            if (!Ok(bodyMesh)) bodyMesh = CustomObjectsStore.MeshFromLines(ResLines("winch_body.obj"));
            if (!Ok(drumMesh)) drumMesh = CustomObjectsStore.MeshFromLines(ResLines("winch_drum.obj"));
            if (!Ok(ropeMesh)) ropeMesh = CustomObjectsStore.MeshFromLines(ResLines("rope_seg.obj"));
            if (!Ok(winchMat))
            {
                try { winchMat = CustomObjectsStore.PbrMaterial(ResBytes("winch_base.jpg"), ResBytes("winch_normal.jpg"), ResBytes("winch_metallic.jpg"), ResBytes("winch_roughness.jpg")); if (Ok(winchMat)) Log("winch: lit material with the base, normal, metallic and roughness maps"); }
                catch (Exception e) { Log("winch maps: " + e.Message); winchMat = 0; }
                if (!Ok(winchMat)) winchMat = TexMat("winch_base.jpg");   // no lit shader: the flat colour texture
            }
            if (!Ok(ropeMat))
            {
                try { ropeMat = CustomObjectsStore.PbrMaterial(ResBytes("rope.jpg"), null, ResBytes("rope_metallic.png"), ResBytes("rope_roughness.png")); }   // a steel cable: metallic, fairly smooth
                catch (Exception e) { Log("rope material: " + e.Message); ropeMat = 0; }
                if (!Ok(ropeMat)) ropeMat = TexMat("rope.jpg");
            }
            Log($"models: body {Ok(bodyMesh)}, drum {Ok(drumMesh)}, rope {Ok(ropeMesh)}, textures {Ok(winchMat)}/{Ok(ropeMat)}");
        }
        catch (Exception e) { Log("models: " + e.Message); }
    }
    /// <summary>A child object drawing a mesh with a (textured) material.</summary>
    static nint MeshObj(nint parent, nint mesh, nint mat, Vector3 pos, Vector3 scale)
    {
        var type = 3; var go = Unity.CallStatic(Unity.Class("UnityEngine.GameObject"), "CreatePrimitive", (nint)(&type));
        if (go == 0 || Unity.IsNull(go)) return 0;
        foreach (var c in Unity.GetComponentsInChildren(go, Unity.Class("UnityEngine.Collider"), true)) { try { Unity.Destroy(c); } catch { } }
        var tr = Unity.Transform(go); var no = (byte)0; var rot = Id;
        var mf = Unity.GetComponent(go, Unity.Class("UnityEngine.MeshFilter")); if (mf != 0) Unity.Call(mf, "set_sharedMesh", mesh);
        Unity.Call(tr, "SetParent", parent, (nint)(&no));
        Unity.Call(tr, "set_localPosition", (nint)(&pos)); Unity.Call(tr, "set_localScale", (nint)(&scale)); Unity.Call(tr, "set_localRotation", (nint)(&rot));
        var rend = Unity.GetComponent(go, Unity.Class("UnityEngine.Renderer"));
        if (rend != 0) { Unity.Call(rend, "set_sharedMaterial", mat); var off = 0; Unity.Call(rend, "set_shadowCastingMode", (nint)(&off)); }
        return tr;
    }

    /// <summary>The winch's body (a child of the object's root, so it moves, turns and scales with the object).</summary>
    internal static void BuildModel(CustomInstance inst)
    {
        var w = inst.W ??= new WinchState();
        var root = inst.Root!.Transform;
        LoadAssets();
        w.DrumPivot = Prim(root, 3, new Vector3(0, DrumY, 0), new Vector3(1f, 1f, 1f), Id, Dark, visible: false);
        if (Ok(bodyMesh) && Ok(winchMat)) MeshObj(root, bodyMesh, winchMat, new Vector3(0, 0, 0), new Vector3(1, 1, 1));
        if (Ok(drumMesh) && Ok(winchMat)) MeshObj(w.DrumPivot, drumMesh, winchMat, new Vector3(0, 0, 0), new Vector3(1, 1, 1));   // the drum turns while it reels
        w.Built = false;   // the handle and the strap are built by the first Tick (they live in the world, not under the object)
    }

    static float repMissAt;

    static void BuildLoose(CustomInstance inst, WinchState w)
    {
        Log("build handle+strap #" + inst.Id + ": start");
        w.Dispose0();
        w.Handle = OwnedGameObject.Create("Hank.WinchHandle " + inst.Id);
        w.HandleTr = w.Handle.Transform;
        // a dark wooden handle with black end caps, the rope is tied to its middle
        Prim(w.HandleTr, 2, new Vector3(0, 0, 0), new Vector3(0.042f, 0.17f, 0.042f), CustomObjectsStore.Euler(0, 0, 90), Wood);
        Prim(w.HandleTr, 0, new Vector3(-0.172f, 0, 0), new Vector3(0.03f, 0.05f, 0.05f), Id, Black);
        Prim(w.HandleTr, 0, new Vector3(0.172f, 0, 0), new Vector3(0.03f, 0.05f, 0.05f), Id, Black);
        LoadAssets();
        Log("build handle+strap #" + inst.Id + ": handle done");
        w.Rope = OwnedGameObject.Create("Hank.WinchStrap " + inst.Id);
        w.TubeMesh = Tube.Create(w);
        Log("build handle+strap #" + inst.Id + ": strap mesh " + (w.TubeMesh != 0));
        w.Seg[0] = Ok(w.TubeMesh) && Ok(ropeMat) ? MeshObj(w.Rope.Transform, w.TubeMesh, ropeMat, new Vector3(0, 0, 0), new Vector3(1, 1, 1)) : Prim(w.Rope.Transform, 3, new Vector3(0, 0, 0), new Vector3(0.05f, 0.01f, 1f), Id, Strap);
        w.Built = true; w.RopeInit = false; w.TopInit = false;
        Log("build handle+strap #" + inst.Id + ": done");
    }

    // ------------------------------------------------------------------ input
    static float padStamp = -1; static bool grabEdge; static PadButton padPrev; static bool padInit; static float armedAt = -1; static PadButton armMask;
    /// <summary>The box around the winch's body (the generator), in the object's own space.</summary>
    static float[]? bodyBox;
    internal static bool BodyBox(out float[] box)
    {
        box = Array.Empty<float>();
        try
        {
            // read from the model's text: no engine call (a struct-returning call crashed the game)
            bodyBox ??= CustomObjectsStore.BoxOfLines(ResLines("winch_body.obj")); if (bodyBox == null) return false;
            box = (float[])bodyBox.Clone();
            return box[3] > 0.01f && box[4] > 0.01f && box[5] > 0.01f;
        }
        catch (Exception e) { Log("body box: " + e.Message); return false; }
    }

    // The hint: a window in the chosen HUD theme and font, shown while the handle is within reach.
    static QuickMenuOverlay? hintOv; static bool hintOn; static float lastNearT;
    static bool hintHolding, hintSuppressed, hintWasHolding;
    static void GrabHint(bool show, bool holding = false)
    {
        try
        {
            if (!show) { if (hintOn) { hintOv?.Hide(); hintOn = false; } return; }
            if (hintOn && hintHolding == holding) return;
            hintHolding = holding;
            hintOv ??= new QuickMenuOverlay();
            hintOv.RightSide = false; hintOv.Compact = true; hintOv.CenterBottom = true;
            var hk = (HankHudMod.Instance?.ScalePercent ?? 100f) / 100f;
            hintOv.CompactPos = new Vector2(0, 90);   // bottom centre of the screen, a little above the edge
            var row = holding
                ? new QuickMenuOverlay.Row(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.LB, ""), (PadBtn.RB, "press again to let go") })
                : new QuickMenuOverlay.Row(PadBtn.A, "", "", false, false, HasIcon: false, Small: true, Legend: new[] { (PadBtn.LB, "grab: left hand"), (PadBtn.RB, "right hand (both = two)") });
            hintOv.Show("TOW HANDLE", new List<QuickMenuOverlay.Row> { row }, LookAroundMod.GuideStyle(), 80, 100, HankHudMod.Instance?.CurrentLook, holding ? 470 : 720);
            hintOn = true;
        }
        catch (Exception e) { hintOn = false; Log("grab hint: " + e.Message); }
    }

    static bool GrabPressed()
    {
        if (Unity.Time == padStamp) return grabEdge;
        padStamp = Unity.Time;
        PadButton b = 0;
        for (var slot = 0; slot < 4; slot++) { var pd = Gamepad.Read(slot); if (pd.Connected) b |= pd.Buttons; }
        const PadButton Mask = PadButton.LeftShoulder | PadButton.RightShoulder;
        if (!padInit) { padPrev = b; padInit = true; }
        grabEdge = (b & Mask & ~padPrev) != 0; padPrev = b; padNow = b & Mask;
        return grabEdge;
    }

    // ------------------------------------------------------------------ every frame
    static float lastFrame, diagAt; static int pullOwner = -1; static PadButton padNow;
    // The rider's root object stays at the world origin: the body is the "QuickRigCharacter_Hips" bone, which really moves.
    static nint hipsTr; static float hipsScan; static bool hipsLogged;
    static bool repPosed, repPoseLogged;
    internal static bool HipsPos(out Vector3 p)
    {
        p = default;
        try
        {
            if (hipsTr == 0 || Unity.IsNull(hipsTr))
            {
                hipsTr = 0;
                if (Unity.Time < hipsScan) return false;
                hipsScan = Unity.Time + 1f;
                if (Jibbers.Sdk.Game.Player.RagdollSpawner.First() is not { } sp || sp.Rider.IsNull || Unity.IsNull(sp.Rider.Ptr)) return false;
                var root = Unity.Call(Unity.Transform(sp.Rider.Ptr), "get_root");
                if (root == 0 || Unity.IsNull(root)) return false;
                foreach (var t in Unity.GetComponentsInChildren(root, Unity.Class("UnityEngine.Transform"), true))
                    if (!Unity.IsNull(t) && Unity.Name(t) == "QuickRigCharacter_Hips") { hipsTr = t; break; }
                if (hipsTr == 0) return false;
                if (!hipsLogged) { hipsLogged = true; var h = Unity.Position(hipsTr); Log($"rider hips bone found at {h.X:0.0},{h.Y:0.0},{h.Z:0.0}"); }
            }
            var hp = Unity.Position(hipsTr);
            p = new Vector3(hp.X, hp.Y - 0.5f, hp.Z);   // feet level, like before
            return true;
        }
        catch { hipsTr = 0; return false; }
    }

    internal static void Tick(CustomInstance inst)
    {
        Dbg.T("Winch.Tick #" + inst.Id);
        var w = inst.W; if (w == null || inst.Root == null || Unity.IsNull(inst.Root.Target)) return;
        var dt = Math.Clamp(Unity.Time - lastFrame, 0.001f, 0.05f);
        if (!w.Built) { try { BuildLoose(inst, w); } catch (Exception e) { Log("build: " + e.Message); return; } }
        var vis = inst.Visible;   // "Model: HIDDEN" hides only the generator: the rope and the handle stay
        var rot = inst.UseRot ? inst.Rot : CustomObjectsStore.Mul(CustomObjectsStore.Euler(0, inst.Yaw, 0), CustomObjectsStore.Euler(inst.Pitch, 0, inst.Roll));
        var s = inst.Scale;
        var anchor = inst.Name == Name ? inst.Pos + CustomObjectsStore.Rotate(rot, new Vector3(0.03f * s, ExitY * s, ExitZ * s))
            : inst.Pos + CustomObjectsStore.Rotate(rot, new Vector3(inst.RopeAt.X * s * inst.Sx, inst.RopeAt.Y * s * inst.Sy, inst.RopeAt.Z * s * inst.Sz));   // an imported model: the rope point chosen in the game
        // a small orange ball shows the rope point while it is being edited
        if (inst.WinchModel && ReferenceEquals(CustomObjectsStore.RopeMarkFor, inst) && CustomObjectsStore.EditShown)
        {
            if (w.Marker == null) { w.Marker = OwnedGameObject.Create("Hank.RopePoint " + inst.Id); Prim(w.Marker.Transform, 0, new Vector3(0, 0, 0), new Vector3(0.14f, 0.14f, 0.14f), Id, Orange); }
            Unity.Call(w.Marker.Transform, "set_position", (nint)(&anchor));
        }
        else if (w.Marker != null) { try { w.Marker.Dispose(); } catch { } w.Marker = null; }
        var fwd = CustomObjectsStore.Rotate(rot, new Vector3(0, 0, -1)); var fwdH = Norm(new Vector3(fwd.X, 0, fwd.Z), new Vector3(0, 0, 1));   // the rope leaves from the red end, on the other side of the drum
        var restPt = new Vector3(anchor.X + fwdH.X * w.Len, anchor.Y, anchor.Z + fwdH.Z * w.Len);
        // the floor under the resting handle: looked for from just above the winch first, so that in a closed place (a building, a tunnel) the handle lies on the floor and not on the ceiling;
        // only if that finds nothing (the ground rises above the winch there) from high above
        var rg = CustomObjectsStore.Ground(new Vector3(restPt.X, anchor.Y + 2f, restPt.Z)) ?? CustomObjectsStore.Ground(new Vector3(restPt.X, anchor.Y + 30f, restPt.Z));
        var restTop = rg is { } gp ? new Vector3(gp.X, gp.Y + 0.03f, gp.Z) : new Vector3(restPt.X, anchor.Y - 0.8f, restPt.Z);
        if (!w.TopInit) { w.Top = restTop; w.TopInit = true; }

        // ---- replay: the handle and the strap are shown where they were when the replayed rider was at the same place
        var inRep = global::TimelineFx.TimelineFxMod.InReplayNow; var repShown = false;
        if (inRep)
        {
            if (w.Mode != 0) Release("replay");
            if (w.Rec.Count > 0 && HipsPos(out var rh))
            {
                // the sample taken where the replayed rider is: first only samples where the rider really held the rope (the first ones, taken at the moment of the grab, would show the rope held while the rider just stands there at the start of the clip),
                // then, if none is near enough, a looser search (the replayed rider is not always at exactly the recorded place: the handle must not be lost)
                var bi = -1;
                foreach (var (minBlend, maxD) in new[] { (0.6f, 1.2f), (0.3f, 2.5f) })
                {
                    var bd = maxD;
                    for (var i = w.Rec.Count - 1; i >= 0; i--) { if (!w.Rec[i].Back && w.Rec[i].Blend < minBlend) continue; var r = w.Rec[i].Hip; var dd = Len(new Vector3(r.X - rh.X, r.Y - rh.Y, r.Z - rh.Z)); if (dd < bd) { bd = dd; bi = i; if (dd < 0.15f) break; } }
                    if (bi >= 0) break;
                }
                if (bi >= 0) { var r = w.Rec[bi]; w.Top = r.Top; w.Lean = r.Lean; w.Blend = r.Blend; w.DrumAngle = r.Drum; w.DrumRate = 0; repShown = true; }
            }
            if (!repShown) { w.Top = restTop; w.Blend = 0; w.DrumRate = 0; if (Unity.Time - repMissAt > 5f) { repMissAt = Unity.Time; Log($"replay: no recorded sample near the rider (samples {w.Rec.Count}, rider found {HipsPos(out _)})"); } }
            // the arms are posed on the drawn bones (the replay only records the physics): posed again here, and the handle goes to the hands
            if (repShown && w.Blend > 0.3f && hipsTr != 0 && !Unity.IsNull(hipsTr))
            {
                var toWr = Norm(new Vector3(w.Lean.X, 0, w.Lean.Z), fwdH); var sideR = Norm(Cross(new Vector3(0, 1, 0), toWr), new Vector3(1, 0, 0));
                Clothes.Off(hipsTr); Arms.Set(hipsTr, w.Hand, toWr, sideR); Arms.ApplyPending(); repPosed = true;
                var palm = Arms.Palm(w.Hand, w.Top);
                if (Len(new Vector3(palm.X - w.Top.X, palm.Y - w.Top.Y, palm.Z - w.Top.Z)) < 1.5f) w.Top = palm;
                if (!repPoseLogged) { repPoseLogged = true; Log("replay: arms posed on the handle"); }
            }
            else if (repPosed) { Arms.Clear(); Clothes.On(); repPosed = false; }
        }
        else if (repPosed) { Arms.Clear(); Clothes.On(); repPosed = false; }
        // ---- the rider and the grab
        Vector3 rp = default;
        var haveRider = !global::TimelineFx.TimelineFxMod.InReplayNow && !CustomObjectsStore.Active && HipsPos(out rp);
        if (!haveRider) rp = default;
        var pressed = GrabPressed();
        if (pressed) Log($"L1/R1 pressed (rider found {haveRider}, mode {w.Mode})");
        var rChest = new Vector3(rp.X, rp.Y + 0.55f, rp.Z);
        if (w.Mode == 1)
        {
            var toW = Norm(new Vector3(anchor.X - rp.X, 0, anchor.Z - rp.Z), fwdH);
            var d3 = Len(new Vector3(anchor.X - rp.X, anchor.Y - rp.Y, anchor.Z - rp.Z));
            if (!haveRider) Release("no rider");
            else if (Len(new Vector3(rp.X - w.LastRider.X, rp.Y - w.LastRider.Y, rp.Z - w.LastRider.Z)) > 15f) Release("the rider was moved (respawn)");
            else if (pressed && Unity.Time - w.GrabTime > 0.5f) Release("let go");
            else if (d3 < 2.4f * Math.Max(0.6f, s)) Release("reached the winch");
            else
            {
                // where the hands should be (chest height, a little towards the winch, a side each) and where they are
                var side = Norm(Cross(new Vector3(0, 1, 0), toW), new Vector3(1, 0, 0));
                var grip = new Vector3(rChest.X + toW.X * 0.5f, rChest.Y + 0.05f, rChest.Z + toW.Z * 0.5f);
                Hands.Aim(w.Hand, grip, side, rp, toW);
                Hands.HoldIntent();
                Arms.Set(hipsTr, w.Hand, toW, side); Arms.ApplyPending();   // the arms are stretched forward, towards the winch (again after the game's own ragdoll update, see Arms.Hook)
                var actual = Arms.Palm(w.Hand, Hands.Centre(w.Hand, grip));   // the handle is drawn at the palm of the hand(s) that hold it, read AFTER the pose: that is where the hand is drawn (before, it trailed behind the hand)
                var up = Norm(new Vector3(toW.X * 1.6f, 1f, toW.Z * 1.6f), new Vector3(0, 1, 0));   // the pole leans towards the winch, like a T-bar lift
                w.Lean = toW;
                var want = new Vector3(actual.X, actual.Y, actual.Z);   // the T bar is at the hands, the strap goes up to the winch
                w.Top = Unity.Time - w.GrabTime < 0.25f ? Lerp(w.Top, want, 1f - MathF.Exp(-18f * dt)) : want;   // glued to the grip (a smoothed follow trailed ~0.5 m behind a fast rider)
                // the pull for the physics step: along the rope (never steeper than 35 degrees), plus a spring that keeps the rider on the line
                var dir = Norm(new Vector3(anchor.X - rp.X, anchor.Y - rp.Y, anchor.Z - rp.Z), fwdH);
                var hl = MathF.Sqrt(dir.X * dir.X + dir.Z * dir.Z); var maxY = hl * MathF.Tan(35f * MathF.PI / 180f);
                dir = Norm(new Vector3(dir.X, Math.Clamp(dir.Y, -maxY, maxY), dir.Z), fwdH);
                var rel = new Vector3(rp.X - anchor.X, 0, rp.Z - anchor.Z); var along = Dot(rel, fwdH);
                var lat = new Vector3(rel.X - fwdH.X * along, 0, rel.Z - fwdH.Z * along);
                Pull.Dir = dir; Pull.Speed = w.Speed; Pull.Accel = w.Pull; Pull.Lateral = lat; Pull.Active = true; pullOwner = inst.Id;
                var approach = (w.LastDist - d3) / dt; w.DrumRate += (approach / 0.3f - w.DrumRate) * (1f - MathF.Exp(-6f * dt)); w.LastDist = d3;
            }
        }
        if (w.Mode == 2)
        {
            if (!w.Reeled)
            {
                // let go: the handle keeps going to the winch (the drum reels it in), over the ground, and only when it has arrived does it go back out to where it was
                var tgt = new Vector3(anchor.X, anchor.Y, anchor.Z);
                var step = 22f * dt; var dv = new Vector3(tgt.X - w.Top.X, tgt.Y - w.Top.Y, tgt.Z - w.Top.Z); var dl = Len(dv);
                if (dl <= Math.Max(step, 0.5f)) { w.Reeled = true; w.ReeledAt = Unity.Time; w.Top = new Vector3(tgt.X, tgt.Y, tgt.Z); }
                else w.Top = new Vector3(w.Top.X + dv.X / dl * step, w.Top.Y + dv.Y / dl * step, w.Top.Z + dv.Z / dl * step);
                w.DrumRate = 22f / 0.3f;
            }
            else if (Unity.Time - w.ReeledAt < w.Wait) { w.Top = anchor; w.DrumRate = 0; }   // at the generator for a moment
            else
            {
                var step = 30f * dt; var dv = new Vector3(restTop.X - w.Top.X, restTop.Y - w.Top.Y, restTop.Z - w.Top.Z); var dl = Len(dv);
                if (dl <= step) { w.Top = restTop; w.Mode = 0; } else w.Top = new Vector3(w.Top.X + dv.X / dl * step, w.Top.Y + dv.Y / dl * step, w.Top.Z + dv.Z / dl * step);
                w.DrumRate = -30f / 0.3f;
            }
        }
        var ropeDirHrest = Norm(new Vector3(w.Top.X - anchor.X, 0, w.Top.Z - anchor.Z), fwdH);
        if (w.Mode != 0) armedAt = -1;
        var near = false;
        if (w.Mode == 0 && !inRep)
        {
            w.Top = Lerp(w.Top, restTop, 1f - MathF.Exp(-6f * dt));
            w.DrumRate *= MathF.Exp(-5f * dt);
            if (haveRider && vis)
            {
                var tEnd = new Vector3(w.Top.X + ropeDirHrest.X, w.Top.Y, w.Top.Z + ropeDirHrest.Z);
                var hd = Math.Min(Len(new Vector3(rp.X - w.Top.X, 0, rp.Z - w.Top.Z)), Len(new Vector3(rp.X - tEnd.X, 0, rp.Z - tEnd.Z)));
                if (Math.Abs(rp.Y - w.Top.Y) > 4f) hd = 999f;
                if (hd < w.Grab)
                {
                    if ((padNow & (PadButton.LeftShoulder | PadButton.RightShoulder)) != 0) Hands.TweakOff();   // the game starts its accelerate pose on this very press
            if (pressed && armedAt < 0) { armedAt = Unity.Time; armMask = 0; }   // L1, R1 or both (pressed within a moment of each other)
                    if (armedAt >= 0) armMask |= padNow;   // every button seen during that moment counts, even a tap that is already over
                    if (armedAt >= 0 && Unity.Time - armedAt > 0.1f && pullOwner < 0)
                    {
                        armedAt = -1;
                        var l = (armMask & PadButton.LeftShoulder) != 0; var rr = (armMask & PadButton.RightShoulder) != 0;
                        w.Hand = l && rr ? 2 : rr ? 1 : l ? 0 : w.Hand;
                        Log($"grab: L1 {l}, R1 {rr} -> hand mode {w.Hand} (0 left, 1 right, 2 both)");
                        StartPull(inst, w, rp);
                    }
                    else if (armedAt >= 0) { }
                    else near = w.Mode == 0 && pullOwner < 0;
                }
            }
        }
        {   // the hint: "press again to let go" only while the rope is held, gone the moment it is let go (however); the grab hint only near the handle
            var holdingNow = w.Mode == 1 && pullOwner == inst.Id && holder == inst;
            if (hintWasHolding && !holdingNow) hintSuppressed = true;   // let go: stays away until the rider leaves the handle
            hintWasHolding = holdingNow;
            if (!near && !holdingNow) hintSuppressed = false;
            if (GameConsole.IsOpen) GrabHint(false);
            else if (holdingNow) { lastNearT = Unity.Time; GrabHint(true, true); }
            else if (armedAt >= 0 || inRep) GrabHint(false);
            else if (GameConsole.IsOpen) GrabHint(false);   // the game's console is open: the hint would sit on top of it
            else if (near && !hintSuppressed) { lastNearT = Unity.Time; GrabHint(true, false); }
            else if (hintHolding || hintSuppressed || Unity.Time - lastNearT > 0.3f) GrabHint(false);
        }
        if (Unity.Time - diagAt > 3f)
        {
            diagAt = Unity.Time;
            var hd2 = haveRider ? Len(new Vector3(rp.X - w.Top.X, 0, rp.Z - w.Top.Z)) : -1f;
            Log($"status: {inst.Label} mode {w.Mode}, rider found {haveRider} (replay {inRep}, placer {CustomObjectsStore.Active}), rider {rp.X:0.0},{rp.Y:0.0},{rp.Z:0.0}, handle {w.Top.X:0.0},{w.Top.Y:0.0},{w.Top.Z:0.0}, distance {hd2:0.0} m (grab {w.Grab:0.0}), visible {vis}, L1/R1 now {padNow}");
        }
        w.LastRider = rp;
        if (!inRep) w.Blend += ((w.Mode == 1 ? 1f : 0f) - w.Blend) * Math.Min(1f, 7f * dt);
        w.DrumAngle = (w.DrumAngle + w.DrumRate * dt * 57.29578f) % 360f;
        // mode 2: the let-go handle going back to the winch is recorded too, the replay shows it
        if (haveRider && (w.Mode == 1 && Unity.Time - w.GrabTime > 0.6f || w.Mode == 2)) { w.Rec.Add((rp, w.Top, w.Lean, w.Blend, w.DrumAngle, w.Mode == 2)); if (w.Rec.Count > 30000) w.Rec.RemoveRange(0, 5000); }
        if (w.DrumPivot != 0) { var q = CustomObjectsStore.Euler(w.DrumAngle, 0, 0); Unity.Call(w.DrumPivot, "set_localRotation", (nint)(&q)); }

        // ---- the handle: lies on the snow at rest, hangs from the strap when held
        var ropeDirH = Norm(new Vector3(w.Top.X - anchor.X, 0, w.Top.Z - anchor.Z), fwdH);
        var leanH = Norm(new Vector3(-w.Lean.X, 0, -w.Lean.Z), ropeDirH);   // away from the winch (like ropeDirH)
        var hDir = Norm(Lerp(ropeDirH, leanH, w.Blend), ropeDirH);   // horizontal direction away from the winch: the pole and the bar are built from this one, so the axes stay perpendicular
        var heldDir = Norm(new Vector3(hDir.X * 1.6f, -1f, hDir.Z * 1.6f), new Vector3(0, -1, 0));   // from the strap end down to the bar
        var poleDir = Norm(Lerp(hDir, heldDir, w.Blend), new Vector3(0, -1, 0));
        var yAx = new Vector3(-poleDir.X, -poleDir.Y, -poleDir.Z);
        var xAx = Norm(Cross(new Vector3(0, 1, 0), hDir), new Vector3(1, 0, 0));
        var zAx = Cross(xAx, yAx);
        var hq = FromBasis(xAx, yAx, zAx); var top = w.Top;
        if (w.HandleTr != 0 && !Unity.IsNull(w.HandleTr))
        {
            Unity.Call(w.HandleTr, "set_position", (nint)(&top)); Unity.Call(w.HandleTr, "set_rotation", (nint)(&hq));
            var on = (byte)(vis ? 1 : 0); Unity.Call(w.Handle!.Target, "SetActive", (nint)(&on)); Unity.Call(w.Rope!.Target, "SetActive", (nint)(&on));
        }
        var repHeld = repShown && w.Blend > 0.3f;   // a replayed handle going back to the winch is not held: its strap hangs and is reeled like in the game
        if (vis) StepRope(w, anchor, top, w.Mode == 1 || repHeld ? 1.0015f : 1.02f, dt);
        if (vis && (w.Mode == 1 && w.Blend > 0.3f || repHeld))
            for (var i = 1; i < WinchState.N; i++) { var t = i / (float)WinchState.N; w.P[i] = Lerp(anchor, top, t); w.Prev[i] = w.P[i]; }   // held: the strap is a straight, tight line
    }

    static void StepRope(WinchState w, Vector3 a, Vector3 b, float slack, float dt)
    {
        const int N = WinchState.N;
        var dist = Len(new Vector3(b.X - a.X, b.Y - a.Y, b.Z - a.Z));
        if (!w.RopeInit || dist < 0.01f)
        {
            for (var i = 0; i <= N; i++) { var t = i / (float)N; w.P[i] = Lerp(a, b, t); w.Prev[i] = w.P[i]; }
            w.RopeInit = true;
        }
        var rest = Math.Max(dist * slack, 0.05f) / N;
        w.P[0] = a; w.P[N] = b;
        var g = -9.81f * dt * dt;
        for (var i = 1; i < N; i++)
        {
            var p = w.P[i]; var v = new Vector3((p.X - w.Prev[i].X) * 0.985f, (p.Y - w.Prev[i].Y) * 0.985f, (p.Z - w.Prev[i].Z) * 0.985f);
            w.Prev[i] = p; w.P[i] = new Vector3(p.X + v.X, p.Y + v.Y + g, p.Z + v.Z);
        }
        for (var it = 0; it < 24; it++)
        {
            w.P[0] = a; w.P[N] = b;
            for (var i = 0; i < N; i++)
            {
                var d = new Vector3(w.P[i + 1].X - w.P[i].X, w.P[i + 1].Y - w.P[i].Y, w.P[i + 1].Z - w.P[i].Z); var l = Len(d);
                if (l < 1e-5f) continue;
                var k = (l - rest) / l * 0.5f; var c = new Vector3(d.X * k, d.Y * k, d.Z * k);
                if (i > 0) w.P[i] = new Vector3(w.P[i].X + c.X, w.P[i].Y + c.Y, w.P[i].Z + c.Z);
                if (i + 1 < N) w.P[i + 1] = new Vector3(w.P[i + 1].X - c.X, w.P[i + 1].Y - c.Y, w.P[i + 1].Z - c.Z);
            }
        }
        // the snow: the strap never goes under it
        for (var i = 1; i < N; i++)
        {
            if (CustomObjectsStore.Ground(new Vector3(w.P[i].X, w.P[i].Y + 0.8f, w.P[i].Z)) is { } gp && w.P[i].Y < gp.Y + 0.03f)
            { w.P[i] = new Vector3(w.P[i].X, gp.Y + 0.03f, w.P[i].Z); w.Prev[i] = new Vector3(w.Prev[i].X, Math.Max(w.Prev[i].Y, gp.Y + 0.03f), w.Prev[i].Z); }
        }
        Tube.Update(w);
    }

    // ------------------------------------------------------------------ grabbing / letting go
    static CustomInstance? holder;
    static void StartPull(CustomInstance inst, WinchState w, Vector3 rider)
    {
        if (!Pull.Begin(rider)) { Toast.Show("Winch: could not grab (see the log)", 3f, 3); return; }
        try { Hands.TweakOff(); Hands.Find(rider, w.Hand); Hands.Limp(rider); Clothes.Off(hipsTr); } catch (Exception e) { Log("hands: " + e.Message); }
        w.Mode = 1; w.GrabTime = Unity.Time; w.LastDist = 0; w.LastRider = rider; pullOwner = inst.Id; holder = inst;
        Log($"{inst.Label} grabbed: speed {w.Speed:0.0} m/s, pull {w.Pull:0} m/s2, {Pull.BodyCount} bodies held");
    }
    internal static void Release(string why)
    {
        Pull.Active = false; pullOwner = -1; Hands.Drop(); Hands.Unlimp(true); Arms.Clear(); Clothes.On(); GrabHint(false);
        var h = holder; holder = null;
        if (h?.W is { Mode: 1 } w) { w.Mode = 2; w.VY = 0; w.FallT = Unity.Time; w.Reeled = false; }
        Log("let go: " + why);
    }
    internal static void Remove(CustomInstance inst) { inst.W?.Dispose(); if (holder == inst) { holder = null; Pull.Active = false; pullOwner = -1; MainThread.Run(() => GrabHint(false)); } inst.W = null; }
    internal static void Frame()
    {
        // called once per frame (the placed objects are ticked here)
        if (Unity.Time == lastFrame) return;
        Hands.Tick();
        var any = false;
        foreach (var i in CustomObjectsStore.Placed) if (i.W != null) { any = true; try { Tick(i); } catch (Exception e) { Log("tick: " + e.Message); } }
        lastFrame = Unity.Time;
        if (!any && Pull.Active) Release("no winch");
    }

    // ------------------------------------------------------------------ the physics step
    /// <summary>A new scene: the pointers of the old one (rider bones, cloth, physics model, models and materials) are forgotten.</summary>
    internal static void SceneReset()
    {
        try
        {
            GrabHint(false); hintSuppressed = false; hintWasHolding = false; hipsTr = 0; hipsScan = 0; mats.Clear(); bodyMesh = drumMesh = ropeMesh = winchMat = ropeMat = 0;
            Pull.Active = false; pullOwner = -1; holder = null; armedAt = -1;
            Hands.SceneReset(); Arms.Clear(); Clothes.SceneReset(); Pull.SceneReset();
        }
        catch (Exception e) { Log("scene reset: " + e.Message); }
    }
    internal static void Install()
    {
        if (installed) return; installed = true;
        // the grab hint is only for the game: it goes away when the scene changes (menu, map) and when a replay starts or ends
        try
        {
            Jibbers.Sdk.Game.Event.ChangeScene.Subscribe(_ => MainThread.Run(SceneReset));
            Jibbers.Sdk.Game.Event.EnterReplay.Subscribe(_ => MainThread.Run(() => GrabHint(false)));
            Jibbers.Sdk.Game.Event.ExitReplay.Subscribe(_ => MainThread.Run(() => GrabHint(false)));
        }
        catch (Exception e) { Log("grab hint events: " + e.Message); }
        Jibbers.Sdk.Game.Physics.Scene.FixedUpdateMethod.Before((scene, _) => { try { Pull.Step(scene); } catch (Exception e) { if (pullErr != e.Message) { pullErr = e.Message; Log("physics step: " + e); } } });
    }
    static bool installed; static string? pullErr;


    /// <summary>
    /// The rider's hands: the ragdoll parts named like a hand are found once at the grab (the names go to the log), then each physics step a spring force
    /// (the engine's xfrc_applied on the hand's body) pulls the chosen hand, or both, to the grip point on the handle, so the arm reaches up to it.
    /// </summary>
    /// <summary>The clothes are a cloth simulation that does not follow bones posed by hand (the sleeves stayed where the arm was): it is switched off while the arms are posed, so the clothes are skinned to the bones and follow them.</summary>
    internal static class Clothes
    {
        static readonly List<(nint C, bool Was)> list = new(); static readonly List<(nint C, bool Was)> mgr = new(); static bool off; const bool FreezeCloth = false;
        public static void Off(nint hips)
        {
            if (off || hips == 0) return;
            try
            {
                var root = Unity.Call(hips, "get_root"); if (root == 0 || Unity.IsNull(root)) return;
                nint[] cloths = Array.Empty<nint>();
                try { cloths = Unity.GetComponentsInChildren(root, Unity.Class("UnityEngine.Cloth"), true); } catch (Exception ce) { Log("clothes: no Cloth component in this game (" + ce.Message + "): the clothes are skinned meshes or bones"); }
                try
                {
                    var names = new List<string>();
                    void Walk(nint t, int d)
                    {
                        if (names.Count >= 60 || d > 14) return;
                        var n = Unity.Name(t); var l = n.ToLowerInvariant();
                        if (l.Contains("sleeve") || l.Contains("cloth") || l.Contains("jacket") || l.Contains("coat") || l.Contains("hood") || l.Contains("shirt") || l.Contains("cape") || l.Contains("pants") || l.Contains("glove") || l.Contains("scarf")) names.Add(n);
                        var cnt = Unity.Call<int>(t, "get_childCount");
                        for (var i = 0; i < cnt; i++) Walk(Unity.Call(t, "GetChild", (nint)(&i)), d + 1);
                    }
                    Walk(Unity.Transform(root), 0);
                    Log("clothes: clothing-like objects under the rider: " + (names.Count == 0 ? "none by name" : string.Join(", ", names)));
                }
                catch (Exception we) { Log("clothes walk: " + we.Message); }
                foreach (var c in cloths)
                {
                    if (c == 0 || Unity.IsNull(c)) continue;
                    var en = Unity.Call<byte>(c, "get_enabled") != 0; list.Add((c, en));
                    if (en) { byte z = 0; Unity.Call(c, "set_enabled", (nint)(&z)); }
                }
                try   // the game's own cloth system can be frozen while the arms are posed, but its meshes are in world space: they then stay behind when the rider moves (tested), so it is off
                {
                    if (!FreezeCloth) throw new OperationCanceledException();
                    foreach (var cm in Jibbers.Interop.Game.ClothManager.Live())
                    {
                        if (cm.IsNull) continue;
                        var en = Unity.Call<byte>(cm.Ptr, "get_enabled") != 0; mgr.Add((cm.Ptr, en));
                        if (en) { byte z = 0; Unity.Call(cm.Ptr, "set_enabled", (nint)(&z)); }
                    }
                    Log($"clothes: game cloth system frozen ({mgr.Count} manager(s))");
                }
                catch (OperationCanceledException) { }
                catch (Exception me) { Log("clothes: could not freeze the game's cloth: " + me.Message); }
                off = true; Log($"clothes: {list.Count} cloth simulation(s) off while the arms are posed: " + string.Join(", ", list.Select(x => { try { return Unity.Name(Unity.Call(x.C, "get_gameObject")); } catch { return "?"; } })));
                try
                {
                    var smrs = Unity.GetComponentsInChildren(root, Unity.Class("UnityEngine.SkinnedMeshRenderer"), true);
                    Log($"clothes: {smrs.Length} skinned mesh(es) on the rider: " + string.Join(", ", smrs.Take(40).Select(x => { try { var go = Unity.Call(x, "get_gameObject"); var rb = ""; try { var r = Unity.Call(x, "get_rootBone"); if (r != 0 && !Unity.IsNull(r)) rb = " root=" + Unity.Name(r); } catch { }
                        var par = ""; try { var pt = Unity.Call(Unity.Transform(go), "get_parent"); if (pt != 0 && !Unity.IsNull(pt)) par = " in " + Unity.Name(pt); } catch { }
                        return Unity.Name(go) + par + rb + (Unity.Call<byte>(x, "get_enabled") != 0 ? "" : "(off)"); } catch { return "?"; } })));
                }
                catch (Exception e2) { Log("clothes diag: " + e2.Message); }
            }
            catch (Exception e) { off = true; Log("clothes: " + e.Message); }
        }
        /// <summary>The game may switch a cloth simulation back on (an outfit change, a respawn): it is kept off while the arms are posed.</summary>
        public static void SceneReset() { list.Clear(); mgr.Clear(); off = false; cmgr = 0; armIdx = null; }
        static nint cmgr; static List<int>? armIdx; static int followLogs; static bool tupleBad, tupleLogged;
        /// <summary>The game's cloth sim reads the positions and rotations of the body transforms (lists of the cloth manager) that its physics step copied: the arms posed by hand after that are not in them,
        /// so the sleeves stayed behind. Each frame, after the arms are posed, the entries of the arm bones are written again with where the bones really are.</summary>
        const bool FollowCloth = false;   // the log shows the cloth's lists hold the colliders' local shapes (static values), not bone positions: writing world positions there is wrong, so it is off
        public static unsafe void Follow()
        {
            if (!FollowCloth) return;
            try
            {
                if (cmgr == 0 || Unity.IsNull(cmgr)) { cmgr = 0; armIdx = null; foreach (var m in Jibbers.Interop.Game.ClothManager.Live()) if (!m.IsNull) { cmgr = m.Ptr; break; } }
                if (cmgr == 0) return;
                var cm = new Jibbers.Interop.Game.ClothManager(cmgr);
                var bodies = cm.wrf; var qa = cm.wrh; var ra = cm.wrj; if (bodies == 0 || qa == 0 || ra == 0) return;
                var n = Unity.Call<int>(bodies, "get_Count"); int nq = Il2Cpp.ArrayLength(qa), nr = Il2Cpp.ArrayLength(ra);
                if (armIdx == null)
                {
                    armIdx = new(); var names = new List<string>();
                    for (var i = 0; i < n; i++)
                    {
                        var ii = i; var t = Unity.Call(bodies, "get_Item", (nint)(&ii)); if (t == 0 || Unity.IsNull(t)) continue;
                        // the entries are all called "Geom": what they belong to is their parent bone (QuickRigCharacter_LeftArm ...)
                        var par = Unity.Call(t, "get_parent"); var pn = par != 0 && !Unity.IsNull(par) ? Unity.Name(par) : "";
                        var nm = Unity.Name(t) + (pn.Length > 0 ? "<" + pn.Replace("QuickRigCharacter_", "") : "");
                        if (names.Count < 70) names.Add(i + ":" + nm);
                        var l = pn.ToLowerInvariant(); if (l.Contains("arm") || l.Contains("hand") || l.Contains("shoulder") || l.Contains("clavicle")) armIdx.Add(i);
                    }
                    Log($"clothes: the cloth reads {n} body transforms ({nq} positions, {nr} rotations, tuples {Il2Cpp.ArrayLength(cm.wrn)}/{Il2Cpp.ArrayLength(cm.wro)}); arm entries {armIdx.Count}; " + string.Join(", ", names));
                    followLogs = 0;
                }
                var pp = (Vector3*)Il2Cpp.ArrayData(qa); var rr = (Quaternion*)Il2Cpp.ArrayData(ra);
                foreach (var i0 in armIdx)
                {
                    if (i0 >= nq || i0 >= nr) continue;
                    var ii = i0; var t = Unity.Call(bodies, "get_Item", (nint)(&ii)); if (t == 0 || Unity.IsNull(t)) continue;
                    var wp = Unity.Position(t); var wq = Unity.Call<Quaternion>(t, "get_rotation");
                    var old = pp[i0]; var d = MathF.Sqrt((old.X - wp.X) * (old.X - wp.X) + (old.Y - wp.Y) * (old.Y - wp.Y) + (old.Z - wp.Z) * (old.Z - wp.Z));
                    if (followLogs < 8) { followLogs++; Log($"clothes: body {i0} ({Unity.Name(t)}): cloth has {old.X:0.00},{old.Y:0.00},{old.Z:0.00}, bone is at {wp.X:0.00},{wp.Y:0.00},{wp.Z:0.00} (off by {d:0.000} m){(d < 1.5f ? ", written" : ", not written: not the same coordinates")}"); }
                    if (d < 1.5f) { pp[i0] = wp; rr[i0] = wq; }
                }
                // the same for the (transform, position, rotation) list of the cloth (the bodies of the last step): entries 40 bytes apart, checked by the name of the transform they hold
                var tv = cm.wrn; var nt = Il2Cpp.ArrayLength(tv);
                if (nt > 0 && !tupleBad)
                {
                    var bp = Il2Cpp.ArrayData(tv); const int stride = 40; var names = new List<string>();
                    for (var k = 0; k < nt; k++)
                    {
                        var tp = *(nint*)(bp + k * stride);
                        if (tp == 0) continue;
                        if (Unity.IsNull(tp) || Unity.Name(tp) != "Geom") { if (k < 2) { tupleBad = true; Log($"clothes: the cloth's body list is not laid out as expected (entry {k}), left alone"); } break; }
                        var par = Unity.Call(tp, "get_parent"); var pn = par != 0 && !Unity.IsNull(par) ? Unity.Name(par) : ""; var l = pn.ToLowerInvariant();
                        if (!tupleLogged && names.Count < 24) names.Add(k + ":" + pn.Replace("QuickRigCharacter_", ""));
                        if (l.Contains("arm") || l.Contains("hand") || l.Contains("shoulder") || l.Contains("clavicle"))
                        { *(Vector3*)(bp + k * stride + 8) = Unity.Position(tp); *(Quaternion*)(bp + k * stride + 20) = Unity.Call<Quaternion>(tp, "get_rotation"); }
                    }
                    if (!tupleLogged && names.Count > 0) { tupleLogged = true; Log("clothes: body list of the cloth: " + string.Join(", ", names)); }
                }
            }
            catch (Exception e) { if (followLogs < 3) { followLogs++; Log("clothes follow: " + e.Message); } }
        }
        public static void Keep()
        {
            if (!off) return;
            foreach (var (c, _) in list) { try { if (!Unity.IsNull(c) && Unity.Call<byte>(c, "get_enabled") != 0) { byte z = 0; Unity.Call(c, "set_enabled", (nint)(&z)); } } catch { } }
            foreach (var (c, _) in mgr) { try { if (!Unity.IsNull(c) && Unity.Call<byte>(c, "get_enabled") != 0) { byte z = 0; Unity.Call(c, "set_enabled", (nint)(&z)); } } catch { } }
        }
        public static void On()
        {
            if (!off) return; off = false;
            foreach (var (c, was) in list) { try { if (was && !Unity.IsNull(c)) { byte o = 1; Unity.Call(c, "set_enabled", (nint)(&o)); } } catch { } }
            list.Clear();
            foreach (var (c, was) in mgr) { try { if (was && !Unity.IsNull(c)) { byte o = 1; Unity.Call(c, "set_enabled", (nint)(&o)); } } catch { } }
            armIdx = null; tupleLogged = false;
            if (mgr.Count > 0) Log("clothes: game cloth system running again");
            mgr.Clear();
        }
    }

    internal static class Hands
    {
        static readonly RawClassRef Data = new("Mujoco.Runtime.dll", "Mujoco", "MujocoLib/mjData_");
        static readonly RawClassRef Mdl = new("Mujoco.Runtime.dll", "Mujoco", "MujocoLib/mjModel_");
        static readonly List<(nint Tr, int Body, bool Right)> found = new();
        static Vector3[] target = new Vector3[2]; static bool[] used = new bool[2]; static Vector3[] prev = new Vector3[2]; static bool[] havePrev = new bool[2];
        static bool namesLogged; static bool clear; static readonly List<int> touched = new();
        public static int Count => found.Count;
        public static void SceneReset() { found.Clear(); accel.Clear(); Array.Clear(used); Array.Clear(havePrev); sided = false; clear = false; touched.Clear(); }
        public static void Find(Vector3 rider, int mode)
        {
            found.Clear(); Array.Clear(used); Array.Clear(havePrev);
            var all = new List<string>(); var hands = new List<(nint Tr, int Body, Vector3 At, float D)>();
            foreach (var part in RagdollPart.Live())
            {
                if (part.IsNull || Unity.IsNull(part.Ptr) || part.IsShell) continue;
                var name = Unity.Name(part.Ptr); var at = Unity.Position(part.Ptr);
                var d = Len(new Vector3(at.X - rider.X, at.Y - rider.Y, at.Z - rider.Z)); if (d > 2.5f) continue;
                all.Add(name);
                var lower = name.ToLowerInvariant();
                if (!lower.Contains("hand") && !lower.Contains("wrist")) continue;
                int body = -1; try { var b = part._ykx_k__BackingField; if (!b.IsNull) body = new MjComponent(b.Ptr).get_MujocoId(); } catch { }
                hands.Add((part.Ptr, body, at, d));
            }
            if (!namesLogged) { namesLogged = true; Log("ragdoll parts near the rider: " + string.Join(", ", all)); }
            // the two nearest hands; the right one is the one on the rider's right (it faces the winch: set at the first Aim)
            foreach (var h in hands.OrderBy(h => h.D).Take(2)) found.Add((h.Tr, h.Body, false));
            Log($"hands found: {found.Count} ({string.Join(", ", found.Select(f => Unity.Name(f.Tr) + " body " + f.Body))})");
        }
        // The arms and shoulders go ragdoll while the handle is held: the game drives every limb with motors towards its animation, so the
        // motor strengths of the shoulders, arms and forearms are set to zero (and put back when the handle is let go).
        static readonly List<(RagdollPart P, Vector2 E, Vector2 A, Vector2 T, float Me, float Ma, float Mt)> limp = new();
        static readonly List<(nint Ptr, float V, float T)> accel = new();
        public static int LimpCount => limp.Count;
        /// <summary>The game may write the response back each frame: the "accelerating" pose stays off for as long as the handle is held.</summary>
        public static void HoldIntent()
        {
            foreach (var a in accel) { try { new RagdollPart_IntentResponse(a.Ptr).accelerating = 0f; } catch { } }
        }
        public static void Limp(Vector3 rider)
        {
            Unlimp();
            var names = new List<string>();
            foreach (var part in RagdollPart.Live())
            {
                if (part.IsNull || Unity.IsNull(part.Ptr) || part.IsShell) continue;
                // the "accelerating" pose (the push / crouch the game plays when you accelerate) is switched off while the handle is held
                try
                {
                    var at0 = Unity.Position(part.Ptr);
                    if (Len(new Vector3(at0.X - rider.X, at0.Y - rider.Y, at0.Z - rider.Z)) <= 2.5f)
                    {
                        var ir = part.intentResponse;
                        if (!ir.IsNull && !accel.Any(a => a.Ptr == ir.Ptr)) { accel.Add((ir.Ptr, ir.accelerating, 0f)); ir.accelerating = 0f; }
                    }
                }
                catch (Exception e) { Log("accelerating pose: " + e.Message); }
                var name = Unity.Name(part.Ptr).ToLowerInvariant();
                var leg = false; if (!name.Contains("arm") && !name.Contains("shoulder")) continue;   // legs are left alone (they made the rider limp and did not stop the push animation)
                var k = 1f;   // the arms keep their strength now: they are posed forward (Arms.Pose) and the motors carry them there
                var at = Unity.Position(part.Ptr); if (Len(new Vector3(at.X - rider.X, at.Y - rider.Y, at.Z - rider.Z)) > 2.5f) continue;
                try
                {
                    limp.Add((part, part.extensionStrengths, part.abductionStrengths, part.twistStrengths, part.minExtensionDriveT, part.minAbductionDriveT, part.minTwistDriveT));
                    part.extensionStrengths = new Vector2(part.extensionStrengths.X * k, part.extensionStrengths.Y * k); part.abductionStrengths = new Vector2(part.abductionStrengths.X * k, part.abductionStrengths.Y * k); part.twistStrengths = new Vector2(part.twistStrengths.X * k, part.twistStrengths.Y * k);
                    part.minExtensionDriveT *= k; part.minAbductionDriveT *= k; part.minTwistDriveT *= k;
                    names.Add(Unity.Name(part.Ptr));
                }
                catch (Exception e) { Log("limp: " + e.Message); }
            }
            Log($"arms limp (ragdoll): {limp.Count} parts: {string.Join(", ", names)}; accelerating pose off on {accel.Count} response(s)");
        }
        // The game's own tweak (the weights of every intent, upper and lower body): "accelerating" is set to 0 while the handle is held / being grabbed.
        static (nint Up, float UV, nint Lo, float LV)? tw; static float twUntil;
        public static void TweakOff()
        {
            twUntil = Unity.Time + 1f;
            ActionBlock.Hold(1f, Log);   // and the game's own accelerate binding is switched off, so the press itself does not start the pose
            if (tw != null) return;
            try
            {
                var u = Jibbers.Interop.Game.Tweak.Intent(true); var l = Jibbers.Interop.Game.Tweak.Intent(false);
                if (u.IsNull || l.IsNull) return;
                tw = (u.Ptr, u.accelerating, l.Ptr, l.accelerating); u.accelerating = 0f; l.accelerating = 0f;
                Log($"accelerate pose off in the game tweak (was {tw.Value.UV:0.##} upper, {tw.Value.LV:0.##} lower)");
            }
            catch (Exception e) { Log("tweak: " + e.Message); tw = null; }
        }
        static void TweakTick()
        {
            if (tw == null) return;
            var held = Pull.Active || (padNow & (PadButton.LeftShoulder | PadButton.RightShoulder)) != 0;
            try { new Jibbers.Interop.Game.Tweak_IntentTweak(tw.Value.Up).accelerating = 0f; new Jibbers.Interop.Game.Tweak_IntentTweak(tw.Value.Lo).accelerating = 0f; } catch { }
            if (held) { twUntil = Unity.Time + 1f; ActionBlock.Hold(1f, Log); return; }
            if (Unity.Time < twUntil || !(grabEdge && Unity.Time - lastNearT > 0.3f)) return;   // given back only by a fresh L1 / R1 press away from the handle: a timer made the pose play once after the release
            try { new Jibbers.Interop.Game.Tweak_IntentTweak(tw.Value.Up).accelerating = tw.Value.UV; new Jibbers.Interop.Game.Tweak_IntentTweak(tw.Value.Lo).accelerating = tw.Value.LV; Log("accelerate pose back in the game tweak"); } catch { }
            tw = null;
        }
        static float accelBack = -1;
        /// <summary>Gives the "accelerating" pose back once the delay after the release is over (it played once right after the release).</summary>
        public static void Tick()
        {
            ActionBlock.Tick();
            TweakTick();
            if (accel.Count == 0 || accelBack <= 0) return;
            if (grabEdge && Unity.Time - lastNearT > 0.3f && Unity.Time >= accelBack) RestoreAccel();   // only a fresh L1 / R1 press away from the handle: the pose no longer plays by itself after the release
        }
        static void RestoreAccel()
        {
            foreach (var a in accel) { try { var r = new RagdollPart_IntentResponse(a.Ptr); r.accelerating = a.V; } catch { } }
            if (accel.Count > 0) Log("the accelerating pose is back under the game's control");
            accel.Clear(); accelBack = -1;
        }
        public static void Unlimp(bool defer = false)
        {
            foreach (var l in limp)
            {
                try
                {
                    if (l.P.IsNull || Unity.IsNull(l.P.Ptr)) continue;
                    l.P.extensionStrengths = l.E; l.P.abductionStrengths = l.A; l.P.twistStrengths = l.T;
                    l.P.minExtensionDriveT = l.Me; l.P.minAbductionDriveT = l.Ma; l.P.minTwistDriveT = l.Mt;
                }
                catch { }
            }
            if (accel.Count > 0) { if (defer) accelBack = Unity.Time + 1.5f; else RestoreAccel(); }
            if (limp.Count > 0) Log("arms back under the game's control");
            limp.Clear();
        }
        static bool sided;
        /// <summary>Sets the targets: <paramref name="grip"/> is the middle of the handle, <paramref name="side"/> the rider's right.</summary>
        public static void Aim(int mode, Vector3 grip, Vector3 side, Vector3 rider, Vector3 toWinch)
        {
            if (found.Count == 0) return;
            if (!sided)
            {
                // which one is the right hand (the rider faces the winch; the side vector is its right)
                for (var i = 0; i < found.Count; i++) { var at = Unity.Position(found[i].Tr); found[i] = (found[i].Tr, found[i].Body, Dot(new Vector3(at.X - rider.X, 0, at.Z - rider.Z), side) > 0); }
                sided = true; Log("right hand: " + string.Join(", ", found.Select(f => f.Right ? "yes" : "no")));
            }
            for (var i = 0; i < 2; i++) used[i] = false;
            for (var i = 0; i < Math.Min(found.Count, 2); i++)
            {
                var f = found[i];
                if (mode == 0 && f.Right || mode == 1 && !f.Right) continue;
                var off = mode == 2 ? (f.Right ? 0.14f : -0.14f) : (f.Right ? 0.06f : -0.06f);
                target[i] = new Vector3(grip.X + side.X * off, grip.Y, grip.Z + side.Z * off); used[i] = true;
            }
        }
        /// <summary>Where the hands in use are (the handle is drawn there); <paramref name="fallback"/> when there are none.</summary>
        public static Vector3 Centre(int mode, Vector3 fallback)
        {
            var sum = new Vector3(0, 0, 0); var n = 0;
            for (var i = 0; i < Math.Min(found.Count, 2); i++) if (used[i] && !Unity.IsNull(found[i].Tr)) { var a = Unity.Position(found[i].Tr); sum = new Vector3(sum.X + a.X, sum.Y + a.Y, sum.Z + a.Z); n++; }
            return n == 0 ? fallback : new Vector3(sum.X / n, sum.Y / n, sum.Z / n);
        }
        public static void Drop() { clear = true; Array.Clear(used); sided = false; }
        static int ModelInt(nint model, string f) => *(int*)(model + Mdl.Class.Field(f).Offset - 16);
        /// <summary>Applies (or clears) the hand forces; called by the physics step.</summary>
        public static void Step(nint model, nint data, float dt)
        {
            if (accel.Count > 0) HoldIntent();
            if (data == 0 || model == 0) return;
            double* xf;
            try { xf = *(double**)(data + Data.Class.Field("xfrc_applied").Offset - 16); } catch { return; }
            if (xf == null) return;
            var nbody = ModelInt(model, "nbody"); if (nbody <= 0 || nbody > 1_000_000) return;
            if (clear) { foreach (var b in touched) if (b > 0 && b < nbody) for (var k = 0; k < 6; k++) xf[b * 6 + k] = 0; touched.Clear(); clear = false; return; }
            for (var i = 0; i < Math.Min(found.Count, 2); i++)
            {
                var f = found[i]; if (!used[i] || f.Body <= 0 || f.Body >= nbody || Unity.IsNull(f.Tr)) continue;
                var pos = Unity.Position(f.Tr);
                var vel = havePrev[i] ? new Vector3((pos.X - prev[i].X) / dt, (pos.Y - prev[i].Y) / dt, (pos.Z - prev[i].Z) / dt) : new Vector3(0, 0, 0);
                prev[i] = pos; havePrev[i] = true;
                var e = new Vector3(target[i].X - pos.X, target[i].Y - pos.Y, target[i].Z - pos.Z);
                var F = new Vector3(e.X * 600f - vel.X * 30f, e.Y * 600f - vel.Y * 30f, e.Z * 600f - vel.Z * 30f);
                var fl = Len(F); if (fl > 900f) F = new Vector3(F.X / fl * 900f, F.Y / fl * 900f, F.Z / fl * 900f);
                var m = MjEngineTool.MjVector3(F);
                xf[f.Body * 6] = m.X; xf[f.Body * 6 + 1] = m.Y; xf[f.Body * 6 + 2] = m.Z;
                if (!touched.Contains(f.Body)) touched.Add(f.Body);
            }
        }
    }

    // The arms are drawn straight to the handle: the game's ragdoll arms ignore forces, so the bones are turned after the physics
    // sync each frame (two bones, no bend: the arm is fully stretched towards the grip).
    internal static class Arms
    {
        // every copy of the arm bones under the rider (the game may keep an animation rig, a physics rig and the visible one): each is posed
        static readonly List<(nint Up, nint Fo, nint Ha, bool Right)> sets = new(); static float scan; static bool logged;
        static bool Have(nint hips)
        {
            var ok = sets.Count > 0;
            foreach (var t in sets) if (t.Up == 0 || Unity.IsNull(t.Up) || Unity.IsNull(t.Fo) || Unity.IsNull(t.Ha)) ok = false;
            if (ok) return true;
            if (Unity.Time < scan) return false;
            scan = Unity.Time + 1f; sets.Clear();
            var root = Unity.Call(hips, "get_root"); if (root == 0 || Unity.IsNull(root)) return false;
            nint Child(nint parent, string name)
            {
                foreach (var t in Unity.GetComponentsInChildren(parent, Unity.Class("UnityEngine.Transform"), true)) if (t != parent && !Unity.IsNull(t) && Unity.Name(t) == name) return t;
                return 0;
            }
            foreach (var t in Unity.GetComponentsInChildren(root, Unity.Class("UnityEngine.Transform"), true))
            {
                if (Unity.IsNull(t)) continue; var n = Unity.Name(t);
                var right = n == "QuickRigCharacter_RightArm"; if (!right && n != "QuickRigCharacter_LeftArm") continue;
                var side = right ? "Right" : "Left"; var fo = Child(t, "QuickRigCharacter_" + side + "ForeArm"); if (fo == 0) continue; var ha = Child(fo, "QuickRigCharacter_" + side + "Hand"); if (ha == 0) continue;
                sets.Add((t, fo, ha, right));
            }
            if (!logged || sets.Count > 0) { logged = true; Log($"arm bones found: {sets.Count} arm(s) ({sets.Count(x => x.Right)} right, {sets.Count(x => !x.Right)} left)"); }
            return sets.Count > 0;
        }
        static Quaternion FromTo(Vector3 a, Vector3 b)
        {
            var d = Dot(a, b);
            if (d > 0.99999f) return new Quaternion(0, 0, 0, 1);
            Vector3 ax;
            if (d < -0.99999f) { ax = Norm(Cross(a, new Vector3(1, 0, 0)), Cross(a, new Vector3(0, 1, 0))); return new Quaternion(ax.X, ax.Y, ax.Z, 0); }
            ax = Cross(a, b); var q = new Quaternion(ax.X, ax.Y, ax.Z, 1 + d); var l = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
            return new Quaternion(q.X / l, q.Y / l, q.Z / l, q.W / l);
        }
        static void Turn(nint tr, Vector3 from, Vector3 to)
        {
            var d = FromTo(Norm(from, to), Norm(to, from)); var cur = Unity.Call<Quaternion>(tr, "get_rotation");
            var q = CustomObjectsStore.Mul(d, cur); Unity.Call(tr, "set_rotation", (nint)(&q));
        }
        static bool pending; static nint pHips; static int pMode; static Vector3 pToW, pSide; static bool hooked;
        public static void Set(nint hips, int mode, Vector3 toW, Vector3 side) { pending = true; pHips = hips; pMode = mode; pToW = toW; pSide = side; Hook(); }
        public static void Clear() => pending = false;
        public static void ApplyPending() { if (pending) { Pose(pHips, pMode, pToW, pSide, default); Clothes.Keep(); Clothes.Follow(); } }
        /// <summary>The game writes the bones from its ragdoll in its own update: the pose is applied again right after it, so it is the one that gets drawn.</summary>
        static void Hook()
        {
            if (hooked) return; hooked = true;
            try
            {
                RagdollController.Update_Method.Around((self, original) => { original(); try { ApplyPending(); } catch { } });
                Log("arms: hooked the ragdoll controller's update");
            }
            catch (Exception e) { Log("arms hook: " + e.Message); }
        }
        /// <summary>The palm of the hand(s) in use: a little past the wrist, along the forearm (the bar is in the fist, not at the wrist).</summary>
        public static Vector3 Palm(int mode, Vector3 fallback)
        {
            // each side on its own (the copies of one side averaged), then the middle of the hands in use: both hands never come from the same side
            Vector3 SideAt(bool right, out bool ok)
            {
                var s = new Vector3(0, 0, 0); var c = 0;
                foreach (var (up, fo, ha, r) in sets)
                {
                    if (r != right || Unity.IsNull(fo) || Unity.IsNull(ha)) continue;
                    var E = Unity.Position(fo); var H = Unity.Position(ha); var d = Norm(H - E, new Vector3(0, 0, 1));
                    s = new Vector3(s.X + H.X + d.X * 0.09f, s.Y + H.Y + d.Y * 0.09f, s.Z + H.Z + d.Z * 0.09f); c++;
                }
                ok = c > 0; return ok ? new Vector3(s.X / c, s.Y / c, s.Z / c) : s;
            }
            var sum = new Vector3(0, 0, 0); var n = 0;
            if (mode != 0) { var p = SideAt(true, out var ok); if (ok) { sum = new Vector3(sum.X + p.X, sum.Y + p.Y, sum.Z + p.Z); n++; } }
            if (mode != 1) { var p = SideAt(false, out var ok); if (ok) { sum = new Vector3(sum.X + p.X, sum.Y + p.Y, sum.Z + p.Z); n++; } }
            return n == 0 ? fallback : new Vector3(sum.X / n, sum.Y / n, sum.Z / n);
        }
        /// <summary>Stretches the arms in use straight forward (towards the winch) from the shoulders, like a rider who is being towed.</summary>
        public static void SceneReset() { sets.Clear(); pending = false; pHips = 0; }
        public static void Pose(nint hips, int mode, Vector3 toW, Vector3 side, Vector3 fallback)
        {
            if (hips == 0 || !Have(hips)) return;
            var mid = new Vector3(0, 0, 0); var cnt = 0;
            foreach (var (up, fo, ha, right) in sets) { var s0 = Unity.Position(up); mid = new Vector3(mid.X + s0.X, mid.Y + s0.Y, mid.Z + s0.Z); cnt++; }
            if (cnt > 0) mid = new Vector3(mid.X / cnt, mid.Y / cnt, mid.Z / cnt);   // between the shoulders
            foreach (var (up, fo, ha, right) in sets)
            {
                if (mode == 0 && right || mode == 1 && !right) continue;
                var S = Unity.Position(up); var E = Unity.Position(fo); var H = Unity.Position(ha);
                var reach = Len(E - S) + Len(H - E);
                Vector3 dir;
                if (mode == 2)
                {
                    // both hands on the bar: each arm points at its own spot on the bar (a hand's width each side of its middle), so the hands end up side by side on it
                    var sg = right ? 1f : -1f; const float half = 0.11f;
                    var tgt = new Vector3(mid.X + toW.X * reach * 0.95f + side.X * half * sg, mid.Y - 0.22f * reach, mid.Z + toW.Z * reach * 0.95f + side.Z * half * sg);
                    dir = Norm(new Vector3(tgt.X - S.X, tgt.Y - S.Y, tgt.Z - S.Z), toW);
                }
                else
                {
                    var off = 0.06f * (right ? 1f : -1f);
                    dir = Norm(new Vector3(toW.X * reach + side.X * off, -0.22f * reach, toW.Z * reach + side.Z * off), toW);
                }
                Turn(up, E - S, dir);
                E = Unity.Position(fo); H = Unity.Position(ha);
                Turn(fo, H - E, dir);
            }
        }
    }

    internal static class Pull
    {
        public static bool Active; public static Vector3 Dir, Lateral; public static float Speed, Accel;
        const uint QvelBit = 1u << 2;
        static readonly FieldRef SceneModel = new("physics.scene.model");
        static readonly FieldRef SceneData = new("physics.scene.data");
        static delegate* unmanaged<nint, uint, int> stateSize; static delegate* unmanaged<nint, nint, double*, uint, void> getState, setState;
        static readonly List<int> dofs = new(); static nint heldModel; static double[] buf = [];
        public static int BodyCount => dofs.Count;
        public static void SceneReset() { dofs.Clear(); heldModel = 0; }
        static float nextLog;

        static bool Available()
        {
            if (stateSize != null) return true;
            if (!GameNativeLibrary.TryLoad("pcore", out var lib)) return false;
            var a = NativeLibrary.GetExport(lib, "mj_stateSize"); var g = NativeLibrary.GetExport(lib, "mj_getState"); var s = NativeLibrary.GetExport(lib, "mj_setState");
            getState = (delegate* unmanaged<nint, nint, double*, uint, void>)g; setState = (delegate* unmanaged<nint, nint, double*, uint, void>)s; stateSize = (delegate* unmanaged<nint, uint, int>)a;
            return true;
        }
        static nint SceneNow() { if (!MjScene.get_InstanceExists()) return 0; var s = MjScene.get_Instance().Ptr; return s != 0 && !Unity.IsNull(s) ? s : 0; }

        /// <summary>Finds the rider's free bodies (the ragdoll parts, skis, poles) around the rider.</summary>
        public static bool Begin(Vector3 rider)
        {
            dofs.Clear(); heldModel = 0;
            try
            {
                var sc = SceneNow(); if (sc == 0) { Log("no physics scene"); return false; }
                var model = SceneModel.Get<nint>(sc); if (model == 0 || !Available()) { Log("no physics model / library"); return false; }
                var nv = stateSize(model, QvelBit);
                foreach (var joint in MjFreeJoint.Live())
                {
                    if (joint.IsNull || Unity.IsNull(joint.Ptr)) continue;
                    var at = Unity.Position(Unity.Transform(joint.Ptr));
                    if (Len(new Vector3(at.X - rider.X, at.Y - rider.Y, at.Z - rider.Z)) > 2.6f) continue;
                    var dof = new MjBaseJoint(joint.Ptr).get_DofAddress();
                    if (dof < 0 || dof + 6 > nv) continue;
                    dofs.Add(dof);
                }
                heldModel = model;
                if (dofs.Count == 0) { Log($"no free bodies within 2.6 m of the rider at {rider.X:0.0},{rider.Y:0.0},{rider.Z:0.0}"); return false; }
                Active = true; return true;
            }
            catch (Exception e) { Log("begin: " + e); return false; }
        }

        public static void Step(nint scene)
        {
            var model = scene == 0 ? 0 : SceneModel.Get<nint>(scene); var data = scene == 0 ? 0 : SceneData.Get<nint>(scene);
            if (!Active) { if (model != 0 && data != 0) { try { Hands.Step(model, data, 0.02f); } catch { } } return; }
            if (dofs.Count == 0 || scene == 0) return;
            if (model == 0 || data == 0 || !Available()) return;
            try { Hands.Step(model, data, Il2Cpp.Unbox<float>(Unity.CallStatic(Unity.Class("UnityEngine.Time"), "get_fixedDeltaTime")) is var fdt && fdt > 0.0005f ? fdt : 0.02f); } catch (Exception e) { if (pullErr != e.Message) { pullErr = e.Message; Log("hands: " + e.Message); } }
            if (model != heldModel) { Release("the physics scene was rebuilt"); return; }
            var len = stateSize(model, QvelBit); if (len <= 0 || len > 1_000_000) return;
            if (buf.Length != len) buf = new double[len];
            var dt = Il2Cpp.Unbox<float>(Unity.CallStatic(Unity.Class("UnityEngine.Time"), "get_fixedDeltaTime")); if (!(dt > 0.0005f && dt < 0.1f)) dt = 0.02f;
            var d = MjEngineTool.MjVector3(Dir);
            double dx = d.X, dy = d.Y, dz = d.Z; var dn = Math.Sqrt(dx * dx + dy * dy + dz * dz); if (dn < 1e-6) return; dx /= dn; dy /= dn; dz /= dn;
            // spring towards the rope line, capped
            var lat = Lateral; var ll = Len(lat); var corr = ll > 0.02f ? Math.Min(ll * 6f, 5f) * dt / ll : 0f;
            var lm = MjEngineTool.MjVector3(new Vector3(-lat.X * corr, 0, -lat.Z * corr)); double lx = lm.X, ly = lm.Y, lz = lm.Z;
            fixed (double* p = buf)
            {
                getState(model, data, p, QvelBit);
                double rootAlong = 0;
                for (var k = 0; k < dofs.Count; k++)
                {
                    var o = dofs[k]; double vx = p[o], vy = p[o + 1], vz = p[o + 2];
                    var along = vx * dx + vy * dy + vz * dz; if (k == 0) rootAlong = along;
                    if (along < Speed) { var dv = Math.Min(Speed - along, Accel * dt); vx += dx * dv; vy += dy * dv; vz += dz * dv; }
                    else { var dv = Math.Min(along - Speed, Accel * dt * 0.5); vx -= dx * dv; vy -= dy * dv; vz -= dz * dv; }   // the rope also holds the speed down: the strength decides how fast it gets there and how well it holds
                    p[o] = vx + lx; p[o + 1] = vy + ly; p[o + 2] = vz + lz;
                }
                if (!double.IsFinite(p[dofs[0]])) return;
                setState(model, data, p, QvelBit);
                if (Unity.Time > nextLog) { nextLog = Unity.Time + 1f; Log($"pulling: speed along the rope {rootAlong:0.0} m/s (wanted {Speed:0.0}), {dofs.Count} bodies, off the line {ll:0.0} m"); }
            }
        }
    }
}
