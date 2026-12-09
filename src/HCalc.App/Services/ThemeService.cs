using HCalc.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace HCalc.App.Services;

/// <summary>
/// The colours and the sizes of the app (§6). They live in the application resources, so every
/// view reaches them with <c>{ThemeResource Hc...}</c>. The background is solid: Mica and
/// Acrylic tint towards gray with the wallpaper, which breaks the contrast rule and the
/// see-through mode.
/// </summary>
public sealed class ThemeService
{
    /// <summary>The Windows 11 accent blue, used when the system accent cannot be read.</summary>
    private const string DefaultAccentHex = "#4CC2FF";

    private static readonly Rgb DarkBackground = Rgb.Parse("#0D0D0D");
    private static readonly Rgb DarkText = Rgb.Parse("#FFFFFF");
    private static readonly Rgb DarkSecondaryText = Rgb.Parse("#D0D0D0");
    private static readonly Rgb DarkKey = Rgb.Parse("#202020");
    private static readonly Rgb DarkKeyHover = Rgb.Parse("#2A2A2A");
    private static readonly Rgb DarkKeyPressed = Rgb.Parse("#181818");
    private static readonly Rgb DarkBorder = Rgb.Parse("#4A4A4A");
    private static readonly Rgb DarkError = Rgb.Parse("#FF7A7A");

    private static readonly Rgb LightBackground = Rgb.Parse("#FFFFFF");
    private static readonly Rgb LightText = Rgb.Parse("#000000");
    private static readonly Rgb LightSecondaryText = Rgb.Parse("#222222");
    private static readonly Rgb LightKey = Rgb.Parse("#F2F2F2");
    private static readonly Rgb LightKeyHover = Rgb.Parse("#E8E8E8");
    private static readonly Rgb LightKeyPressed = Rgb.Parse("#DCDCDC");
    private static readonly Rgb LightBorder = Rgb.Parse("#000000");
    private static readonly Rgb LightError = Rgb.Parse("#B00020");

    private readonly ResourceDictionary _resources;

    /// <summary>Uses the resources of the running application.</summary>
    public ThemeService()
        : this(Application.Current?.Resources ?? new ResourceDictionary())
    {
    }

    /// <summary>Uses the given resource dictionary.</summary>
    public ThemeService(ResourceDictionary resources) => _resources = resources;

    /// <summary>
    /// Puts the colours of the theme into the resources. Text that carries information
    /// reaches WCAG AAA (at least 7:1) against its background in both themes.
    /// </summary>
    public void Apply(AppSettings settings)
    {
        var dark = IsDark(settings.Theme);

        var background = dark ? DarkBackground : LightBackground;
        var text = dark ? DarkText : LightText;
        var secondaryText = dark ? DarkSecondaryText : LightSecondaryText;
        var key = dark ? DarkKey : LightKey;
        var keyHover = dark ? DarkKeyHover : LightKeyHover;
        var keyPressed = dark ? DarkKeyPressed : LightKeyPressed;
        var border = dark ? DarkBorder : LightBorder;
        var error = dark ? DarkError : LightError;

        var accent = ResolveAccent(settings.AccentHex);

        // The operator colour sits on the keys and on the tape, so it has to be readable on
        // the key background and on its hover and pressed steps as well. Each step only
        // moves the colour further away from the background, so the ratio never drops.
        var accentText = Contrast.EnsureText(accent, key);
        accentText = Contrast.EnsureText(accentText, keyHover);
        accentText = Contrast.EnsureText(accentText, keyPressed);

        // The "=" key is filled with the accent; the fill is moved away from its own text
        // colour on hover and pressed, so the text stays readable.
        var (equalsFill, equalsText) = Contrast.FilledKey(accent);

        Set("HcBackground", background);
        Set("HcText", text);
        Set("HcSecondaryText", secondaryText);
        Set("HcKey", key);
        Set("HcKeyHover", keyHover);
        Set("HcKeyPressed", keyPressed);
        Set("HcBorder", border);
        Set("HcError", error);
        Set("HcAccentText", accentText);
        Set("HcEqualsFill", equalsFill);
        Set("HcEqualsText", equalsText);
        Set("HcEqualsFillHover", StepAway(equalsFill, equalsText, 14));
        Set("HcEqualsFillPressed", StepAway(equalsFill, equalsText, 28));

        SetZoom(settings.ZoomPercent);
        SetTapeTextSize(settings.TapeTextPercent);
    }

    /// <summary>The calculator size the keypad sizes are scaled with, as a factor (100 % = 1).</summary>
    public double ZoomFactor { get; private set; } = 1.0;

