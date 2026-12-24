using System.Text.Json.Nodes;
using Jibbers.Sdk;
using Jibbers.Sdk.Interop;
using RickBackflip;

namespace HankModPack;

/// <summary>
/// The "Camera Tripod" object (Tools folder, next to the drone): a camera on a tripod whose head (the camera, not the legs) turns to follow the rider
/// or by hand. In the replay, the Photo camera tab films from it ("Camera view") with a camera viewfinder drawn over the picture.
/// Only what the other tabs do not have: the viewfinder, the information bar, the head, the shutter.
/// </summary>
internal static unsafe class PhotoCam
{
    // ---- settings (saved in "Hank Mod Pack/photo_camera.json")
    internal static bool Brackets = true, Focus = true, Cross = true, Info = true, Exposure = true, Battery = true, Flash = true;
    /// <summary>The viewfinder as a whole: on when any of its parts is on; setting it sets them all (each part also works on its own).</summary>
    internal static bool Overlay { get => Brackets || Focus || Cross || Info || Grid > 0; set { Brackets = Focus = Cross = Info = value; Grid = value ? Math.Max(Grid, 1) : 0; } }
    internal static float Vig, VigSize = 50f, VigSoft = 50f, Circle, CircleSoft = 30f;   // own vignette (dark corners) and round contour
    internal static nint ViewCam;   // the camera the replay is filmed with (set by the replay camera): the overlays are drawn by it, so that an exported video has them
    internal static bool MirrorGame = true;   // also put the bars / vignette / circle on the game's own effects
    static nint CamNow => ViewCam != 0 && !Unity.IsNull(ViewCam) ? ViewCam : 0;
    static nint rootCam, barCam, roundCam;
    internal static bool PreviewOverlay = true;   // the mod's own drawing of the bars / vignette / circle while editing (the exported video gets the game's own effects, see TimelineFx)
    internal static float Round, Inset, Soft;   // rounded vignette (a rounded frame): corner radius %, how far in it starts % of the height, soft edge %
    internal static float SideBars, TopBars;   // black bars (fraction of the width / height on each side), kept by the mod itself
    internal static int Grid = 1;            // 0 off, 1 thirds, 2 thirds + diagonals
    internal static bool Video;              // false = photo information, true = REC dot and time code
    internal static int ShutterI = 3, ApertureI = 2, IsoI = 2;
    internal static float Focal = 35f, Opacity = 85f, TrackSpeed = 4f, PanSpeed = 60f;
    internal static readonly int[] Shutters = { 30, 60, 125, 250, 500, 1000, 2000 };
    internal static readonly string[] Apertures = { "1.4", "1.8", "2.8", "4", "5.6", "8", "11", "16" };
    internal static readonly int[] Isos = { 100, 200, 400, 800, 1600, 3200, 6400 };
    static string File_ => PackFiles.Of("photo_camera.json");

