using System.Globalization;

namespace HCalc.Core;

/// <summary>
/// Extracts decimal values from pasted text (spreadsheet cells, tab separated rows, CSV-ish text).
/// Non-numeric cells are skipped; nothing else is guessed.
/// </summary>
public static class PasteParser
{
    private static readonly char[] Separators = ['\r', '\n', '\t', ';'];
    private static readonly char[] Noise = ['$', '€', '£', '₹', ' ', ','];

    public static IReadOnlyList<decimal> Parse(string text)
    {
        var values = new List<decimal>();
        if (string.IsNullOrEmpty(text))
            return values;

        foreach (var cell in text.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = Clean(cell);
            if (token.Length == 0)
                continue;

            if (token.Length >= 2 && token[0] == '(' && token[^1] == ')')
                token = "-" + token[1..^1];

            if (decimal.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                values.Add(value);
        }

        return values;
    }

    private static string Clean(string cell)
    {
        Span<char> buffer = stackalloc char[cell.Length];
        var length = 0;
        foreach (var c in cell)
        {
            if (Array.IndexOf(Noise, c) < 0)
                buffer[length++] = c;
        }
        return new string(buffer[..length]);
    }
}
