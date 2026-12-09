using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HCalc.Core;

/// <summary>
/// Tape file names and titles (§8.2): the header title is the real name, an unnamed tape is
/// named after its creation time.
/// </summary>
public static class TapeNaming
{
    private const int MaxTitleLength = 100;

    private const string IllegalCharacters = "<>:\"/\\|?*";

    private static readonly Regex TimestampPattern = new(
        @"^\d{4}-\d{2}-\d{2} \d{6}( \(\d+\))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] ReservedNames = BuildReservedNames();

    /// <summary>The file name of an unnamed tape: "2026-12-07 143205.txt".</summary>
    public static string TimestampFileName(DateTime created)
        => created.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".txt";

    /// <summary>True when the name (without extension) is one HCalc generated.</summary>
    public static bool IsTimestampName(string fileNameWithoutExt)
        => TimestampPattern.IsMatch(fileNameWithoutExt);

    /// <summary>The file name for a tape: the title if it has one, otherwise the timestamp name.</summary>
    public static string FileNameFor(Tape tape)
    {
        var name = Sanitize(tape.Title ?? "");
        return name.Length == 0 ? TimestampFileName(tape.Created) : name + ".txt";
    }

    /// <summary>
    /// Turns a title into something that can be used as a file name: illegal characters
    /// become underscores, trailing dots and spaces are dropped and reserved device names
    /// get an underscore. Empty when nothing usable is left.
    /// </summary>
    public static string Sanitize(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "";
        }

        var sb = new StringBuilder(title.Length);
        foreach (var c in title)
        {
            sb.Append(IsIllegal(c) ? '_' : c);
        }

        var text = sb.ToString().TrimEnd(' ', '.').TrimStart(' ');

        if (text.Length > MaxTitleLength)
        {
            text = text[..MaxTitleLength];
        }

        if (text.Length == 0)
        {
            return "";
        }

        var dot = text.IndexOf('.');
        var head = dot < 0 ? text : text[..dot];
        if (IsReservedName(head))
        {
            text = text.Insert(head.Length, "_");
        }

        return text;
    }

    /// <summary>Adds a counter to a file name until it is free: "x.txt", "x (2).txt", "x (3).txt".</summary>
    public static string MakeUnique(string fileName, Func<string, bool> exists)
    {
        if (!exists(fileName))
        {
            return fileName;
        }

        var dot = fileName.LastIndexOf('.');
        var stem = dot < 0 ? fileName : fileName[..dot];
        var extension = dot < 0 ? "" : fileName[dot..];

        for (var counter = 2; ; counter++)
        {
            var candidate = $"{stem} ({counter}){extension}";
            if (!exists(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// The title of a tape that was loaded from disk: the header title if there is one, else
    /// the file name when it is not one HCalc generated, else nothing.
    /// </summary>
    public static string? ResolveTitle(Tape tape, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(tape.Title))
        {
            return tape.Title;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);
        if (name.Length == 0 || IsTimestampName(name))
        {
            return null;
        }

        return name;
    }

    /// <summary>What the tape is called in the interface: its title, or its creation time.</summary>
    public static string DisplayName(Tape tape, string fileName)
        => ResolveTitle(tape, fileName)
           ?? tape.Created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static bool IsIllegal(char c)
        => IllegalCharacters.Contains(c) || Path.GetInvalidFileNameChars().Contains(c);

    private static bool IsReservedName(string name)
        => ReservedNames.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static string[] BuildReservedNames()
    {
        var names = new List<string> { "CON", "PRN", "AUX", "NUL" };
        for (var i = 1; i <= 9; i++)
        {
            names.Add($"COM{i}");
            names.Add($"LPT{i}");
        }

        return names.ToArray();
    }
}