    internal static void Load()
    {
        try
        {
            if (!System.IO.File.Exists(File_) || JsonNode.Parse(System.IO.File.ReadAllText(File_)) is not JsonObject o) return;
            bool B(string k, bool d) { try { return o[k] is JsonNode n ? n.GetValue<bool>() : d; } catch { return d; } }
            float F(string k, float d) { try { return o[k] is JsonNode n ? (float)n.GetValue<double>() : d; } catch { return d; } }
            Brackets = B("brackets", true); Focus = B("focus", true); Cross = B("cross", true); Info = B("info", true); Exposure = B("exposure", true); Battery = B("battery", true); PreviewOverlay = B("preview", true); MirrorGame = B("mirror", true); Flash = B("flash", true); Video = B("video", false);
            Grid = (int)F("grid", 1); ShutterI = (int)F("shutter", 3); ApertureI = (int)F("aperture", 2); IsoI = (int)F("iso", 2); Focal = F("focal", 35); Opacity = F("opacity", 85); TrackSpeed = F("track", 4); PanSpeed = F("pan", 60);
        }
        catch (Exception e) { Log("photo camera settings: " + e.Message); }
    }
    /// <summary>The picture effects of the Fisheye tab (bars, frame, vignette, circle) start off in every replay; they are not kept between replays.</summary>
    internal static void ResetLook() { SideBars = TopBars = Round = Inset = Soft = Vig = Circle = 0; VigSize = 50f; VigSoft = 50f; CircleSoft = 30f; }
    static bool loaded;
    internal static void Save()
    {
        try
        {
            var o = new JsonObject { ["overlay"] = Overlay, ["brackets"] = Brackets, ["focus"] = Focus, ["cross"] = Cross, ["info"] = Info, ["exposure"] = Exposure, ["battery"] = Battery, ["flash"] = Flash, ["video"] = Video,
                ["grid"] = Grid, ["shutter"] = ShutterI, ["aperture"] = ApertureI, ["iso"] = IsoI, ["focal"] = Focal, ["opacity"] = Opacity, ["track"] = TrackSpeed, ["preview"] = PreviewOverlay, ["mirror"] = MirrorGame, ["pan"] = PanSpeed, ["sidebars"] = SideBars, ["topbars"] = TopBars, ["vig"] = Vig, ["vigsize"] = VigSize, ["vigsoft"] = VigSoft, ["circle"] = Circle, ["circlesoft"] = CircleSoft, ["round"] = Round, ["inset"] = Inset, ["soft"] = Soft };
            System.IO.File.WriteAllText(File_, o.ToJsonString(global::HankModPack.PackFiles.Json));
        }
        catch (Exception e) { Log("photo camera settings: " + e.Message); }
    }
    static void Log(string m) => CustomObjectsStore.LogPublic("photo camera: " + m);

    // ---- the camera objects
    static int sel;
    internal static int Index { get => sel; set => sel = Math.Max(0, value); }
    internal static string CameraCategory = "Camera Tripod";
    /// <summary>A camera tripod in front of the view (replay editor: like the drone, it is placed from the tab, then moved with its position rows).</summary>
    internal static CustomInstance? PlaceNew() { try { var c = CustomObjectsStore.Place(CameraCategory, CustomObjectsStore.CamName); if (c != null) sel = Math.Max(0, Cameras().IndexOf(c)); return c; } catch (Exception e) { Log("place: " + e.Message); return null; } }
    internal static List<CustomInstance> Cameras() => CustomObjectsStore.Placed.Where(i => i.Name == CustomObjectsStore.CamName && i.HeadTr != 0).ToList();
    internal static CustomInstance? Current { get { var c = Cameras(); return c.Count == 0 ? null : c[Math.Clamp(sel, 0, c.Count - 1)]; } }
    internal static void Next() { var c = Cameras(); if (c.Count > 0) sel = (sel + 1) % c.Count; }
    internal static bool Viewing => global::HankModPack.ReplayCameraMod.Instance is { CameraViewOn: true };
    internal static string Status() { var c = Cameras(); return c.Count == 0 ? "No camera placed: put a Camera Tripod from the Tools folder of the object dropper." : $"Cameras placed: {c.Count}. Selected: #{Current!.Id}{(Viewing ? " (you are filming from it)" : "")}. Stick / arrow keys turn it while you film from it, P takes a photo."; }

