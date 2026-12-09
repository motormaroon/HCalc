using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace HCalc.Core;

/// <summary>How many decimal places are shown (§9).</summary>
public enum DecimalPlaces
{
    /// <summary>As many as needed, up to ten, trailing zeros trimmed.</summary>
    Auto,

    /// <summary>Exactly two.</summary>
    Fixed2,
}

/// <summary>The currency the amounts can be shown in.</summary>
public enum Currency
{
    /// <summary>₹</summary>
    Rupee,

    /// <summary>$</summary>
    Dollar,
}

/// <summary>
/// How numbers are shown: thousands separators, decimal places and, when on, a currency
/// symbol in front (2026-12-08 currency design). The symbol is for showing only: copies and
/// tape files stay plain numbers.
/// </summary>
public sealed record NumberDisplay(
    bool ThousandsSeparators = true,
    DecimalPlaces Places = DecimalPlaces.Auto,
    bool ShowCurrency = false,
    Currency Currency = Currency.Rupee)
{
    /// <summary>The symbol of a currency.</summary>
    public static string SymbolOf(Currency currency) => currency == Currency.Dollar ? "$" : "₹";

    /// <summary>What goes in front of a shown amount: the symbol, or nothing when it is off.</summary>
    [JsonIgnore]
    public string Prefix => ShowCurrency ? SymbolOf(Currency) : "";
}

/// <summary>
/// Formats numbers for the display, the tape, the list and the clipboard (§9).
/// Everything here uses the invariant culture: a dot for the decimal separator and a comma
/// for thousands, whatever the system locale is.
/// </summary>
public static class NumberFormatter
{
    /// <summary>What the display shows when there is an error.</summary>
    public const string ErrorText = "Error";

    private const int MaxAutoDecimals = 10;

    /// <summary>The number as it is shown on the display, the tape and in the list.</summary>
    public static string Format(decimal? value, NumberDisplay d)
    {
        if (value is null)
        {
            return ErrorText;
        }

        var text = FormatNumber(value.Value, d);
        return WithPrefix(d.ThousandsSeparators ? AddSeparators(text) : text, d);
    }

    /// <summary>The number as it is copied: no separators, the same decimals as on the display.</summary>
    public static string FormatForCopy(decimal value, NumberDisplay d) => FormatNumber(value, d);

    /// <summary>
    /// The entry as it is typed, with separators added to the integer part and everything
    /// else kept as typed.
    /// </summary>
    public static string FormatEntry(string entry, NumberDisplay d)
    {
        if (entry.Length == 0)
        {
            return "";
        }

        var negative = entry.StartsWith('-');
        var body = negative ? entry[1..] : entry;
        var dot = body.IndexOf('.');
        var integerPart = dot < 0 ? body : body[..dot];
        var rest = dot < 0 ? "" : body[dot..];

        if (d.ThousandsSeparators)
        {
            integerPart = AddSeparators(integerPart);
        }

        return (negative ? "-" : "") + d.Prefix + integerPart + rest;
    }

    /// <summary>Puts the currency symbol after the sign: -₹1,250.</summary>
    internal static string WithPrefix(string text, NumberDisplay d)
    {
        if (d.Prefix.Length == 0)
        {
            return text;
        }

        return text.StartsWith('-') ? "-" + d.Prefix + text[1..] : d.Prefix + text;
    }

    /// <summary>The number as it is stored: invariant, with the scale it was entered with.</summary>
    public static string FormatRaw(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string FormatNumber(decimal value, NumberDisplay d) => d.Places switch
    {
        DecimalPlaces.Fixed2 => Math.Round(value, 2, MidpointRounding.AwayFromZero)
            .ToString("0.00", CultureInfo.InvariantCulture),
        _ => Math.Round(value, MaxAutoDecimals, MidpointRounding.AwayFromZero)
            .ToString("0.##########", CultureInfo.InvariantCulture),
    };

    internal static string AddSeparators(string text)
    {
        var negative = text.StartsWith('-');
        var body = negative ? text[1..] : text;
        var dot = body.IndexOf('.');
        var integerPart = dot < 0 ? body : body[..dot];
        var rest = dot < 0 ? "" : body[dot..];

        var grouped = new StringBuilder(integerPart.Length + 8);
        for (var i = 0; i < integerPart.Length; i++)
        {
            if (i > 0 && (integerPart.Length - i) % 3 == 0)
            {
                grouped.Append(',');
            }

            grouped.Append(integerPart[i]);
        }

        return (negative ? "-" : "") + grouped + rest;
    }
}
