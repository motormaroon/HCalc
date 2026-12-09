using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeNamingTests
{
    [Fact]
    public void Timestamp()
        => Assert.Equal("2026-12-07 143205.txt", TapeNaming.TimestampFileName(new(2026, 12, 7, 14, 32, 5)));

    [Theory]
    [InlineData("March bills", "March bills.txt")]
    [InlineData("a/b:c?", "a_b_c_.txt")]
    [InlineData("CON", "CON_.txt")]
    [InlineData("con.txt", "con_.txt.txt")]
    [InlineData("Lpt1 notes", "Lpt1 notes.txt")]
    [InlineData("Total...  ", "Total.txt")]
    [InlineData("???", "___.txt")]
    public void FileName_SanitizesIllegalAndReservedNames(string title, string expected)
        => Assert.Equal(expected, TapeNaming.FileNameFor(new Tape(title, default, [])));

    [Fact]
    public void FileName_UntitledOrBlankAfterTrim_UsesTimestamp()
        => Assert.Equal("2026-12-07 143205.txt", TapeNaming.FileNameFor(new Tape(" . ", new(2026, 12, 7, 14, 32, 5), [])));

    [Fact]
    public void MakeUnique_AddsCounter()
    {
        var taken = new HashSet<string> { "x.txt", "x (2).txt" };
        Assert.Equal("x (3).txt", TapeNaming.MakeUnique("x.txt", taken.Contains));
    }

    [Fact]
    public void ResolveTitle_HeaderWins()
        => Assert.Equal("A", TapeNaming.ResolveTitle(new Tape("A", default, []), "B.txt"));

    [Fact]
    public void ResolveTitle_ExplorerRenamedFile_UsesFileName()
        => Assert.Equal("Car", TapeNaming.ResolveTitle(new Tape(null, default, []), "Car.txt"));

    [Fact]
    public void ResolveTitle_TimestampFile_IsUnnamed()
        => Assert.Null(TapeNaming.ResolveTitle(new Tape(null, default, []), "2026-12-07 143205 (2).txt"));

    [Fact]
    public void DisplayName_Unnamed_ShowsCreated()
        => Assert.Equal("2026-12-07 14:32", TapeNaming.DisplayName(new Tape(null, new(2026, 12, 7, 14, 32, 5), []), "2026-12-07 143205.txt"));
}
