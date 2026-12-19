namespace Driftdock.Sys;

/// <summary>A colour as red, green, blue (0-255).</summary>
public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>The app's colours: a bright accent for marks and sliders, and a dark tint for the glass.</summary>
public readonly record struct Scheme(Rgb Accent, Rgb Tint)
{
    /// <summary>Used until the wallpaper has been read, or when it has no colour at all.</summary>
    public static readonly Scheme Neutral = new(new(200, 208, 222), new(15, 17, 22));
}

/// <summary>Picks the strongest colour out of a picture, the way Windows picks an accent from the wallpaper.</summary>
public static class Palette
{
    const int Bins = 24;

    /// <param name="bgra">4 bytes per dot: blue, green, red, (ignored)</param>
    public static Scheme From(ReadOnlySpan<byte> bgra)
    {
        Span<double> weight = stackalloc double[Bins], x = stackalloc double[Bins], y = stackalloc double[Bins];
        weight.Clear(); x.Clear(); y.Clear();
        int n = bgra.Length / 4; double total = 0;
        for (int i = 0; i < n; i++)
        {
            var (h, s, v) = Hsv(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]);
            if (v < .12 || s < .18) continue;           // nearly black or nearly grey says nothing about colour
            double w = s * s * v; int b = (int)(h / 360 * Bins) % Bins;
            weight[b] += w; total += w; x[b] += w * Math.Cos(h * Math.PI / 180); y[b] += w * Math.Sin(h * Math.PI / 180);
        }
        if (n == 0 || total / n < .004) return Scheme.Neutral;
        // a colour on the line between two bins still counts as one
        int best = 0; double top = -1;
        for (int b = 0; b < Bins; b++) { var w = weight[b] + .5 * (weight[(b + 1) % Bins] + weight[(b + Bins - 1) % Bins]); if (w > top) { top = w; best = b; } }
        return FromHue((Math.Atan2(y[best], x[best]) * 180 / Math.PI + 360) % 360);
    }

    public static Scheme FromColor(Rgb c) { var (h, s, _) = Hsv(c.R, c.G, c.B); return s < .12 ? Scheme.Neutral : FromHue(h); }

    static Scheme FromHue(double h) => new(ReadableAccent(h), Hsl(h, .42, .075));

    /// <summary>Some hues (blue, red) look much darker than others, so lighten until it reads well on dark glass.</summary>
    static Rgb ReadableAccent(double h)
    {
        for (double l = .60; ; l += .02) { var c = Hsl(h, .88, l); if (l > .84 || Luminance(c) >= .30) return c; }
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