    /// <summary>
    /// Scales the calculator's font and size resources (§6): the keypad, display and
    /// expression line, 80–200 % in steps of 10. The layout is not put into a Viewbox;
    /// every size that has to grow is a resource, and the window is resized to go with it.
    /// The tape has a size of its own (<see cref="SetTapeTextSize"/>).
    /// </summary>
    public void SetZoom(int percent)
    {
        ZoomFactor = Math.Clamp(percent, 80, 200) / 100.0;

        Size("HcKeypadWidth", 300, ZoomFactor);
        Size("HcDisplayFontSize", 38, ZoomFactor);
        Size("HcExpressionFontSize", 14, ZoomFactor);
        Size("HcKeyFontSize", 18, ZoomFactor);
        Size("HcOperatorKeyFontSize", 24, ZoomFactor);
    }

    /// <summary>
    /// Scales the tape's text and the rows and columns that hold it, 80–200 %. Independent
    /// of the calculator size: the window keeps its size.
    /// </summary>
    public void SetTapeTextSize(int percent)
    {
        var factor = Math.Clamp(percent, 80, 200) / 100.0;

        Size("HcTapeTitleFontSize", 14, factor);
        Size("HcTapeHeaderFontSize", 13, factor);
        Size("HcTapeLineFontSize", 13, factor);
        Size("HcTapeSmallFontSize", 12, factor);
        Size("HcTapeLineHeight", 22, factor);
        Size("HcTapeHeaderButtonWidth", 30, factor);
        Size("HcTapeHeaderButtonHeight", 26, factor);
        Size("HcTapeOpWidth", 22, factor);
        Size("HcTapeValueWidth", 92, factor);
        Size("HcTapeTotalWidth", 92, factor);
    }

    /// <summary>The element theme that belongs to a theme choice: what the roots are set to.</summary>
    public static ElementTheme ElementThemeFor(ThemeChoice theme) => theme switch
    {
        ThemeChoice.Dark => ElementTheme.Dark,
        ThemeChoice.Light => ElementTheme.Light,
        _ => ElementTheme.Default,
    };

    /// <summary>Puts a scaled size into the resources (the base value is in effective pixels at 100 %).</summary>
    private void Size(string key, double baseValue, double factor) => _resources[key] = baseValue * factor;

    private void Set(string key, Rgb color)
        => _resources[key] = new SolidColorBrush(
            Windows.UI.Color.FromArgb(255, color.R, color.G, color.B));

    /// <summary>True when the dark theme is used.</summary>
    private static bool IsDark(ThemeChoice theme) => theme switch
    {
        ThemeChoice.Dark => true,
        ThemeChoice.Light => false,
        _ => SystemIsDark(),
    };

    /// <summary>True when Windows itself is in the dark theme.</summary>
    private static bool SystemIsDark()
    {
        try
        {
            var settings = new Windows.UI.ViewManagement.UISettings();
            var background = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Background);

            // the system background is white in the light theme and black in the dark one
            return (background.R + background.G + background.B) < 384;
        }
        catch (Exception)
        {
            return true;
        }
    }

    /// <summary>The accent of the user, or the accent of Windows.</summary>
    private static Rgb ResolveAccent(string? accentHex)
    {
        if (!string.IsNullOrWhiteSpace(accentHex))
        {
            try
            {
                return Rgb.Parse(accentHex);
            }
            catch (FormatException)
            {
                // a broken hex falls back to the accent of Windows
            }
        }

        return WindowsAccent();
    }

    /// <summary>The accent colour of Windows.</summary>
    private static Rgb WindowsAccent()
    {
        try
        {
            var settings = new Windows.UI.ViewManagement.UISettings();
            var color = settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
            return new Rgb(color.R, color.G, color.B);
        }
        catch (Exception)
        {
            return Rgb.Parse(DefaultAccentHex);
        }
    }

    /// <summary>
    /// Moves a colour away from another one: a dark fill gets darker, a light fill gets
    /// lighter. The contrast between the two grows.
    /// </summary>
    private static Rgb StepAway(Rgb color, Rgb awayFrom, int amount)
    {
        var darker = (color.R + color.G + color.B) < (awayFrom.R + awayFrom.G + awayFrom.B);
        var delta = darker ? -amount : amount;

        return new Rgb(
            (byte)Math.Clamp(color.R + delta, 0, 255),
            (byte)Math.Clamp(color.G + delta, 0, 255),
            (byte)Math.Clamp(color.B + delta, 0, 255));
    }
}
