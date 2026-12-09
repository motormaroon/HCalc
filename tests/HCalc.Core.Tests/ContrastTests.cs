using HCalc.Core;

namespace HCalc.Core.Tests;

public class ContrastTests
{
    [Fact]
    public void Ratio_BlackWhite_Is21() => Assert.Equal(21.0, Contrast.Ratio(new(0, 0, 0), new(255, 255, 255)), 1);

    [Fact]
    public void EnsureText_DarkBlueOnBlack_IsLightened()
    {
        var bg = Rgb.Parse("#0D0D0D");
        var c = Contrast.EnsureText(Rgb.Parse("#0045B5"), bg);
        Assert.True(Contrast.Ratio(c, bg) >= 7.0);
    }

    [Fact]
    public void EnsureText_AlreadyFine_Unchanged()
        => Assert.Equal(Rgb.Parse("#FFFFFF"), Contrast.EnsureText(Rgb.Parse("#FFFFFF"), Rgb.Parse("#0D0D0D")));

    [Fact]
    public void TextOn_LightBlue_IsBlack() => Assert.Equal(new Rgb(0, 0, 0), Contrast.TextOn(Rgb.Parse("#4CC2FF")));

    [Fact]
    public void FilledKey_MidGray_IsAdjustedTo7()
    {
        var (fill, text) = Contrast.FilledKey(Rgb.Parse("#777777"));
        Assert.True(Contrast.Ratio(fill, text) >= 7.0);
    }

    [Fact]
    public void FilledKey_LightBlue_Unchanged()
        => Assert.Equal(Rgb.Parse("#4CC2FF"), Contrast.FilledKey(Rgb.Parse("#4CC2FF")).Fill);
}
