using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HCalc.Core;

/// <summary>The colour theme of the app.</summary>
public enum ThemeChoice
{
    Dark,
    Light,
    System,
}

/// <summary>Which side the tape sits on.</summary>
public enum TapeSide
{
    Left,
    Right,
}

/// <summary>The window position and size, in physical pixels.</summary>
public sealed record WindowPlacement(int X, int Y, int Width, int Height)
{
    /// <summary>
    /// False for what Windows reports for a minimized window (-32000, -32000 and a
    /// title-bar-sized rect) and for anything too small to be a real HCalc window.
    /// Negative positions are fine: a monitor left of or above the primary one has them.
    /// </summary>
    [JsonIgnore]
    public bool IsUsable => X > -32000 && Y > -32000 && Width >= 100 && Height >= 100;
}

/// <summary>A value that is repaired when it is read back from disk.</summary>
public interface INormalizable<out T>
{
    /// <summary>Returns this value with every out-of-range field clamped.</summary>
    T Normalized();
}

/// <summary>The settings of the app, stored as JSON next to the session state.</summary>
public sealed record AppSettings : INormalizable<AppSettings>
{
    /// <summary>The theme. Dark unless the user says otherwise.</summary>
    public ThemeChoice Theme { get; init; } = ThemeChoice.Dark;

    /// <summary>The accent colour as "#RRGGBB"; null means the Windows accent.</summary>
    public string? AccentHex { get; init; }

    /// <summary>
    /// The calculator size: scales the window, keypad, display and expression line, clamped
    /// to 80–200. The name predates the separate tape text size and is kept so older files
    /// keep their value.
    /// </summary>
    public int ZoomPercent { get; init; } = 100;

    /// <summary>The size of the tape's text, clamped to 80–200. Ctrl +, Ctrl − and Ctrl 0 change it.</summary>
    public int TapeTextPercent { get; init; } = 100;

    /// <summary>Which side the tape sits on.</summary>
    public TapeSide TapeSide { get; init; } = TapeSide.Left;

    /// <summary>Whether the tape is shown.</summary>
    public bool TapeVisible { get; init; } = true;

    /// <summary>What a tape too narrow for all three columns keeps beside the entry.</summary>
    public NarrowTapeShows NarrowTapeShows { get; init; } = NarrowTapeShows.Names;

    /// <summary>How numbers are shown.</summary>
    public NumberDisplay Numbers { get; init; } = new();

    /// <summary>Whether the tape's ".00" button is on: amounts shown with the same decimals.</summary>
    public bool UniformAmounts { get; init; } = false;

    /// <summary>Whether uniform amounts also pad their whole digits with zeros (045.00).</summary>
    public bool UniformLeadingZeros { get; init; } = true;

    /// <summary>The folder the tapes live in; null means the user has not chosen one yet.</summary>
    public string? TapesFolder { get; init; }

    /// <summary>Whether the window is see-through.</summary>
    public bool SeeThrough { get; init; } = true;

    /// <summary>The see-through strength, clamped to 30–90.</summary>
    public int SeeThroughPercent { get; init; } = 70;

    /// <summary>Whether closing the window hides the app to the tray.</summary>
    public bool CloseToTray { get; init; } = false;

    /// <summary>Whether the app starts with Windows. A cache only: the registry is the truth.</summary>
    public bool StartWithWindows { get; init; } = false;

    /// <summary>Whether HCalc asks GitHub once a day for a newer version (§14). On unless turned off.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>Whether the window is always on top.</summary>
    public bool Pinned { get; init; } = false;

    /// <summary>The last window position, or null when the window has never been placed.</summary>
    public WindowPlacement? Placement { get; init; }

    /// <summary>The window width with the tape shown, or null when it has never been expanded.</summary>
    public int? ExpandedWidth { get; init; }

    /// <summary>Clamps the two sizes and the see-through strength, and drops a placement that is no real window.</summary>
    public AppSettings Normalized() => this with
    {
        ZoomPercent = Math.Clamp(ZoomPercent, 80, 200),
        TapeTextPercent = Math.Clamp(TapeTextPercent, 80, 200),
        SeeThroughPercent = Math.Clamp(SeeThroughPercent, 30, 90),
        Placement = Placement is { IsUsable: false } ? null : Placement,
    };
}

/// <summary>
/// The state of the app at the last exit: the open tape, the half typed entry and the recent tapes.
/// OpenTapePath is null when the open tape was never saved (for example only a draft entry);
/// the draft is restored either way.
/// </summary>
public sealed record SessionState(
    string? OpenTapePath,
    Op? Pending,
    string Entry,
    string EntryLabel,
    bool EntryIsPercent,
    bool EndedWithClear,
    ImmutableList<string> RecentTapes);

/// <summary>Reads and writes JSON files. Writes are atomic and never leave a half written file behind.</summary>
public static class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Reads a JSON file. A missing or corrupt file gives the fallback instead of an error.
    /// </summary>
    public static T Load<T>(string path, Func<T> fallback)
    {
        try
        {
            if (!File.Exists(path))
                return fallback();

            var value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            if (value is null)
                return fallback();

            return value is INormalizable<T> normalizable ? normalizable.Normalized() : value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return fallback();
        }
    }

    /// <summary>
    /// Writes a JSON file. The content goes to a temporary file first and is then moved over
    /// the target, so a crash mid-write cannot damage the previous file.
    /// </summary>
    public static void Save<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, overwrite: true);
    }
}

/// <summary>The list of recently opened tapes.</summary>
public static class RecentList
{
    /// <summary>
    /// Puts a tape at the front of the list, removes any earlier copy of it and caps the list.
    /// </summary>
    public static ImmutableList<string> Touch(ImmutableList<string> list, string path, int max = 10)
    {
        var result = list.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        result = result.Insert(0, path);

        if (max > 0 && result.Count > max)
            result = result.RemoveRange(max, result.Count - max);

        return result;
    }
}
