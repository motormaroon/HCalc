namespace HCalc.Core;

/// <summary>The text of a line's note, as it is kept (§7.3).</summary>
public static class NoteText
{
    /// <summary>
    /// Trims the note and drops one full stop at its end: speech-to-text ends every phrase
    /// with one ("Eggs, a dozen."). An ellipsis ("...") is kept.
    /// </summary>
    public static string Tidy(string? note)
    {
        var text = (note ?? "").Trim();
        if (text.EndsWith('.') && !text.EndsWith("..", StringComparison.Ordinal))
        {
            text = text[..^1].TrimEnd();
        }

        return text;
    }
}
