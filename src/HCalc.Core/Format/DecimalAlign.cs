namespace HCalc.Core;

/// <summary>
/// Lines up the decimal points of a column of numbers (2026-12-08 tape alignment): the
/// column is right-aligned in a monospaced font, and every number is padded on the right so
/// its point (or, without one, its units digit) sits where the others' do. Amounts read
/// down the column like a ledger: rupees under rupees, paise under paise.
/// </summary>
public static class DecimalAlign
{
    /// <summary>
    /// The padding character for <see cref="Align"/>. The tape does not draw it: Windows
    /// trims trailing spaces (figure spaces too) from right-aligned text, so the tape pads
    /// with <see cref="PadWidths"/> digits in a transparent colour instead.
    /// </summary>
    public const char PadChar = ' ';

    /// <summary>
    /// How many character widths each text needs on its right so the decimal points line up.
    /// 0 for texts without digits ("Error").
    /// </summary>
    public static IReadOnlyList<int> PadWidths(IReadOnlyList<string> texts)
    {
        var tails = texts.Select(Tail).ToArray();
        var widest = tails.Where(t => t is not null).Select(t => t!.Value).DefaultIfEmpty(0).Max();
        return [.. tails.Select(t => t is int tail ? widest - tail : 0)];
    }

    /// <summary>The texts padded with <see cref="PadChar"/> so their decimal points line up.</summary>
    public static IReadOnlyList<string> Align(IReadOnlyList<string> texts)
    {
        var widths = PadWidths(texts);
        return [.. texts.Select((text, i) => text + new string(PadChar, widths[i]))];
    }

    /// <summary>
    /// How many characters follow the units digit: the point and the decimals, or a suffix
    /// such as "%". Null for a text without digits ("Error").
    /// </summary>
    private static int? Tail(string text)
    {
        if (!text.Any(char.IsAsciiDigit))
        {
            return null;
        }

        var point = text.IndexOf('.');
        if (point >= 0)
        {
            return text.Length - point;
        }

        var tail = 0;
        for (var i = text.Length - 1; i >= 0 && !char.IsAsciiDigit(text[i]); i--)
        {
            tail++;
        }

        return tail;
    }
}
