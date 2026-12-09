using System.Globalization;

namespace HCalc.Core;

/// <summary>A colour as red, green and blue bytes.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Reads a colour from "#RRGGBB", "RRGGBB" or "#RGB".</summary>
    public static Rgb Parse(string hex)
    {
        var text = hex.Trim();
        if (text.StartsWith('#'))
            text = text[1..];

        if (text.Length == 3)
            text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);

        if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"'{hex}' is not a hex colour.");

        return new Rgb((byte)((value >> 16) & 0xFF), (byte)((value >> 8) & 0xFF), (byte)(value & 0xFF));
    }

    /// <summary>Writes the colour as "#RRGGBB".</summary>
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}

/// <summary>
/// Contrast maths (WCAG 2.x). The app uses it to keep the tape and the keys readable
/// whatever accent colour the user picks.
/// </summary>
public static class Contrast
{
    private const int Steps = 200;

    /// <summary>The relative luminance of a colour, from 0 (black) to 1 (white).</summary>
    public static double Luminance(Rgb color)
    {
        double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    /// <summary>The contrast ratio between two colours, from 1 to 21.</summary>
    public static double Ratio(Rgb a, Rgb b)
    {
        var first = Luminance(a);
        var second = Luminance(b);
        var lighter = Math.Max(first, second);
        var darker = Math.Min(first, second);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>
    /// Keeps a text colour readable on a background: the lightness is moved towards white or
    /// black, whichever helps, until the ratio reaches the minimum. A colour that is already
    /// readable is returned unchanged.
    /// </summary>
    public static Rgb EnsureText(Rgb color, Rgb background, double min = 7.0)
    {
        if (Ratio(color, background) >= min)
            return color;

        var (hue, saturation, lightness) = ToHsl(color);

        // On a dark background the text is lightened, on a light background it is darkened.
        var towards = Luminance(background) < 0.5 ? 1.0 : 0.0;
        var best = color;

        for (var step = 1; step <= Steps; step++)
        {
            var t = step / (double)Steps;
            var candidate = FromHsl(hue, saturation, lightness + (towards - lightness) * t);
            best = candidate;

            if (Ratio(candidate, background) >= min)
                return candidate;
        }

        return best;
    }

    /// <summary>Black or white, whichever is more readable on the fill.</summary>
    public static Rgb TextOn(Rgb fill)
    {
        var black = new Rgb(0, 0, 0);
        var white = new Rgb(255, 255, 255);
        return Ratio(fill, black) >= Ratio(fill, white) ? black : white;
    }

    /// <summary>
    /// The fill and the text colour of a key. A fill that is too close to mid grey cannot carry
    /// black or white text, so its lightness is moved away from mid grey, as little as possible,
    /// until the text reaches the minimum ratio.
    /// </summary>
    public static (Rgb Fill, Rgb Text) FilledKey(Rgb accent, double min = 7.0)
    {
        var text = TextOn(accent);
        if (Ratio(accent, text) >= min)
            return (accent, text);

        var (hue, saturation, lightness) = ToHsl(accent);
        Rgb? bestFill = null;
        Rgb? bestText = null;
        var bestDistance = double.MaxValue;

        foreach (var towards in new[] { 0.0, 1.0 })
        {
            for (var step = 1; step <= Steps; step++)
            {
                var t = step / (double)Steps;
                var candidateLightness = lightness + (towards - lightness) * t;
                var candidate = FromHsl(hue, saturation, candidateLightness);
                var candidateText = TextOn(candidate);

                if (Ratio(candidate, candidateText) < min)
                    continue;

                var distance = Math.Abs(candidateLightness - lightness);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestFill = candidate;
                    bestText = candidateText;
                }

                break;
            }
        }

        return bestFill is null ? (accent, text) : (bestFill.Value, bestText!.Value);
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(Rgb color)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var lightness = (max + min) / 2.0;

        if (max == min)
            return (0.0, 0.0, lightness);

        var delta = max - min;
        var saturation = lightness > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

        double hue;
        if (max == r)
            hue = (g - b) / delta + (g < b ? 6.0 : 0.0);
        else if (max == g)
            hue = (b - r) / delta + 2.0;
        else
            hue = (r - g) / delta + 4.0;

        return (hue / 6.0, saturation, lightness);
    }

    private static Rgb FromHsl(double hue, double saturation, double lightness)
    {
        if (saturation == 0)
        {
            var grey = ToByte(lightness);
            return new Rgb(grey, grey, grey);
        }

        var q = lightness < 0.5 ? lightness * (1.0 + saturation) : lightness + saturation - lightness * saturation;
        var p = 2.0 * lightness - q;

        var r = HueToChannel(p, q, hue + 1.0 / 3.0);
        var g = HueToChannel(p, q, hue);
        var b = HueToChannel(p, q, hue - 1.0 / 3.0);

        return new Rgb(ToByte(r), ToByte(g), ToByte(b));
    }

    private static double HueToChannel(double p, double q, double t)
    {
        if (t < 0.0) t += 1.0;
        if (t > 1.0) t -= 1.0;

        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
        if (t < 1.0 / 2.0) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
        return p;
    }

    private static byte ToByte(double channel) => (byte)Math.Clamp(Math.Round(channel * 255.0), 0, 255);
}
