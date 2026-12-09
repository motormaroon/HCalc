using HCalc.Core;

namespace HCalc.Core.Tests;

public class UniformAmountsTests
{
    static readonly NumberDisplay On = new();
    static readonly NumberDisplay Off = new(false);
    static readonly NumberDisplay Rupee = new(ShowCurrency: true);

    static IReadOnlyList<string?> F(NumberDisplay d, bool zeros, params decimal?[] values)
        => UniformAmounts.Format(values, d, zeros);

    [Fact]
    public void Decimals_FilledToTheLongest()
        => Assert.Equal(["4.84", "2.00", "5.60"], F(On, false, 4.84m, 2m, 5.6m));

    [Fact]
    public void LeadingZeros_PadToTheWidest()
        => Assert.Equal(["120.00", "045.00", "038.75"], F(Off, true, 120m, 45m, 38.75m));

    [Fact]
    public void LeadingZeros_Off_KeepsWholeDigits()
        => Assert.Equal(["120.00", "45.00", "38.75"], F(Off, false, 120m, 45m, 38.75m));

    [Fact]
    public void Separators_GroupThePaddingZeros()
        => Assert.Equal(["1,250.00", "0,045.25"], F(On, true, 1250m, 45.25m));

    [Fact]
    public void Negative_SignBeforeCurrencyAndZeros()
        => Assert.Equal(["₹120.00", "-₹045.25"], F(Rupee, true, 120m, -45.25m));

    [Fact]
    public void Null_StaysNull_AndDoesNotCount()
        => Assert.Equal(["1.5", null, "2.0"], F(On, true, 1.5m, null, 2m));

    [Fact]
    public void WholeNumbersOnly_NoPoint()
        => Assert.Equal(["120", "045"], F(On, true, 120m, 45m));

    [Fact]
    public void Fixed2_AlreadyUniform()
        => Assert.Equal(["10.00", "02.50"], F(new NumberDisplay(true, DecimalPlaces.Fixed2), true, 10m, 2.5m));

    [Fact]
    public void Zero_IsPadded()
        => Assert.Equal(["10.25", "00.00"], F(On, true, 10.25m, 0m));

    [Theory]
    [InlineData(true, 1.5, 2.0)]
    [InlineData(false, 1.0, 2.0)]
    public void HasDecimals(bool expected, double a, double b)
        => Assert.Equal(expected, UniformAmounts.HasDecimals([(decimal)a, (decimal)b, null], On));
}
