using HCalc.Core;

namespace HCalc.Core.Tests;

public class DecimalAlignTests
{
    const char Pad = DecimalAlign.PadChar;

    static string P(int n) => new(Pad, n);

    [Fact]
    public void NoDecimals_NothingChanges()
        => Assert.Equal(["120", "45", "1,250"], DecimalAlign.Align(["120", "45", "1,250"]));

    [Fact]
    public void Decimals_LineUpThePoint()
        => Assert.Equal(
            ["120" + P(3), "45" + P(3), "38.5" + P(1), "203.25"],
            DecimalAlign.Align(["120", "45", "38.5", "203.25"]));

    [Fact]
    public void CurrencyPrefix_DoesNotMatter()
        => Assert.Equal(["₹120" + P(2), "-₹38.5"], DecimalAlign.Align(["₹120", "-₹38.5"]));

    [Fact]
    public void Percent_KeepsTheUnitsDigitInLine()
        => Assert.Equal(["10%" + P(2), "12.5" + P(1), "7" + P(3), "0.25"], DecimalAlign.Align(["10%", "12.5", "7", "0.25"]));

    [Fact]
    public void TextWithoutDigits_IsLeftAlone()
        => Assert.Equal(["Error", "", "1" + P(2), "2.5"], DecimalAlign.Align(["Error", "", "1", "2.5"]));

    [Fact]
    public void TrailingPoint_WhileTyping_CountsAsDecimals()
        => Assert.Equal(["12." + P(2), "3.25"], DecimalAlign.Align(["12.", "3.25"]));

    [Fact]
    public void PadWidths_AreTheDigitWidthsToAdd()
        => Assert.Equal([3, 1, 0, 0], DecimalAlign.PadWidths(["₹120", "₹38.5", "₹203.25", "Error"]));
}
