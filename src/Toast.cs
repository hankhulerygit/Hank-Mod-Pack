using Jibbers.Sdk;
using Jibbers.Sdk.Interop;
using RickBackflip;

namespace HankModPack;

/// <summary>A short message at the top of the screen, in the game's own font (used for "loaded" and "update available"). Safe to call from any thread.</summary>
internal static class Toast
{
    const float ActH = 104f;   // the install row (56) and the "ignore" row under it (48)
    static OwnedGameObject? root;
    static int serial;
    static OwnedGameObject? cur; static List<nint>? curTex;   // while the counting box is built: where the pictures and words go (it is a second panel, next to the update message)
    static bool sticky;   // the update details: stay until B / Circle / Esc (or a menu / a game), and no other message replaces them

    /// <summary>Always queued from a worker thread: building the message from inside a game callback (the quick menu's own update) crashed the game.</summary>
    internal static void Show(string message, float seconds = 5f, int tries = 6, bool good = false, bool stay = false, bool bottom = false)
        => Task.Run(() => MainThread.Run(() => Build(message, seconds, tries, good, stay, bottom)));

    /// <summary>good = a small green confirmation (for example "up to date"), otherwise the usual message with a red first line.</summary>
    static void Build(string message, float seconds, int tries, bool good, bool stay = false, bool bottom = false)
    {
        if (sticky && !stay) return;   // the update details are being read: nothing replaces them
        {
            try
            {
                var font = HankFonts.Get();
                if (font == 0)
                {
                    // The game's fonts are not there yet (still loading): try again a few seconds later.
                    if (tries > 0) Task.Delay(4000).ContinueWith(_ => Show(message, seconds, tries - 1, good, stay, bottom));
                    return;
                }
                Hide();
                sticky = stay;
                var my = ++serial;
                root = OverlayCanvas.BuildRoot("HankModPack.Toast", 30500);
                var lines = message.Split('\n').Length;
                // A last line asking to install ("... to install"): drawn with the button pictures (Triangle / Y, Alt Gr) instead of words.
                var action = !good && lines > 1 && message.Split('\n')[^1].Contains("to install");
                var consent = !good && stay && message.Split('\n')[^1].Trim() == "[consent]";   // the counting question: its last line is drawn with the button pictures (R1 accept / L1 refuse)
                var closeH = stay && !consent ? 52f : 0f;   // the Circle / B close row, drawn with the button pictures
                var extra = action ? ActH : consent ? 60f : closeH;
                var textLines = action || consent ? lines - 1 : lines;
                var panelH = good ? 48f : textLines <= 1 ? 70f : 44f + 44f + Math.Max(0, textLines - 2) * 28f + 20f;
                panelH += extra;
                if (message.Contains("[v]")) panelH += 34f;   // the version number is drawn bigger
                var width = good ? 460f : 720f;
                // On the right of the screen, clear of the game menu: placed from the left edge with the real canvas width (the canvas rectangle itself can be stale at launch).
                var canvasW = 1920f;
                try { canvasW = ScreenLayout.CanvasSize().Width; } catch { }
                var left = bottom ? Math.Max(20f, (canvasW - width) / 2f) : Math.Max(20f, canvasW - width - 40f);   // bottom: centred at the bottom of the screen
                var top = new Vector2(0f, 1f);   // from the top-left corner: the panel stays clear of the game menu and does not depend on the canvas width
                using var child = OwnedGameObject.Create("Text");
                var tmp = child.AddComponent("TMPro.TextMeshProUGUI");
                Unity.Call(tmp, "set_font", font);
                UnityProperties.Set(tmp, "set_raycastTarget", false);
                UnityProperties.Set(tmp, "set_richText", true);
                UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field("Center").Get<int>(0));
                UnityProperties.Set(tmp, "set_fontSize", good ? 22f : 24f);
                try { UnityProperties.Set(tmp, "set_color", new Color(1, 1, 1, 1)); } catch { }
                try { UnityProperties.Set(tmp, "set_outlineWidth", 0.25f); UnityProperties.Set(tmp, "set_outlineColor", new Color32(10, 10, 24, 255)); } catch { }
                // First line: bigger and red. Text from outside (the update details) cannot carry tags.
                var clean = new string(message.Where(c => !char.IsControl(c) || c == '\n').ToArray()).Replace('<', '(').Replace('>', ')');
                if (action || consent) clean = clean[..clean.LastIndexOf('\n')];
                // First line: bigger and red. Middle lines (the details): smaller. A last line that asks for something ("... to install", "Restart ..."): big and coloured.
                var parts = clean.Split('\n');
                string rich = ""; var scrollHint = false;
                static string Ver(string p) => "<size=220%><color=#5BE38C><b>" + p.Substring(3) + "</b></color></size>";   // the update's number: big and green
                var pct = stay ? 62 : 78;
                string Rich(int detail)
                {
                    var sb2 = new System.Text.StringBuilder("<size=130%><color=#FF4040><b>" + parts[0] + "</b></color></size>");
                    for (var i = 1; i < parts.Length; i++) sb2.Append('\n').Append(parts[i].StartsWith("[v]") ? Ver(parts[i]) : "<size=" + detail + "%>" + parts[i] + "</size>");
                    if (stay && scrollHint) sb2.Append("\n<size=70%><color=#FFD23F><b>Right stick: scroll</b></color></size>");
                    return sb2.ToString();
                }
                if (stay) rich = Rich(pct);
                else if (good) rich = "<color=#5BE38C>" + clean + "</color>";
                else if (parts.Length == 1) rich = "<size=130%><color=#FF4040><b>" + clean + "</b></color></size>";
                else
                {
                    var sb = new System.Text.StringBuilder("<size=130%><color=#FF4040><b>" + parts[0] + "</b></color></size>");
                    for (var i = 1; i < parts.Length; i++)
                    {
                        var last = i == parts.Length - 1 && (parts[i].Contains("to install") || parts[i].StartsWith("Restart"));
                        sb.Append('\n').Append(parts[i].StartsWith("[v]") ? Ver(parts[i]) : last ? "<size=135%><color=#FFD23F><b>" + parts[i] + "</b></color></size>" : "<size=78%>" + parts[i] + "</size>");
                    }
                    rich = sb.ToString();
                }
                Unity.Call(tmp, "set_text", Il2Cpp.String(rich));
                float viewH = 0f, contentH = 0f; var scrollable = false;
                if (stay)
                {
                    // Too long for the screen: it scrolls (right stick) instead of shrinking.
                    var canvasH = 1080f;
                    try { canvasH = ScreenLayout.CanvasSize().Height; } catch { }
                    try
                    {
                        UnityProperties.Set(Unity.Call(tmp, "get_rectTransform"), "set_sizeDelta", new Vector2(width - 30f, 2000f));
                        contentH = Unity.Call<float>(tmp, "get_preferredHeight");
                        if (contentH + 32f > canvasH - 120f)
                        {
                            scrollable = true; scrollHint = true; Unity.Call(tmp, "set_text", Il2Cpp.String(Rich(pct)));
                            contentH = Unity.Call<float>(tmp, "get_preferredHeight"); viewH = canvasH - 120f - 32f - closeH;
                        }
                    }
                    catch { }
                }
                var rect = Unity.Call(tmp, "get_rectTransform");
                UnityProperties.Set(rect, "set_anchorMin", top);
                UnityProperties.Set(rect, "set_anchorMax", top);
                UnityProperties.Set(rect, "set_pivot", top);
                UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(left + 15f, -46));
                UnityProperties.Set(rect, "set_sizeDelta", new Vector2(width - 30f, 1000f));
                // The panel follows the real text height, so every window font fits (wide fonts wrap onto more lines).
                try
                {
                    var measured = Unity.Call<float>(tmp, "get_preferredHeight");
                    if (measured > 1f) panelH = Math.Max(good ? 48f : 70f, 16f + measured + 16f + extra);
                    if (scrollable) panelH = viewH + 32f + closeH;
                }
                catch { }
                UnityProperties.Set(rect, "set_sizeDelta", scrollable ? new Vector2(width - 30f, contentH) : new Vector2(width - 30f, panelH - (good ? 20f : 30f) - extra));
                var shift = 0f;
                if (bottom)
                {
                    var canvasH2 = 1080f; try { canvasH2 = ScreenLayout.CanvasSize().Height; } catch { }
                    shift = Math.Max(0f, canvasH2 - 100f - panelH);
                    UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(left + 15f, -46 - shift));
                }
                using (var bg = OwnedGameObject.Create("Panel"))
                {
                    var img = bg.AddComponent("UnityEngine.UI.Image");
                    UnityProperties.Set(img, "set_raycastTarget", false);
                    try { UnityProperties.Set(img, "set_color", new Color(0.03f, 0.03f, 0.06f, 0.95f)); } catch { }
                    var r = Unity.Call(img, "get_rectTransform");
                    UnityProperties.Set(r, "set_anchorMin", top); UnityProperties.Set(r, "set_anchorMax", top); UnityProperties.Set(r, "set_pivot", top);
                    UnityProperties.Set(r, "set_anchoredPosition", new Vector2(left, -30 - shift));
                    UnityProperties.Set(r, "set_sizeDelta", new Vector2(width, panelH));
                    bg.AttachTo(root.Transform);
                }
                nint scrollRect = 0;
                if (scrollable)
                {
                    using var vp = OwnedGameObject.Create("Viewport");
                    var mask = vp.AddComponent("UnityEngine.UI.RectMask2D");
                    var vr = Unity.Call(mask, "get_rectTransform");
                    UnityProperties.Set(vr, "set_anchorMin", top); UnityProperties.Set(vr, "set_anchorMax", top); UnityProperties.Set(vr, "set_pivot", top);
                    UnityProperties.Set(vr, "set_anchoredPosition", new Vector2(left + 15f, -46 - shift));
                    UnityProperties.Set(vr, "set_sizeDelta", new Vector2(width - 30f, viewH));
                    vp.AttachTo(root.Transform);
                    child.AttachTo(vp.Transform);
                    UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(0f, 0f));
                    scrollRect = rect;
                }
                else child.AttachTo(root.Transform);
                if (action) ActionRow(font, left, width, 30f + panelH - 58f - 48f);
                if (consent) ConsentRow(font, left, width, 30f + panelH - 56f - shift);
                if (closeH > 0f) CloseRow(font, left, width, 30f + shift + panelH - closeH - 4f, light: true);
                if (stay)
                {
                    seconds = 900f;
                    Task.Run(async () =>
                    {
                        await Task.Delay(700);
                        var scrollY = 0f;
                        while (serial == my)
                        {
                            var close = Input.IsDown(Key.Escape);
                            var ry = 0f;
                            for (var slot = 0; slot < 4; slot++)
                            {
                                var pad = Gamepad.Read(slot);
                                if (!pad.Connected) continue;
                                if ((pad.Buttons & PadButton.B) != 0) close = true;
                                var d = pad.WithDeadzone(0.2f); if (Math.Abs(d.RightY) > Math.Abs(ry)) ry = d.RightY;
                            }
                            if (Input.IsDown(Key.Down)) ry = -1f; else if (Input.IsDown(Key.Up)) ry = 1f;
                            if (scrollable && ry != 0f)
                            {
                                var maxY = Math.Max(0f, contentH - viewH);
                                scrollY = Math.Clamp(scrollY - ry * 900f * 0.06f, 0f, maxY);
                                var yy = scrollY;
                                MainThread.Run(() => { try { if (serial == my && scrollRect != 0 && !Unity.IsNull(scrollRect)) UnityProperties.Set(scrollRect, "set_anchoredPosition", new Vector2(0f, yy)); } catch { } });
                            }
                            if (close) { MainThread.Run(() => { if (serial == my) Hide(); }); return; }
                            await Task.Delay(60);
                        }
                    });
                }
                Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => MainThread.Run(() => { if (serial == my) Hide(); }));
            }
            catch { Hide(); }
        }
    }

    static readonly List<nint> textures = new();

    /// <summary>"[Triangle] / [Y] or [Alt Gr] to install", centred in the panel; the row starts rowY below the top of the canvas.</summary>
    static void ActionRow(nint font, float left, float width, float rowY)
    {
        const float pic = 72f, picH = 36f, rowH = 44f;
        var total = pic + 22f + pic + 38f + 108f + 150f + 5 * 8f;
        var x = left + (width - total) / 2f;
        var py = rowY + (rowH - picH) / 2f;

        Picture(Tex(ButtonArt.Render(PadBtn.Y, PadStyle.PlayStation, out var w1, out var h1), w1, h1), x, py, pic, picH); x += pic + 8f;
        Words(font, "/", 32f, "#FFFFFF", x, rowY, 22f, rowH); x += 22f + 8f;
        Picture(Tex(ButtonArt.Render(PadBtn.Y, PadStyle.Xbox, out var w2, out var h2), w2, h2), x, py, pic, picH);
        var (yl, yc) = ButtonArt.Label(PadBtn.Y, PadStyle.Xbox);
        Words(font, $"<b>{yl}</b>", 26f, $"#{(int)(yc.R * 255):X2}{(int)(yc.G * 255):X2}{(int)(yc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
        Words(font, "or", 28f, "#C8D0E0", x, rowY, 38f, rowH); x += 38f + 8f;
        var capW = 100f; var capH = 38f;
        Picture(Tex(ButtonArt.RenderRounded((int)capW * 2, (int)capH * 2, 14f, new ButtonArt.Rgba(0.17f, 0.19f, 0.25f), new ButtonArt.Rgba(0.75f, 0.8f, 0.9f), 3f), (int)capW * 2, (int)capH * 2),
            x, rowY + (rowH - capH) / 2f, capW, capH);
        Words(font, "<b>Alt Gr</b>", 23f, "#FFFFFF", x, rowY, capW, rowH); x += capW + 8f + 8f;
        Words(font, "<b>to install</b>", 26f, "#FFD23F", x, rowY, 170f, rowH);
        IgnoreRow(font, left, width, rowY + rowH + 4f);
    }

    /// <summary>"[R1] / [RB] accept     [L1] / [LB] refuse", drawn with the button pictures, centred.</summary>
    static void ConsentRow(nint font, float left, float width, float rowY, bool dark = false)
    {
        const float pic = 72f, picH = 36f, rowH = 44f;
        var total = 2 * (pic + 22f + pic + 130f + 4 * 8f) + 40f;
        var x = left + (width - total) / 2f;
        var py = rowY + (rowH - picH) / 2f;
        void Group(PadBtn b, string word, string hex)
        {
            var (pl, pc) = ButtonArt.Label(b, PadStyle.PlayStation);
            Picture(Tex(ButtonArt.Render(b, PadStyle.PlayStation, out var w1, out var h1), w1, h1), x, py, pic, picH);
            Words(font, $"<b>{pl}</b>", 26f, $"#{(int)(pc.R * 255):X2}{(int)(pc.G * 255):X2}{(int)(pc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
            Words(font, "/", 32f, dark ? "#1A1A22" : "#FFFFFF", x, rowY, 22f, rowH); x += 22f + 8f;
            var (xl, xc) = ButtonArt.Label(b, PadStyle.Xbox);
            Picture(Tex(ButtonArt.Render(b, PadStyle.Xbox, out var w2, out var h2), w2, h2), x, py, pic, picH);
            Words(font, $"<b>{xl}</b>", 26f, $"#{(int)(xc.R * 255):X2}{(int)(xc.G * 255):X2}{(int)(xc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
            Words(font, "<b>" + word + "</b>", 28f, hex, x, rowY, 130f, rowH); x += 130f + 8f;
        }
        Group(PadBtn.LB, "refuse", dark ? "#3A3A48" : "#C8D0E0"); x += 40f;   // L1 / LB on the left, R1 / RB on the right
        Group(PadBtn.RB, "accept", dark ? "#0B6B2A" : "#5BE38C");
    }

    /// <summary>"[Circle] / [B] or [Esc] to ignore", drawn with the button pictures, centred under the install row.</summary>
    static void IgnoreRow(nint font, float left, float width, float rowY)
    {
        const float pic = 72f, picH = 36f, rowH = 44f, capW = 70f, capH = 38f;
        var total = pic + 22f + pic + 38f + capW + 150f + 5 * 8f;
        var x = left + (width - total) / 2f;
        var py = rowY + (rowH - picH) / 2f;

        Picture(Tex(ButtonArt.Render(PadBtn.B, PadStyle.PlayStation, out var w1, out var h1), w1, h1), x, py, pic, picH); x += pic + 8f;
        Words(font, "/", 32f, "#FFFFFF", x, rowY, 22f, rowH); x += 22f + 8f;
        Picture(Tex(ButtonArt.Render(PadBtn.B, PadStyle.Xbox, out var w2, out var h2), w2, h2), x, py, pic, picH);
        var (bl, bc) = ButtonArt.Label(PadBtn.B, PadStyle.Xbox);
        Words(font, $"<b>{bl}</b>", 26f, $"#{(int)(bc.R * 255):X2}{(int)(bc.G * 255):X2}{(int)(bc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
        Words(font, "or", 28f, "#C8D0E0", x, rowY, 38f, rowH); x += 38f + 8f;
        Picture(Tex(ButtonArt.RenderRounded((int)capW * 2, (int)capH * 2, 14f, new ButtonArt.Rgba(0.17f, 0.19f, 0.25f), new ButtonArt.Rgba(0.75f, 0.8f, 0.9f), 3f), (int)capW * 2, (int)capH * 2),
            x, rowY + (rowH - capH) / 2f, capW, capH);
        Words(font, "<b>Esc</b>", 23f, "#FFFFFF", x, rowY, capW, rowH); x += capW + 8f + 8f;
        Words(font, "<b>to ignore</b>", 26f, "#C8D0E0", x, rowY, 170f, rowH);
    }

    static nint Tex(byte[] rgba, int w, int h)
    {
        var t = HudArt.MakeTexture(rgba, w, h);
        (curTex ?? textures).Add(t);
        return t;
    }

    static void Picture(nint texture, float x, float y, float w, float h)
    {
        using var go = OwnedGameObject.Create("Image");
        var raw = go.AddComponent("UnityEngine.UI.RawImage");
        UnityProperties.Set(raw, "set_raycastTarget", false);
        Unity.Call(raw, "set_texture", texture);
        Place(Unity.Call(raw, "get_rectTransform"), x, y, w, h);
        go.AttachTo((cur ?? root)!.Transform);
    }

    static void Words(nint font, string rich, float size, string hex, float x, float y, float w, float h)
    {
        using var go = OwnedGameObject.Create("Words");
        var tmp = go.AddComponent("TMPro.TextMeshProUGUI");
        Unity.Call(tmp, "set_font", font);
        UnityProperties.Set(tmp, "set_raycastTarget", false);
        UnityProperties.Set(tmp, "set_richText", true);
        UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field("Center").Get<int>(0));
        UnityProperties.Set(tmp, "set_fontSize", size);
        try { UnityProperties.Set(tmp, "set_outlineWidth", 0.2f); UnityProperties.Set(tmp, "set_outlineColor", new Color32(10, 10, 24, 255)); } catch { }
        Unity.Call(tmp, "set_text", Il2Cpp.String($"<color={hex}>{rich}</color>"));
        Place(Unity.Call(tmp, "get_rectTransform"), x, y, w, h);
        go.AttachTo((cur ?? root)!.Transform);
    }

    /// <summary>Placed from the top-left corner of the screen canvas (y counts down).</summary>
    static void Place(nint rect, float x, float y, float w, float h)
    {
        var top = new Vector2(0f, 1f);
        UnityProperties.Set(rect, "set_anchorMin", top); UnityProperties.Set(rect, "set_anchorMax", top); UnityProperties.Set(rect, "set_pivot", top);
        UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(x, -y));
        UnityProperties.Set(rect, "set_sizeDelta", new Vector2(w, h));
    }

    /// <summary>Removes the message now (a menu was opened).</summary>
    internal static void Dismiss() => Task.Run(() => MainThread.Run(() => { if (!sticky) Hide(); }));   // the update details stay until Circle

    /// <summary>Hide from a game callback: queued, then a short message can follow with ShowAfterHide.</summary>
    internal static void HideAsync() => Task.Run(() => MainThread.Run(Hide));
    internal static void ShowAfterHide(string message, float seconds, bool good = false, bool stay = false) { HideAsync(); Task.Delay(400).ContinueWith(_ => Show(message, seconds, good: good, stay: stay)); }

    internal static void Hide()
    {
        sticky = false;
        try { root?.Dispose(); } catch { }
        root = null;
        foreach (var t in textures) { try { Unity.Class("UnityEngine.Object").Method("Destroy", 1).Invoke(0, t); } catch { } }
        textures.Clear();
    }

    // ---------------------------------------------------------------- the counting question: a yellow panel at the bottom centre, shown together with the update message (its own panel)
    static OwnedGameObject? croot; static readonly List<nint> ctex = new();
    internal static void ConsentShow(string title, string body, int tries = 8) => Task.Run(() => MainThread.Run(() => BuildConsent(title, body, tries)));
    /// <summary>The answer to the counting question ("Thank you!"): shown in the same yellow panel, without buttons, for a few seconds. The update message is left alone.</summary>
    internal static void ConsentNote(string title, float seconds = 2.5f)
    {
        Task.Run(() => MainThread.Run(() => BuildConsent(title, "", 8, false)));
        Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => MainThread.Run(() => { if (croot != null && noteSerial == mySerialNote) HideConsent(); }));
    }
    static int noteSerial, mySerialNote;
    internal static void ConsentHide() => Task.Run(() => MainThread.Run(HideConsent));
    static void HideConsent()
    {
        try { croot?.Dispose(); } catch { }
        croot = null;
        foreach (var t in ctex) { try { Unity.Class("UnityEngine.Object").Method("Destroy", 1).Invoke(0, t); } catch { } }
        ctex.Clear();
    }
    /// <summary>"[Circle] / [B] close", drawn with the button pictures, centred (dark words for the yellow panel).</summary>
    static void CloseRow(nint font, float left, float width, float rowY, bool light = false)
    {
        const float pic = 72f, picH = 36f, rowH = 44f;
        var total = 2 * pic + 22f + 16f + 110f;
        var x = left + (width - total) / 2f; var py = rowY + (rowH - picH) / 2f;
        var (pl, pc) = ButtonArt.Label(PadBtn.B, PadStyle.PlayStation);
        Picture(Tex(ButtonArt.Render(PadBtn.B, PadStyle.PlayStation, out var w1, out var h1), w1, h1), x, py, pic, picH);
        Words(font, $"<b>{pl}</b>", 26f, $"#{(int)(pc.R * 255):X2}{(int)(pc.G * 255):X2}{(int)(pc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
        Words(font, "/", 32f, light ? "#FFFFFF" : "#1A1A22", x, rowY, 22f, rowH); x += 22f + 8f;
        var (xl, xc) = ButtonArt.Label(PadBtn.B, PadStyle.Xbox);
        Picture(Tex(ButtonArt.Render(PadBtn.B, PadStyle.Xbox, out var w2, out var h2), w2, h2), x, py, pic, picH);
        Words(font, $"<b>{xl}</b>", 26f, $"#{(int)(xc.R * 255):X2}{(int)(xc.G * 255):X2}{(int)(xc.B * 255):X2}", x, rowY, pic, rowH); x += pic + 8f;
        Words(font, "<b>close</b>", 26f, light ? "#FFD23F" : "#3A3A48", x, rowY, 110f, rowH);
    }
    static void BuildConsent(string title, string body, int tries, bool buttons = true)
    {
        try
        {
            var font = HankFonts.Get();
            if (font == 0) { if (tries > 0) Task.Delay(2000).ContinueWith(_ => ConsentShow(title, body, tries - 1)); return; }
            noteSerial++; mySerialNote = noteSerial;
            HideConsent();
            croot = OverlayCanvas.BuildRoot("HankModPack.Consent", 30400);
            cur = croot; curTex = ctex;
            try
            {
                const float width = 900f, rowH = 56f;
                float canvasW = 1920f, canvasH = 1080f;
                try { var cs = ScreenLayout.CanvasSize(); canvasW = cs.Width; canvasH = cs.Height; } catch { }
                var left = Math.Max(20f, (canvasW - width) / 2f); var top = new Vector2(0f, 1f);
                using var child = OwnedGameObject.Create("Text");
                var tmp = child.AddComponent("TMPro.TextMeshProUGUI");
                Unity.Call(tmp, "set_font", font);
                UnityProperties.Set(tmp, "set_raycastTarget", false); UnityProperties.Set(tmp, "set_richText", true);
                UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field("Center").Get<int>(0));
                UnityProperties.Set(tmp, "set_fontSize", 24f);
                try { UnityProperties.Set(tmp, "set_color", new Color(1, 1, 1, 1)); } catch { }
                var cl = (string t) => new string(t.Where(c => !char.IsControl(c) || c == '\n').ToArray()).Replace('<', '(').Replace('>', ')');
                Unity.Call(tmp, "set_text", Il2Cpp.String("<size=130%><color=#9A0000><b>" + cl(title) + "</b></color></size>" + (body.Length > 0 ? "\n<size=82%><color=#1A1A22><b>" + cl(body) + "</b></color></size>" : "")));
                var rect = Unity.Call(tmp, "get_rectTransform");
                UnityProperties.Set(rect, "set_anchorMin", top); UnityProperties.Set(rect, "set_anchorMax", top); UnityProperties.Set(rect, "set_pivot", top);
                UnityProperties.Set(rect, "set_sizeDelta", new Vector2(width - 40f, 1000f));
                var measured = 90f; try { measured = Unity.Call<float>(tmp, "get_preferredHeight"); } catch { }
                var panelH = buttons ? 14f + measured + 6f + 44f + rowH + 14f : 14f + measured + 14f;
                var y0 = Math.Max(0f, canvasH - 70f - panelH);
                UnityProperties.Set(rect, "set_sizeDelta", new Vector2(width - 40f, measured + 4f));
                UnityProperties.Set(rect, "set_anchoredPosition", new Vector2(left + 20f, -(y0 + 14f)));
                using (var edge = OwnedGameObject.Create("Outline"))   // black outline: a slightly bigger black panel behind the yellow one
                {
                    var ei = edge.AddComponent("UnityEngine.UI.Image");
                    UnityProperties.Set(ei, "set_raycastTarget", false);
                    try { UnityProperties.Set(ei, "set_color", new Color(0.04f, 0.04f, 0.04f, 1f)); } catch { }
                    var er = Unity.Call(ei, "get_rectTransform");
                    UnityProperties.Set(er, "set_anchorMin", top); UnityProperties.Set(er, "set_anchorMax", top); UnityProperties.Set(er, "set_pivot", top);
                    UnityProperties.Set(er, "set_anchoredPosition", new Vector2(left - 5f, -(y0 - 5f))); UnityProperties.Set(er, "set_sizeDelta", new Vector2(width + 10f, panelH + 10f));
                    edge.AttachTo(croot.Transform);
                }
                using (var bg = OwnedGameObject.Create("Panel"))
                {
                    var img = bg.AddComponent("UnityEngine.UI.Image");
                    UnityProperties.Set(img, "set_raycastTarget", false);
                    try { UnityProperties.Set(img, "set_color", new Color(1f, 0.82f, 0.15f, 0.98f)); } catch { }
                    var r = Unity.Call(img, "get_rectTransform");
                    UnityProperties.Set(r, "set_anchorMin", top); UnityProperties.Set(r, "set_anchorMax", top); UnityProperties.Set(r, "set_pivot", top);
                    UnityProperties.Set(r, "set_anchoredPosition", new Vector2(left, -y0)); UnityProperties.Set(r, "set_sizeDelta", new Vector2(width, panelH));
                    bg.AttachTo(croot.Transform);
                }
                child.AttachTo(croot.Transform);
                if (buttons) { ConsentRow(font, left, width, y0 + panelH - rowH - 12f, dark: true); CloseRow(font, left, width, y0 + panelH - rowH - 12f - 46f); }
            }
            finally { cur = null; curTex = null; }
        }
        catch { cur = null; curTex = null; HideConsent(); }
    }

    // ---------------------------------------------------------------- download bar of the update: its own light panel (top right), the fill and the text are changed in place
    static OwnedGameObject? proot; static readonly List<nint> ptex = new();
    static nint pFill, pText; static float pBarW; static long pTotal; static int pSerial;
    static string PMb(double b) => (b / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";

    internal static void ProgressBegin(string title, long total) => Task.Run(() => MainThread.Run(() => BuildProgress(title, total)));
    internal static void ProgressSet(long got) => Task.Run(() => MainThread.Run(() =>
    {
        if (proot == null || pFill == 0) return;
        try
        {
            var f = pTotal > 0 ? Math.Clamp((float)got / pTotal, 0f, 1f) : 0f;
            UnityProperties.Set(pFill, "set_sizeDelta", new Vector2(Math.Max(1f, pBarW * f), 30f));
            Unity.Call(pText, "set_text", Il2Cpp.String(pTotal > 0 ? $"<b>{PMb(got)} / {PMb(pTotal)}   ({(int)(f * 100)}%)</b>" : $"<b>{PMb(got)}</b>"));
        }
        catch { }
    }));
    /// <summary>Closes the bar; with a text it first shows it for a moment (kept short: the update message follows).</summary>
    internal static void ProgressEnd(string? note) => Task.Run(() => MainThread.Run(() =>
    {
        pSerial++;
        try { proot?.Dispose(); } catch { }
        proot = null; pFill = 0; pText = 0;
        foreach (var t in ptex) { try { Unity.Class("UnityEngine.Object").Method("Destroy", 1).Invoke(0, t); } catch { } }
        ptex.Clear();
    }));

    static void BuildProgress(string title, long total)
    {
        try
        {
            var font = HankFonts.Get();
            if (font == 0) return;
            if (!sticky) Hide(); else { sticky = false; Hide(); }   // the "new version" message is replaced by the bar
            try { proot?.Dispose(); } catch { }
            pSerial++; pTotal = total;
            proot = OverlayCanvas.BuildRoot("HankModPack.Progress", 30600);
            const float width = 720f, panelH = 150f;
            float canvasW = 1920f; try { canvasW = ScreenLayout.CanvasSize().Width; } catch { }
            var left = Math.Max(20f, canvasW - width - 40f); const float y0 = 30f;
            var top = new Vector2(0f, 1f);
            void Box(string name, float x, float y, float w, float h, Color c, bool keep = false)
            {
                using var go = OwnedGameObject.Create(name);
                var img = go.AddComponent("UnityEngine.UI.Image");
                UnityProperties.Set(img, "set_raycastTarget", false);
                try { UnityProperties.Set(img, "set_color", c); } catch { }
                var r = Unity.Call(img, "get_rectTransform");
                UnityProperties.Set(r, "set_anchorMin", top); UnityProperties.Set(r, "set_anchorMax", top); UnityProperties.Set(r, "set_pivot", top);
                UnityProperties.Set(r, "set_anchoredPosition", new Vector2(x, -y)); UnityProperties.Set(r, "set_sizeDelta", new Vector2(w, h));
                go.AttachTo(proot!.Transform);
                if (keep) pFill = r;
            }
            Box("Panel", left, y0, width, panelH, new Color(0.08f, 0.09f, 0.12f, 0.95f));
            pBarW = width - 60f;
            Box("BarBack", left + 30f, y0 + 82f, pBarW, 30f, new Color(0.25f, 0.27f, 0.33f, 1f));
            Box("BarFill", left + 30f, y0 + 82f, 1f, 30f, new Color(0.36f, 0.89f, 0.55f, 1f), keep: true);
            Text(font, "<size=130%><color=#5BE38C><b>" + title + "</b></color></size>", left + 15f, y0 + 12f, width - 30f, 44f);
            pText = Text(font, total > 0 ? $"<b>0.0 MB / {PMb(total)}   (0%)</b>" : "<b>0.0 MB</b>", left + 15f, y0 + 50f, width - 30f, 30f, 22f);
        }
        catch { try { proot?.Dispose(); } catch { } proot = null; }
    }

    /// <summary>A centred text in the progress panel; returns the TextMeshPro so the text can be changed later.</summary>
    static nint Text(nint font, string rich, float x, float y, float w, float h, float size = 24f)
    {
        using var go = OwnedGameObject.Create("Words");
        var tmp = go.AddComponent("TMPro.TextMeshProUGUI");
        Unity.Call(tmp, "set_font", font);
        UnityProperties.Set(tmp, "set_raycastTarget", false);
        UnityProperties.Set(tmp, "set_richText", true);
        UnityProperties.Set(tmp, "set_alignment", Unity.Class("TMPro.TextAlignmentOptions").Field("Center").Get<int>(0));
        UnityProperties.Set(tmp, "set_fontSize", size);
        try { UnityProperties.Set(tmp, "set_color", new Color(1, 1, 1, 1)); UnityProperties.Set(tmp, "set_outlineWidth", 0.2f); UnityProperties.Set(tmp, "set_outlineColor", new Color32(10, 10, 24, 255)); } catch { }
        Unity.Call(tmp, "set_text", Il2Cpp.String(rich));
        Place(Unity.Call(tmp, "get_rectTransform"), x, y, w, h);
        go.AttachTo(proot!.Transform);
        return tmp;
    }
}