    internal static void ToggleView()
    {
        if (global::HankModPack.ReplayCameraMod.Instance is not { } rc) return;
        if (Viewing) { rc.SetMode("Off"); return; }
        if (Current == null) { Toast.Show("No camera placed: take a Camera Tripod in the Tools folder of the object dropper.", 4f); return; }
        rc.SetMode("Camera view"); viewT0 = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    // ---- the shutter
    static int shot;   // 0 nothing, 1 hide the overlay and capture, 2 flash
    static float flashA;
    internal static void Shoot() { if (shot == 0) shot = 1; }

    // ---- drawing
    static OwnedGameObject? root; static nint vfRaw, flashRaw, vfTex, flashTex; static string vfSig = "";
    static long viewT0;
    static readonly nint[] corner = new nint[4]; static readonly string[] cornerShown = { "", "", "", "" };   // top left, top right, bottom left, bottom right
    static OwnedGameObject? barsRoot; static readonly nint[] barRect = new nint[4]; static string barSig = "";

    /// <summary>Black bars over the picture (4:3, 16:9, 21:9 and so on): drawn by the mod, so they do not depend on the game's own bands.</summary>
    static void BarsTick()
    {
        var want = PreviewOverlay && (SideBars > 0.001f || TopBars > 0.001f) && global::TimelineFx.TimelineFxMod.InReplayNow;
        if (!want) { if (barsRoot != null) { try { barsRoot.Dispose(); } catch { } barsRoot = null; barSig = ""; } return; }
        if (barsRoot != null && barCam != CamNow) { try { barsRoot.Dispose(); } catch { } barsRoot = null; }   // another camera: drawn again by it
        if (barsRoot == null || Unity.IsNull(barsRoot.Target))
        {
            barCam = CamNow; barsRoot = OverlayCanvas.BuildRoot("HankModPack.FrameBars", -50, barCam); barSig = "";
            for (var n = 0; n < 4; n++)
            {
                using var bg = OwnedGameObject.Create("Bar" + n);
                var img = bg.AddComponent("UnityEngine.UI.Image");
                UnityProperties.Set(img, "set_raycastTarget", false); UnityProperties.Set(img, "set_color", new Color(0, 0, 0, 1));
                barRect[n] = Unity.Call(img, "get_rectTransform");
                UnityProperties.Set(barRect[n], "set_offsetMin", new Vector2(0, 0)); UnityProperties.Set(barRect[n], "set_offsetMax", new Vector2(0, 0));
                bg.AttachTo(barsRoot.Transform);
            }
        }
        var sig = $"{SideBars:0.0000}|{TopBars:0.0000}"; if (sig == barSig) return; barSig = sig;
        float sx = Math.Clamp(SideBars, 0, 0.5f), ty = Math.Clamp(TopBars, 0, 0.5f);
        void A(int n, float x0, float y0, float x1, float y1) { UnityProperties.Set(barRect[n], "set_anchorMin", new Vector2(x0, y0)); UnityProperties.Set(barRect[n], "set_anchorMax", new Vector2(x1, y1)); }
        A(0, 0, 0, sx, 1); A(1, 1 - sx, 0, 1, 1); A(2, 0, 0, 1, ty); A(3, 0, 1 - ty, 1, 1);
    }

    static OwnedGameObject? roundRoot; static nint roundRaw, roundTex; static string roundSig = "";
    /// <summary>The rounded vignette: a black frame with rounded corners over the picture (radius, inset and soft edge are adjustable), under the game's interface.</summary>
    static void RoundTick()
    {
        var want = PreviewOverlay && (Round > 0.1f || Inset > 0.1f || Vig > 0.1f || Circle > 0.1f) && global::TimelineFx.TimelineFxMod.InReplayNow;
        if (!want)
        {
            if (roundRoot != null) { try { roundRoot.Dispose(); } catch { } roundRoot = null; roundRaw = 0; roundSig = ""; }
            if (roundTex != 0) { try { Unity.Destroy(roundTex); } catch { } roundTex = 0; }
            return;
        }
        if (roundRoot != null && roundCam != CamNow) { try { roundRoot.Dispose(); } catch { } roundRoot = null; }
        if (roundRoot == null || Unity.IsNull(roundRoot.Target))
        {
            roundCam = CamNow; roundRoot = OverlayCanvas.BuildRoot("HankModPack.RoundFrame", -49, roundCam); roundSig = "";
            using var child = OwnedGameObject.Create("Round");
            roundRaw = child.AddComponent("UnityEngine.UI.RawImage");
            UnityProperties.Set(roundRaw, "set_raycastTarget", false);
            var rect = Unity.Call(roundRaw, "get_rectTransform");
            UnityProperties.Set(rect, "set_anchorMin", new Vector2(0, 0)); UnityProperties.Set(rect, "set_anchorMax", new Vector2(1, 1));
            UnityProperties.Set(rect, "set_offsetMin", new Vector2(0, 0)); UnityProperties.Set(rect, "set_offsetMax", new Vector2(0, 0));
            child.AttachTo(roundRoot.Transform);
        }
        var sig = $"{Round:0.0}|{Inset:0.0}|{Soft:0.0}|{Vig:0.0}|{VigSize:0.0}|{VigSoft:0.0}|{Circle:0.0}|{CircleSoft:0.0}|{ScreenAspectNow():0.000}"; if (sig == roundSig) return; roundSig = sig;
        int w = 640, h = Math.Max(120, (int)(640 / ScreenAspectNow()));
        var px = new byte[w * h * 4];
        float hx = w / 2f - Inset / 100f * h, hy = h / 2f - Inset / 100f * h; var r = Math.Clamp(Round / 100f, 0f, 1f) * Math.Min(hx, hy); var soft = Soft / 100f * h * 0.25f + 0.8f;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var qx = Math.Abs(x + 0.5f - w / 2f) - (hx - r); var qy = Math.Abs(y + 0.5f - h / 2f) - (hy - r);
                var d = (float)Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r;   // < 0 inside the rounded frame
                var a = Round > 0.1f || Inset > 0.1f ? Math.Clamp((d + soft / 2f) / soft, 0f, 1f) : 0f;
                if (Vig > 0.1f)
                {   // vignette: the corners get dark, from a distance from the centre (size) over a width (softness)
                    var dx = (x + 0.5f - w / 2f) / (w / 2f); var dy = (y + 0.5f - h / 2f) / (h / 2f);
                    var rr = (float)Math.Sqrt(dx * dx + dy * dy) / 1.4142f; var st = Math.Clamp(VigSize / 100f, 0f, 1f); var wd = Math.Max(0.05f, VigSoft / 100f * 0.9f);
                    var t = Math.Clamp((rr - st) / wd, 0f, 1f); a = Math.Max(a, t * t * (3f - 2f * t) * Math.Clamp(Vig / 100f, 0f, 1f));
                }
                if (Circle > 0.1f)
                {   // round contour: a circle (100 = as high as the picture), black outside
                    var dd = (float)Math.Sqrt((x + 0.5f - w / 2f) * (x + 0.5f - w / 2f) + (y + 0.5f - h / 2f) * (y + 0.5f - h / 2f)); var cs = CircleSoft / 100f * h * 0.25f + 0.8f;
                    a = Math.Max(a, Math.Clamp((dd - Circle / 100f * h / 2f + cs / 2f) / cs, 0f, 1f));
                }
                var i = (y * w + x) * 4; px[i + 3] = (byte)(a * 255);
            }
        var old = roundTex; roundTex = Pin.Scene(HudArt.MakeTexture(px, w, h));
        Unity.Call(roundRaw, "set_texture", roundTex);
        if (old != 0) { try { Unity.Destroy(old); } catch { } }
    }
    static float ScreenAspectNow() { try { var a = (float)UnityEngine_Screen_W() / Math.Max(1, UnityEngine_Screen_H()); return a > 0.5f ? a : 16f / 9f; } catch { return 16f / 9f; } }
    static int UnityEngine_Screen_W() => Il2Cpp.Unbox<int>(Unity.CallStatic(Unity.Class("UnityEngine.Screen"), "get_width"));
    static int UnityEngine_Screen_H() => Il2Cpp.Unbox<int>(Unity.CallStatic(Unity.Class("UnityEngine.Screen"), "get_height"));

