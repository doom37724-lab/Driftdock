namespace Driftdock.Sys;

/// <summary>A colour as red, green, blue (0-255).</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
    /// <summary>Reads "#F05C62" or "F05C62"; anything else is null.</summary>
    public static Rgb? Read(string? t)
    {
        t = t?.Trim().TrimStart('#');
        return t is { Length: 6 } && int.TryParse(t, System.Globalization.NumberStyles.AllowHexSpecifier, null, out var v) ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v) : null;
    }
}

/// <summary>
/// The app's colours, as a gradient from left to right: bright accents for marks and sliders, dark tints for the glass,
/// and how strongly the tint covers what is behind it.
/// </summary>
public readonly record struct Scheme(Rgb Accent, Rgb Accent2, Rgb Tint, Rgb Tint2, byte Cover)
{
    /// <summary>Used until the wallpaper has been read, or when it has no colour at all.</summary>
    public static readonly Scheme Neutral = new(new(200, 208, 222), new(200, 208, 222), new(15, 17, 22), new(15, 17, 22), 170);
}

/// <summary>Picks the strongest colour out of a picture, the way Windows picks an accent from the wallpaper.</summary>
public static class Palette
{
    const int Bins = 24;

    /// <summary>Two colours that belong to the picture: its strongest, and its next strongest when there really is one.</summary>
    /// <param name="bgra">4 bytes per dot: blue, green, red, (ignored)</param>
    public static Scheme From(ReadOnlySpan<byte> bgra)
    {
        Span<double> weight = stackalloc double[Bins], x = stackalloc double[Bins], y = stackalloc double[Bins];
        weight.Clear(); x.Clear(); y.Clear();
        int n = bgra.Length / 4; double total = 0, light = 0;
        for (int i = 0; i < n; i++)
        {
            var (h, s, v) = Hsv(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
            light += Luminance(new(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]));
            if (v < .12 || s < .18) continue;           // nearly black or nearly grey says nothing about colour
            double w = s * s * v; int b = (int)(h / 360 * Bins) % Bins;
            weight[b] += w; total += w; x[b] += w * Math.Cos(h * Math.PI / 180); y[b] += w * Math.Sin(h * Math.PI / 180);
        }
        if (n == 0) return Scheme.Neutral;
        if (total / n < .004) return Quiet(bgra, light / n);
        // a colour on the line between two bins still counts as one
        int best = 0; double top = -1;
        for (int b = 0; b < Bins; b++) { var w = weight[b] + .5 * (weight[(b + 1) % Bins] + weight[(b + Bins - 1) % Bins]); if (w > top) { top = w; best = b; } }
        int next = -1; double second = 0;
        for (int b = 0; b < Bins; b++) { int apart = Math.Min((b - best + Bins) % Bins, (best - b + Bins) % Bins); if (apart >= 3 && weight[b] > second) { second = weight[b]; next = b; } }
        double Hue(Span<double> xs, Span<double> ys, int b) => (Math.Atan2(ys[b], xs[b]) * 180 / Math.PI + 360) % 360;
        double h1 = Hue(x, y, best), h2 = next >= 0 && second > weight[best] * .15 ? Hue(x, y, next) : (h1 + 14) % 360;
        // a strong picture gets stronger glass; a bright one gets more cover, so white text stays readable
        double s1 = Math.Clamp(.38 + total / n * 1.2, .38, .70), l = light / n; byte cover = (byte)Math.Clamp(148 + l * 130, 148, 200);
        return new(ReadableAccent(h1, .88), ReadableAccent(h2, .88), Hsl(h1, s1, .095), Hsl(h2, s1, .095), cover);
    }

    /// <summary>A nearly grey picture still has a mood: a moonlit one is cool, an old photo is warm. Small bright spots, like desktop icons, don't count.</summary>
    static Scheme Quiet(ReadOnlySpan<byte> bgra, double light)
    {
        double r = 0, g = 0, b = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4) if (Hsv(bgra[i + 2], bgra[i + 1], bgra[i]).s <= .5) { r += bgra[i + 2]; g += bgra[i + 1]; b += bgra[i]; }
        double top = Math.Max(r, Math.Max(g, b)); if (top <= 0) return Scheme.Neutral;
        var (h, s, _) = Hsv((byte)(r / top * 255), (byte)(g / top * 255), (byte)(b / top * 255));
        if (s < .025) return Scheme.Neutral;
        double accent = Math.Clamp(s * 4, .16, .5), tint = Math.Clamp(s * 2.5, .12, .35);
        return new(Hsl(h, accent, .80), Hsl((h + 14) % 360, accent * .6, .88), Hsl(h, tint, .085), Hsl((h + 14) % 360, tint, .085), (byte)Math.Clamp(148 + light * 130, 148, 200));
    }

    public static Scheme FromColor(Rgb c) => FromPair(c, c) with { Cover = 170 };

    /// <summary>The owner's own gradient. Their colours, only made dark enough for the glass that white text stays readable.</summary>
    public static Scheme FromPair(Rgb a, Rgb b)
    {
        return new(Bright(a), Bright(b), Dark(a), Dark(b), 205);
        static Rgb Bright(Rgb c) { var (h, s, _) = Hsv(c.R, c.G, c.B); return s < .12 ? Scheme.Neutral.Accent : ReadableAccent(h, Math.Clamp(s, .35, .9)); }
        static Rgb Dark(Rgb c)
        {
            var d = c; for (double k = 1; Luminance(d) > .075; k -= .03) d = new((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
            return d;
        }
    }

    public static Rgb Pure(double hue, double strength) => Hsl(hue % 360, Math.Clamp(strength, 0, 1), .5);
    public static (double hue, double strength) HueOf(Rgb c) { var (h, s, _) = Hsv(c.R, c.G, c.B); return (h, s); }
    public static Rgb Mix(Rgb a, Rgb b, double t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>Some hues (blue, red) look much darker than others, so lighten until it reads well on dark glass.</summary>
    static Rgb ReadableAccent(double h, double s)
    {
        for (double l = .60; ; l += .02) { var c = Hsl(h, s, l); if (l > .84 || Luminance(c) >= .30) return c; }
    }

    public static double Luminance(Rgb c)
    {
        static double F(byte b) { var v = b / 255.0; return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
        return .2126 * F(c.R) + .7152 * F(c.G) + .0722 * F(c.B);
    }

    static (double h, double s, double v) Hsv(byte r, byte g, byte b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        if (max == 0 || d == 0) return (0, 0, max / 255);
        double h = max == r ? (g - b) / d % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((h * 60 + 360) % 360, d / max, max / 255);
    }

    static Rgb Hsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = h switch { < 60 => (c, x, 0d), < 120 => (x, c, 0d), < 180 => (0d, c, x), < 240 => (0d, x, c), < 300 => (x, 0d, c), _ => (c, 0d, x) };
        byte T(double v) => (byte)Math.Round(Math.Clamp(v + m, 0, 1) * 255);
        return new(T(r), T(g), T(b));
    }
}
