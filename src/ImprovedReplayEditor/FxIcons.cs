namespace TimelineFx;

/// <summary>The little pictures of the FX timeline, drawn in code (distance fields, 64x64): one per effect tab or sub tab.</summary>
internal static class FxIcons
{
    delegate float Sd(float x, float y);
    // colour slots: 0 = the icon's own colour, 1 = white, 2 = dark, 3 = amber
    sealed record Shape(Sd F, int Slot);

    static float Seg(float x, float y, float ax, float ay, float bx, float by)
    {
        float px = x - ax, py = y - ay, dx = bx - ax, dy = by - ay;
        var t = Math.Clamp((px * dx + py * dy) / Math.Max(dx * dx + dy * dy, 1e-6f), 0f, 1f);
        var qx = px - dx * t; var qy = py - dy * t;
        return MathF.Sqrt(qx * qx + qy * qy);
    }
    static Sd Line(float ax, float ay, float bx, float by, float hw, int _ = 0) => (x, y) => Seg(x, y, ax, ay, bx, by) - hw;
    static Sd Disc(float cx, float cy, float r) => (x, y) => MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;
    static Sd Ring(float cx, float cy, float r, float hw) => (x, y) => MathF.Abs(MathF.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r) - hw;
    static Sd Box(float cx, float cy, float hx, float hy, float r) => (x, y) =>
    {
        var qx = MathF.Abs(x - cx) - hx + r; var qy = MathF.Abs(y - cy) - hy + r;
        return MathF.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - r;
    };
    static Sd Union(params Sd[] s) => (x, y) => { var d = float.MaxValue; foreach (var f in s) d = Math.Min(d, f(x, y)); return d; };
    static Sd Grow(Sd s, float g) => (x, y) => s(x, y) - g;
    static Sd Minus(Sd a, Sd b) => (x, y) => Math.Max(a(x, y), -b(x, y));
    static Sd Both(Sd a, Sd b) => (x, y) => Math.Max(a(x, y), b(x, y));
    static Sd Arc(float cx, float cy, float r, float a0, float a1, float hw)
    {
        var parts = new List<Sd>();
        const int n = 10;
        for (var i = 0; i < n; i++)
        {
            var t0 = a0 + (a1 - a0) * i / n; var t1 = a0 + (a1 - a0) * (i + 1) / n;
            parts.Add(Line(cx + r * MathF.Cos(t0), cy + r * MathF.Sin(t0), cx + r * MathF.Cos(t1), cy + r * MathF.Sin(t1), hw));
        }
        return Union(parts.ToArray());
    }

    static Sd Cloud(float ox, float oy, float k) => Union(Disc(ox + 6 * k, oy + 4 * k, 4f * k), Disc(ox + 11 * k, oy + 1 * k, 5f * k), Disc(ox + 15.5f * k, oy + 4.5f * k, 3.6f * k), Line(ox + 6 * k, oy + 7 * k, ox + 15.5f * k, oy + 7 * k, 2.2f * k));

