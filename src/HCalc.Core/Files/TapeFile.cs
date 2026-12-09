using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HCalc.Core;

/// <summary>
/// The tape file format (§8.3): UTF-8 plain text that is readable in any editor. A line that
/// cannot be parsed is kept verbatim and written back unchanged.
/// </summary>
public static class TapeFile
{
    /// <summary>The first line of every tape file.</summary>
    public const string Magic = "# HCalc tape";

    private const string NewLine = "\r\n";
    private const int ValueWidth = 11;
    private const string CreatedFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly Regex LinePattern = new(
        @"^\s*(?<num>-?(\d+(\.\d*)?|\.\d+))(?<pct>%)?(\s+(?<label>.*))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// A total written as "Error" (§8.3): the written total is for people only and is
    /// recomputed, so this is a total line like any other.
    /// </summary>
    private static readonly Regex ErrorTotalPattern = new(
        @"^\s*Error(\s+(?<label>.*))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Writes the tape as a file: the header, a blank line and the tape lines.</summary>
    public static string Write(Tape tape)
    {
        var sb = new StringBuilder();
        sb.Append(Magic).Append(" v1").Append(NewLine);

        if (!string.IsNullOrEmpty(tape.Title))
        {
            sb.Append("# Title: ").Append(tape.Title).Append(NewLine);
        }

        sb.Append("# Created: ").Append(tape.Created.ToString(CreatedFormat, CultureInfo.InvariantCulture)).Append(NewLine);
        sb.Append(NewLine);
        WriteLines(sb, tape);
        return sb.ToString();
    }

    /// <summary>Writes only the tape lines, without the header ("Copy whole tape", §10).</summary>
    public static string WriteLinesOnly(Tape tape)
    {
        var sb = new StringBuilder();
        WriteLines(sb, tape);
        return sb.ToString();
    }

    private static void WriteLines(StringBuilder sb, Tape tape)
    {
        var results = Evaluator.Evaluate(tape.Lines);

        for (var i = 0; i < tape.Lines.Count; i++)
        {
            var line = tape.Lines[i];

            if (line.IsInvalid)
            {
                sb.Append(line.InvalidText).Append(NewLine);
                continue;
            }

            string valueText;
            if (line.Op == Op.Total)
            {
                var result = results[i];
                valueText = result.IsError
                    ? NumberFormatter.ErrorText
                    : NumberFormatter.FormatRaw(result.RunningTotal!.Value);
            }
            else
            {
                valueText = NumberFormatter.FormatRaw(line.Value) + (line.IsPercent ? "%" : "");
            }

            sb.Append(OpChar(line.Op));
            sb.Append(valueText.PadLeft(ValueWidth));

            if (line.Label.Length > 0)
            {
                sb.Append("  ").Append(line.Label);
            }

            sb.Append(NewLine);
        }
    }

    /// <summary>
    /// Reads a tape file. Returns null when the file is not an HCalc tape.
    /// </summary>
    public static Tape? Read(string text, DateTime fallbackCreated)
    {
        if (text.StartsWith('﻿'))
        {
            text = text[1..];
        }

        string? title = null;
        var created = fallbackCreated;
        var lines = ImmutableList<TapeLine>.Empty;
        var headerSeen = false;
        var tapeLineSeen = false;

        foreach (var raw in text.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            if (!headerSeen)
            {
                if (raw.Trim().Length == 0)
                {
                    continue;
                }

                if (!raw.TrimStart().StartsWith(Magic, StringComparison.Ordinal))
                {
                    return null;
                }

                headerSeen = true;
                continue;
            }

            if (!tapeLineSeen)
            {
                if (raw.Trim().Length == 0)
                {
                    continue;
                }

                if (raw.StartsWith('#'))
                {
                    ReadHeader(raw, ref title, ref created);
                    continue;
                }

                tapeLineSeen = true;
                lines = lines.Add(ParseLine(raw));
                continue;
            }

            if (raw.Trim().Length == 0)
            {
                continue;
            }

            if (raw.StartsWith('#'))
            {
                lines = lines.Add(new TapeLine(Op.Start, 0, InvalidText: raw));
                continue;
            }

            lines = lines.Add(ParseLine(raw));
        }

        if (!headerSeen)
        {
            return null;
        }

        return new Tape(title, created, lines);
    }

    private static void ReadHeader(string raw, ref string? title, ref DateTime created)
    {
        var header = raw[1..].Trim();

        if (header.StartsWith("Title:", StringComparison.OrdinalIgnoreCase))
        {
            var value = header["Title:".Length..].Trim();
            title = value.Length == 0 ? null : value;
            return;
        }

        if (header.StartsWith("Created:", StringComparison.OrdinalIgnoreCase))
        {
            var value = header["Created:".Length..].Trim();
            if (DateTime.TryParseExact(value, CreatedFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                created = parsed;
            }
        }
    }

    /// <summary>
    /// Parses one tape line. A line that does not parse becomes an invalid line that keeps
    /// its original text.
    /// </summary>
    public static TapeLine ParseLine(string line)
    {
        var trimmed = line.TrimEnd();
        var op = Op.Start;
        var rest = trimmed;

        if (trimmed.Length > 0)
        {
            switch (trimmed[0])
            {
                case '+':
                    op = Op.Add;
                    rest = trimmed[1..];
                    break;
                case '-':
                case '−':
                    op = Op.Subtract;
                    rest = trimmed[1..];
                    break;
                case '*':
                case 'x':
                case 'X':
                case '×':
                    op = Op.Multiply;
                    rest = trimmed[1..];
                    break;
                case '/':
                case '÷':
                    op = Op.Divide;
                    rest = trimmed[1..];
                    break;
                case '=':
                    op = Op.Total;
                    rest = trimmed[1..];
                    break;
            }
        }

        var match = LinePattern.Match(rest);
        if (!match.Success && op == Op.Total && ErrorTotalPattern.Match(rest) is { Success: true } errorTotal)
        {
            var errorLabel = errorTotal.Groups["label"].Success ? errorTotal.Groups["label"].Value : "";
            return new TapeLine(Op.Total, 0, Label: errorLabel);
        }

        if (!match.Success)
        {
            return new TapeLine(Op.Start, 0, InvalidText: line);
        }

        var number = match.Groups["num"].Value;
        if (!decimal.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return new TapeLine(Op.Start, 0, InvalidText: line);
        }

        var isPercent = match.Groups["pct"].Success;
        var label = match.Groups["label"].Success ? match.Groups["label"].Value : "";

        return new TapeLine(op, value, isPercent, label);
    }

    private static string OpChar(Op op) => op switch
    {
        Op.Start => " ",
        Op.Add => "+",
        Op.Subtract => "-",
        Op.Multiply => "×",
        Op.Divide => "÷",
        Op.Total => "=",
        _ => " ",
    };
}
