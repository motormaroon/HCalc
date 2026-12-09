using System.Globalization;
using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeFileTests
{
    const string Sample =
        "# HCalc tape v1\r\n# Title: March bills\r\n# Created: 2026-12-07 14:32:05\r\n\r\n" +
        "      120.00  Rent share\r\n+      45.00  Lunch\r\n+      38.50  Electricity\r\n=     203.50\r\n" +
        "×          3  3 months\r\n=     610.50\r\n+         52  Internet\r\n+        10%  Tip\r\n";

    [Fact]
    public void Write_SpecExample_MatchesExactly()
    {
        var t = new Tape("March bills", new DateTime(2026, 12, 7, 14, 32, 5), [
            new(Op.Start, 120.00m, Label: "Rent share"), new(Op.Add, 45.00m, Label: "Lunch"), new(Op.Add, 38.50m, Label: "Electricity"),
            new(Op.Total, 0), new(Op.Multiply, 3, Label: "3 months"), new(Op.Total, 0), new(Op.Add, 52, Label: "Internet"), new(Op.Add, 10, IsPercent: true, Label: "Tip")]);
        Assert.Equal(Sample, TapeFile.Write(t));
    }

    [Fact]
    public void RoundTrip_PreservesEverything()
    {
        var t = TapeFile.Read(Sample, default)!;
        Assert.Equal(Sample, TapeFile.Write(t));
    }

    [Fact]
    public void Read_IgnoresWrittenTotalAndRecomputes()
    {
        var t = TapeFile.Read(Sample.Replace("=     203.50", "=     999.99"), default)!;
        Assert.Equal(203.50m, Evaluator.Evaluate(t.Lines)[3].RunningTotal);
    }

    [Fact]
    public void Read_AcceptsAlternateOperators()
    {
        var t = TapeFile.Read("# HCalc tape v1\n5\n* 2\nx 2\n/ 4\n− 1\n", default)!;
        Assert.Equal(new[] { Op.Start, Op.Multiply, Op.Multiply, Op.Divide, Op.Subtract }, t.Lines.Select(l => l.Op));
    }

    [Fact]
    public void Read_UnparseableLine_IsKeptVerbatim()
    {
        var t = TapeFile.Read("# HCalc tape v1\n+ 5\n+ abc oops\n", default)!;
        Assert.Equal("+ abc oops", t.Lines[1].InvalidText);
        Assert.Contains("+ abc oops", TapeFile.Write(t));
    }

    [Fact]
    public void ParseLine_Invalid_KeepsRawTextIncludingTrailingSpaces()
        => Assert.Equal("+ abc  ", TapeFile.ParseLine("+ abc  ").InvalidText);

    [Fact]
    public void ParseLine_Valid()
        => Assert.Equal(new TapeLine(Op.Divide, 4m, Label: "split"), TapeFile.ParseLine("÷ 4  split"));

    [Fact]
    public void Read_HashLineAfterFirstTapeLine_IsInvalidNotHeader()
        => Assert.Equal("# Title: sneaky", TapeFile.Read("# HCalc tape v1\n5\n# Title: sneaky\n", default)!.Lines[1].InvalidText);

    [Fact]
    public void Read_NotATape_ReturnsNull()
        => Assert.Null(TapeFile.Read("shopping list\n", default));

    [Fact]
    public void Read_NoTitle_IsUnnamed()
        => Assert.Null(TapeFile.Read("# HCalc tape v1\n5\n", default)!.Title);

    [Fact]
    public void Read_ToleratesCrlfBomTabsAndTrailingSpaces()
    {
        var t = TapeFile.Read("﻿# HCalc tape v1\r\n+\t45.00\tLunch   \r\n", default)!;
        Assert.Equal(new TapeLine(Op.Add, 45.00m, Label: "Lunch"), t.Lines[0]);
    }

    [Fact]
    public void RoundTrip_UnderGermanCulture()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.Equal(Sample, TapeFile.Write(TapeFile.Read(Sample, default)!));
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }
    }

    [Fact]
    public void DivideByZeroTotal_WritesError()
        => Assert.Contains("=      Error", TapeFile.Write(new Tape(null, default, [new(Op.Start, 1), new(Op.Divide, 0), new(Op.Total, 0)])));

    [Fact]
    public void ErrorTotal_ReadsBackAsATotalLine()
    {
        // the written total is for people only (§8.3): "Error" there must not make the line invalid
        var line = TapeFile.ParseLine("=      Error");
        Assert.False(line.IsInvalid);
        Assert.Equal(Op.Total, line.Op);
    }

    [Fact]
    public void ErrorTotal_KeepsItsLabel()
    {
        var line = TapeFile.ParseLine("=      Error  Subtotal");
        Assert.False(line.IsInvalid);
        Assert.Equal("Subtotal", line.Label);
    }

    [Fact]
    public void DivideByZeroTape_RoundTrips_AndRecoversWhenFixed()
    {
        var written = TapeFile.Write(new Tape(null, default, [new(Op.Start, 1), new(Op.Divide, 0), new(Op.Total, 0)]));
        var read = TapeFile.Read(written, default)!;
        Assert.DoesNotContain(read.Lines, l => l.IsInvalid);

        var fixedLines = read.Lines.ToList();
        fixedLines[1] = fixedLines[1] with { Value = 4 };
        Assert.Equal(0.25m, Evaluator.Final(fixedLines).RunningTotal);
    }

    [Fact]
    public void WriteLinesOnly_HasNoHeader()
        => Assert.DoesNotContain("#", TapeFile.WriteLinesOnly(TapeFile.Read(Sample, default)!));
}