    static List<Shape> Build(string kind)
    {
        var s = new List<Shape>();
        switch (kind)
        {
            case "sun":
                s.Add(new(Disc(12, 12, 4.6f), 0));
                for (var i = 0; i < 8; i++) { var a = i * MathF.PI / 4; s.Add(new(Line(12 + 7f * MathF.Cos(a), 12 + 7f * MathF.Sin(a), 12 + 10.3f * MathF.Cos(a), 12 + 10.3f * MathF.Sin(a), 1.1f), 0)); }
                break;
            case "moon":
                s.Add(new(Minus(Disc(12, 12, 9f), Disc(16.5f, 9f, 7.6f)), 0));
                break;
            case "cloud":
                s.Add(new(Cloud(3, 6, 1f), 0));
                break;
            case "weather":
                s.Add(new(Disc(8.5f, 8.5f, 3.6f), 3));
                for (var i = 0; i < 8; i++) { var a = i * MathF.PI / 4; s.Add(new(Line(8.5f + 5.4f * MathF.Cos(a), 8.5f + 5.4f * MathF.Sin(a), 8.5f + 7.4f * MathF.Cos(a), 8.5f + 7.4f * MathF.Sin(a), 0.9f), 3)); }
                s.Add(new(Grow(Cloud(6.5f, 10.5f, 0.95f), 1.1f), 2));
                s.Add(new(Cloud(6.5f, 10.5f, 0.95f), 1));
                break;
            case "snow":
                for (var i = 0; i < 3; i++) { var a = i * MathF.PI / 3 + MathF.PI / 2; s.Add(new(Line(12 + 9.5f * MathF.Cos(a), 12 + 9.5f * MathF.Sin(a), 12 - 9.5f * MathF.Cos(a), 12 - 9.5f * MathF.Sin(a), 1.0f), 0)); }
                s.Add(new(Disc(12, 12, 2f), 0));
                break;
            case "fog":
                s.Add(new(Union(Line(3, 6.5f, 15, 6.5f, 1.2f), Line(7, 11f, 21, 11f, 1.2f), Line(3, 15.5f, 17, 15.5f, 1.2f), Line(8, 20f, 20, 20f, 1.2f)), 0));
                break;
            case "powder":
                s.Add(new(Union(Disc(6, 7, 1.8f), Disc(13, 5, 1.8f), Disc(19, 9, 1.8f), Disc(9, 13, 1.8f), Disc(16, 15, 1.8f), Disc(5, 19, 1.8f), Disc(12, 20, 1.8f), Disc(20, 20, 1.5f)), 0));
                break;
            case "clock":
                s.Add(new(Ring(12, 12, 9f, 1.2f), 0)); s.Add(new(Line(12, 12, 12, 6.5f, 1.1f), 0)); s.Add(new(Line(12, 12, 16, 14f, 1.1f), 0));
                break;
            case "ripple":
                s.Add(new(Disc(12, 12, 2.4f), 0));
                s.Add(new(Union(Arc(12, 12, 5.8f, -0.8f, 0.8f, 1.0f), Arc(12, 12, 5.8f, MathF.PI - 0.8f, MathF.PI + 0.8f, 1.0f), Arc(12, 12, 9.6f, -0.75f, 0.75f, 1.0f), Arc(12, 12, 9.6f, MathF.PI - 0.75f, MathF.PI + 0.75f, 1.0f)), 0));
                break;
            case "camera":
                s.Add(new(Union(Box(12, 13.5f, 10, 6.5f, 2.2f), Box(12, 6.5f, 4, 1.6f, 0.8f)), 0));
                s.Add(new(Disc(12, 13.5f, 4.4f), 2)); s.Add(new(Disc(12, 13.5f, 2.6f), 1));
                break;
            case "eye":
                var lens = Both(Disc(12, 19.5f, 12.5f), Disc(12, 4.5f, 12.5f));
                s.Add(new(Grow(lens, 1.0f), 2)); s.Add(new(lens, 1)); s.Add(new(Disc(12, 12, 4.4f), 0)); s.Add(new(Disc(12, 12, 1.9f), 2));
                break;
            case "drone":
                s.Add(new(Union(Line(5, 5, 19, 19, 1.0f), Line(19, 5, 5, 19, 1.0f)), 0));
                foreach (var (cx, cy) in new[] { (5f, 5f), (19f, 5f), (5f, 19f), (19f, 19f) }) { s.Add(new(Disc(cx, cy, 3.5f), 2)); s.Add(new(Ring(cx, cy, 2.7f, 0.9f), 0)); }
                s.Add(new(Box(12, 12, 3.6f, 3.6f, 1.4f), 0)); s.Add(new(Disc(12, 12, 1.3f), 2));
                break;
            case "bulb":
                s.Add(new(Disc(12, 9.2f, 6.2f), 0));
                s.Add(new(Union(Box(12, 17.2f, 3.2f, 1.1f, 0.8f), Box(12, 19.9f, 2.2f, 0.9f, 0.8f)), 2));
                s.Add(new(Line(10.2f, 7.4f, 9.2f, 9.4f, 0.8f), 1));
                break;
            case "pad":
                s.Add(new(Union(Box(12, 10.5f, 10, 5f, 3.6f), Disc(6.3f, 15.5f, 4f), Disc(17.7f, 15.5f, 4f)), 0));
                s.Add(new(Union(Line(6.5f, 8.2f, 6.5f, 12.8f, 0.95f), Line(4.2f, 10.5f, 8.8f, 10.5f, 0.95f)), 2));
                s.Add(new(Union(Disc(16.6f, 8.4f, 1.0f), Disc(18.6f, 10.5f, 1.0f), Disc(16.6f, 12.6f, 1.0f), Disc(14.6f, 10.5f, 1.0f)), 2));
                break;
            default:   // "dot": a coloured circle
                s.Add(new(Disc(12, 12, 9f), 2)); s.Add(new(Disc(12, 12, 7.6f), 0));
                break;
        }
        return s;
    }

    /// <summary>RGBA bytes (bottom row first, as Unity wants them) of the icon in the given colour.</summary>
    public static byte[] Raster(string kind, float r, float g, float b, int n = 64)
    {
        var shapes = Build(kind);
        var rgba = new byte[n * n * 4];
        var scale = n / 24f;
        for (var py = 0; py < n; py++)
            for (var px = 0; px < n; px++)
            {
                float x = (px + 0.5f) / scale, y = (py + 0.5f) / scale;
                float or = 0, og = 0, ob = 0, oa = 0;
                foreach (var sh in shapes)
                {
                    var cov = Math.Clamp(0.5f - sh.F(x, y) * scale, 0f, 1f);
                    if (cov <= 0) continue;
                    float cr, cg, cb;
                    switch (sh.Slot) { case 1: cr = cg = cb = 0.97f; break; case 2: cr = cg = cb = 0.09f; break; case 3: cr = 1f; cg = 0.78f; cb = 0.2f; break; default: cr = r; cg = g; cb = b; break; }
                    var na = cov + oa * (1 - cov);
                    or = (cr * cov + or * oa * (1 - cov)) / Math.Max(na, 1e-5f); og = (cg * cov + og * oa * (1 - cov)) / Math.Max(na, 1e-5f); ob = (cb * cov + ob * oa * (1 - cov)) / Math.Max(na, 1e-5f);
                    oa = na;
                }
                var di = ((n - 1 - py) * n + px) * 4;   // the drawing is top-down, Unity's rows start at the bottom
                rgba[di] = (byte)(Math.Clamp(or, 0, 1) * 255 + 0.5f); rgba[di + 1] = (byte)(Math.Clamp(og, 0, 1) * 255 + 0.5f); rgba[di + 2] = (byte)(Math.Clamp(ob, 0, 1) * 255 + 0.5f); rgba[di + 3] = (byte)(Math.Clamp(oa, 0, 1) * 255 + 0.5f);
            }
        return rgba;
    }
}
