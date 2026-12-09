namespace HCalc.Core;

/// <summary>
/// Shows a column of amounts in one shape (2026-12-08 uniform amounts design): every amount
/// gets the column's most decimals (2 → 2.00 beside 4.84) and, when asked, its whole digits
/// padded with zeros to the column's widest (045.00 beside 120.00). For showing only.
/// </summary>
public static class UniformAmounts
{
    /// <summary>
    /// The amounts as shown in a uniform column. A null amount (one that is not made uniform,
    /// such as a percent entry) stays null and does not count towards the widths.
    /// </summary>
    public static IReadOnlyList<string?> Format(IReadOnlyList<decimal?> values, NumberDisplay d, bool leadingZeros)
    {
        var parts = values
            .Select(v => v is { } value ? Split(NumberFormatter.FormatForCopy(value, d)) : default((bool, string, string)?))
            .ToList();

        var decimals = 0;
        var digits = 0;
        foreach (var p in parts)
        {
            if (p is var (_, whole, fraction))
            {
                decimals = Math.Max(decimals, fraction.Length);
                digits = Math.Max(digits, whole.Length);
            }
        }

        return parts.Select(p =>
        {
            if (p is not var (negative, whole, fraction))
                return null;

            var text = (leadingZeros ? whole.PadLeft(digits, '0') : whole)
                + (decimals > 0 ? "." + fraction.PadRight(decimals, '0') : "");
            if (d.ThousandsSeparators)
                text = NumberFormatter.AddSeparators(text);

            return NumberFormatter.WithPrefix((negative ? "-" : "") + text, d);
        }).ToList();
    }

    /// <summary>Whether any of the amounts is shown with decimals.</summary>
    public static bool HasDecimals(IEnumerable<decimal?> values, NumberDisplay d)
        => values.Any(v => v is { } value && NumberFormatter.FormatForCopy(value, d).Contains('.'));

    private static (bool Negative, string Whole, string Fraction) Split(string text)
    {
        var negative = text.StartsWith('-');
        var body = negative ? text[1..] : text;
        var dot = body.IndexOf('.');
        return dot < 0 ? (negative, body, "") : (negative, body[..dot], body[(dot + 1)..]);
    }
}