    static nint MakeCorner(string name, string align, float ax, float ay, float px, float py)
    {
        var font = HankFonts.Get(); if (font == 0) return 0;
        using var child = OwnedGameObject.Create(name);
        var tmp = child.AddComponent("TMPro.TextMeshProUGUI");
        Unity.Call(tmp, "set_font", font);
        UnityProperties.Set(tmp, "set_raycastTarget", false); UnityProperties.Set(tmp, "set_richText", true);
        UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field(align).Get<int>(0));
        UnityProperties.Set(tmp, "set_fontSize", 30f); UnityProperties.Set(tmp, "set_color", new Color(1, 1, 1, 1));
        var rect = Unity.Call(tmp, "get_rectTransform");
        UnityProperties.Set(rect, "set_anchorMin", new Vector2(ax, ay)); UnityProperties.Set(rect, "set_anchorMax", new Vector2(ax, ay)); UnityProperties.Set(rect, "set_pivot", new Vector2(px, py));
        UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(0, 0)); UnityProperties.Set(rect, "set_sizeDelta", new Vector2(700, 90));
        child.AttachTo(root!.Transform);
        return tmp;
    }
    static void SetCorner(int n, string text)
    {
        if (corner[n] == 0 || Unity.IsNull(corner[n]) || cornerShown[n] == text) return;
        cornerShown[n] = text; Unity.Call(corner[n], "set_text", Il2Cpp.String(text));
    }

    static void Rect(byte[] px, int w, int h, int x0, int y0, int x1, int y1, byte a)
    {
        x0 = Math.Clamp(x0, 0, w - 1); x1 = Math.Clamp(x1, 0, w - 1); y0 = Math.Clamp(y0, 0, h - 1); y1 = Math.Clamp(y1, 0, h - 1);
        for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) { var i = (y * w + x) * 4; px[i] = 255; px[i + 1] = 255; px[i + 2] = 255; px[i + 3] = a; }
    }
    static void Line(byte[] px, int w, int h, int xa, int ya, int xb, int yb, byte a)
    {
        var n = Math.Max(Math.Abs(xb - xa), Math.Abs(yb - ya)); if (n == 0) n = 1;
        for (var s = 0; s <= n; s++) { var x = xa + (xb - xa) * s / n; var y = ya + (yb - ya) * s / n; Rect(px, w, h, x, y, x + 1, y + 1, a); }
    }

    static byte[] Viewfinder(int w, int h)
    {
        var px = new byte[w * h * 4]; var a = (byte)Math.Clamp(Opacity * 2.55f, 20, 255); var t = 1;   // thickness (the picture is scaled up)
        var mx = w * 6 / 100; var my = h * 8 / 100; var ln = w * 5 / 100;
        if (Brackets)
            foreach (var (cx, cy, sx, sy) in new[] { (mx, my, 1, 1), (w - 1 - mx, my, -1, 1), (mx, h - 1 - my, 1, -1), (w - 1 - mx, h - 1 - my, -1, -1) })
            { Rect(px, w, h, Math.Min(cx, cx + sx * ln), cy - t, Math.Max(cx, cx + sx * ln), cy + t, a); Rect(px, w, h, cx - t, Math.Min(cy, cy + sy * ln), cx + t, Math.Max(cy, cy + sy * ln), a); }
        if (Grid >= 1)
        {
            byte ga = (byte)(a * 0.55f);
            foreach (var f in new[] { 1, 2 }) { Rect(px, w, h, w * f / 3 - 0, 0, w * f / 3 + 0, h - 1, ga); Rect(px, w, h, 0, h * f / 3, w - 1, h * f / 3, ga); }
            if (Grid >= 2) { Line(px, w, h, 0, 0, w - 1, h - 1, (byte)(ga / 2)); Line(px, w, h, w - 1, 0, 0, h - 1, (byte)(ga / 2)); }
        }
        if (Focus)
        {
            var bw = w * 8 / 100; var bh = bw * 2 / 3; var cx = w / 2; var cy = h / 2; var k = bw / 3;
            foreach (var (sx, sy) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            { var x = cx + sx * bw / 2; var y = cy + sy * bh / 2; Rect(px, w, h, Math.Min(x, x - sx * k), y - t, Math.Max(x, x - sx * k), y + t, a); Rect(px, w, h, x - t, Math.Min(y, y - sy * k), x + t, Math.Max(y, y - sy * k), a); }
        }
        if (Cross) { var cx = w / 2; var cy = h / 2; var s = w * 8 / 1000 + 3; Rect(px, w, h, cx - s, cy, cx + s, cy, a); Rect(px, w, h, cx, cy - s, cx, cy + s, a); }
        return px;
    }

    static nint Tex(byte[] px, int w, int h) => HudArt.MakeTexture(px, w, h);

    static void BuildRoot()
    {
        rootCam = CamNow; root = OverlayCanvas.BuildRoot("HankModPack.PhotoView", 880, rootCam);
        float ix0 = Math.Clamp(SideBars, 0, 0.45f), iy0 = Math.Clamp(TopBars, 0, 0.45f);   // the visible picture: inside the black bars
        nint Img(string name, nint tex, bool inner)
        {
            using var child = OwnedGameObject.Create(name);
            var raw = child.AddComponent("UnityEngine.UI.RawImage");
            UnityProperties.Set(raw, "set_raycastTarget", false);
            var rect = Unity.Call(raw, "get_rectTransform");
            UnityProperties.Set(rect, "set_anchorMin", inner ? new Vector2(ix0, iy0) : new Vector2(0, 0)); UnityProperties.Set(rect, "set_anchorMax", inner ? new Vector2(1 - ix0, 1 - iy0) : new Vector2(1, 1));
            UnityProperties.Set(rect, "set_offsetMin", new Vector2(0, 0)); UnityProperties.Set(rect, "set_offsetMax", new Vector2(0, 0));
            if (tex != 0) Unity.Call(raw, "set_texture", tex);
            child.AttachTo(root!.Transform);
            return raw;
        }
        var asp = ScreenAspectNow() * (1 - 2 * ix0) / Math.Max(0.1f, 1 - 2 * iy0); var vh = Math.Clamp((int)(960 / asp), 200, 960);   // the picture is drawn in the shape of the visible frame (4:3, 16:9, 21:9...)
        vfTex = Pin.Scene(Tex(Viewfinder(960, vh), 960, vh)); vfRaw = Img("Viewfinder", vfTex, true);
        var white = new byte[] { 255, 255, 255, 255 }; flashTex = Pin.Scene(Tex(white, 1, 1)); flashRaw = Img("Flash", flashTex, false);
        float Fx(float f) => ix0 + (1 - 2 * ix0) * f;
        float Fy(float f) => iy0 + (1 - 2 * iy0) * f;
        corner[0] = MakeCorner("TL", "TopLeft", Fx(0.075f), Fy(0.915f), 0, 1); corner[1] = MakeCorner("TR", "TopRight", Fx(0.925f), Fy(0.915f), 1, 1);
        corner[2] = MakeCorner("BL", "BottomLeft", Fx(0.075f), Fy(0.085f), 0, 0); corner[3] = MakeCorner("BR", "BottomRight", Fx(0.925f), Fy(0.085f), 1, 0);
        for (var n = 0; n < 4; n++) cornerShown[n] = "";
        vfSig = Sig();
        SetFlash(0f);
    }
    static string Sig() => $"{Brackets}|{Grid}|{Focus}|{Cross}|{Opacity}|{SideBars:0.000}|{TopBars:0.000}";
    static void Drop()
    {
        try { root?.Dispose(); } catch { }
        foreach (var t in new[] { vfTex, flashTex }) if (t != 0) { try { Unity.Destroy(t); } catch { } }
        root = null; vfRaw = flashRaw = 0; vfTex = flashTex = 0; vfSig = "";
        for (var n = 0; n < 4; n++) { corner[n] = 0; cornerShown[n] = ""; }
    }
    /// <summary>The scene changes: nothing of the old one is kept (camera, windows, pictures).</summary>
    internal static void SceneReset()
    {
        ViewCam = 0; Drop();
        try { barsRoot?.Dispose(); } catch { } barsRoot = null; barSig = "";
        try { roundRoot?.Dispose(); } catch { } roundRoot = null; roundRaw = 0; roundSig = "";
        if (roundTex != 0) { try { Unity.Destroy(roundTex); } catch { } roundTex = 0; }
    }
    static void SetFlash(float a) { if (flashRaw == 0 || Unity.IsNull(flashRaw)) return; var c = new Color(1, 1, 1, Math.Clamp(a, 0, 1)); Unity.Call(flashRaw, "set_color", (nint)(&c)); }
    static void SetVf(bool on) { if (root == null || Unity.IsNull(root.Target)) return; var b = (byte)(on ? 1 : 0); Unity.Call(root.Target, "SetActive", (nint)(&b)); }

    static string Timecode() { var s = (int)((System.Diagnostics.Stopwatch.GetTimestamp() - viewT0) / (double)System.Diagnostics.Stopwatch.Frequency); return $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}"; }

    /// <summary>Every frame (called with the objects): the viewfinder over the picture while the replay is filmed from a camera, the shutter, the flash.</summary>
    internal static void Tick(float dt)
    {
        try
        {
            if (!loaded) { loaded = true; Load(); }
            BarsTick(); RoundTick();
            var on = Viewing;
            if (on && Input.GameFocused && Input.IsDown(Key.P) && !pDown) Shoot();
            pDown = Input.IsDown(Key.P);
            if (!on) { if (root != null) Drop(); shot = 0; flashA = 0; return; }
            if (root != null && rootCam != CamNow) Drop();
            if (root == null || Unity.IsNull(root.Target)) BuildRoot();
            if (vfSig != Sig())
            {   // a viewfinder option changed: its picture is drawn again
                Drop(); BuildRoot();
            }
            // the shutter: first the picture is taken without the viewfinder, then the flash
            if (shot == 1)
            {
                SetVf(false);
                try
                {
                    var dir = System.IO.Path.Combine(PackFiles.Dir, "Photos"); System.IO.Directory.CreateDirectory(dir);
                    var path = System.IO.Path.Combine(dir, $"Photo_{DateTime.Now:yyyyMMdd_HHmmss}.png"); var sup = 1;
                    Unity.CallStatic(Unity.Class("UnityEngine.ScreenCapture"), "CaptureScreenshot", Il2Cpp.String(path), (nint)(&sup));
                    Log("photo taken: " + path); Toast.Show("Photo saved in Hank Mod Pack / Photos", 3f, good: true);
                }
                catch (Exception e) { Log("photo failed: " + e.Message); Toast.Show("The photo could not be taken (see the log).", 4f); }
                shot = 2; flashA = Flash ? 1f : 0f; return;
            }
            if (shot == 2) { shot = 0; }
            SetVf(true);
            if (flashA > 0) { SetFlash(flashA); flashA -= dt * 3f; if (flashA < 0) flashA = 0; } else SetFlash(0f);
            // the information, in the four corners like a camera's screen (white, same as the viewfinder lines)
            var al = (int)Math.Clamp(Opacity * 2.55f, 20, 255); var col = $"<alpha=#{al:X2}>";
            if (Info)
            {
                var rec = Video && ((int)(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency * 1.6) % 2 == 0);
                SetCorner(0, col + "<smallcaps>" + (Video ? (rec ? "<color=#FF3030>\u25CF</color> REC   " : "<color=#00000000>\u25CF</color> REC   ") + Timecode() : "\u25A0 PHOTO   <size=70%>[ AF-S ]</size>") + "</smallcaps>");
                SetCorner(1, col + "<smallcaps>" + (Battery ? "BATT 87%\n" : "") + DateTime.Now.ToString("yy / MM / dd") + "</smallcaps>");
                SetCorner(2, col + "<smallcaps>" + (Exposure ? $"1/{Shutters[Math.Clamp(ShutterI, 0, Shutters.Length - 1)]}    F{Apertures[Math.Clamp(ApertureI, 0, Apertures.Length - 1)]}    ISO {Isos[Math.Clamp(IsoI, 0, Isos.Length - 1)]}" : "") + "</smallcaps>");
                SetCorner(3, col + "<smallcaps>" + (Exposure ? $"{Focal:0}MM" : "") + "</smallcaps>");
            }
            else for (var n = 0; n < 4; n++) SetCorner(n, "");
        }
        catch (Exception e) { Log("tick: " + e.Message); }
    }
    static bool pDown;
}
