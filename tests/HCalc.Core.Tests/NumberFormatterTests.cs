using System.Globalization;
using HCalc.Core;

namespace HCalc.Core.Tests;

public class NumberFormatterTests
{
    static readonly NumberDisplay On = new();
    static readonly NumberDisplay Fixed = new(true, DecimalPlaces.Fixed2);
    static readonly NumberDisplay Off = new(false);

    [Theory]
    [InlineData("1250", "1,250")]
    [InlineData("610.50", "610.5")]
    [InlineData("-1234567.125", "-1,234,567.125")]
    [InlineData("0.33333333333333", "0.3333333333")]
    public void Format_Auto(string v, string expected)
        => Assert.Equal(expected, NumberFormatter.Format(decimal.Parse(v, CultureInfo.InvariantCulture), On));

    [Fact]
    public void Format_Fixed2_RoundsAwayFromZero()
        => Assert.Equal("1,250.01", NumberFormatter.Format(1250.005m, Fixed));

    [Fact]
    public void Format_NoSeparators()
        => Assert.Equal("1250", NumberFormatter.Format(1250m, Off));

    [Fact]
    public void Format_Null_IsError()
        => Assert.Equal("Error", NumberFormatter.Format(null, On));

    [Fact]
    public void Copy_HasNoSeparators()
        => Assert.Equal("1250.00", NumberFormatter.FormatForCopy(1250m, Fixed));

    [Fact]
    public void Copy_Auto()
        => Assert.Equal("610.5", NumberFormatter.FormatForCopy(610.50m, On));

    [Theory]
    [InlineData("1234.", "1,234.")]
    [InlineData("1234.50", "1,234.50")]
    [InlineData("-0.0", "-0.0")]
    public void FormatEntry_KeepsWhatWasTyped(string entry, string expected)
        => Assert.Equal(expected, NumberFormatter.FormatEntry(entry, On));

    [Fact]
    public void FormatRaw_KeepsScale()
        => Assert.Equal("120.00", NumberFormatter.FormatRaw(120.00m));

    [Fact]
    public void Format_IgnoresCurrentCulture()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            Assert.Equal("1,250.5", NumberFormatter.Format(1250.5m, On));
            Assert.Equal("1250.5", NumberFormatter.FormatForCopy(1250.5m, On));
        }
        finally
        {
            CultureInfo.CurrentCulture = old;
        }
    }

    static readonly NumberDisplay Rupees = new(ShowCurrency: true);
    static readonly NumberDisplay Dollars = new(ShowCurrency: true, Currency: Currency.Dollar);

    [Theory]
    [InlineData("1250", "₹1,250")]
    [InlineData("-1250.5", "-₹1,250.5")]
    [InlineData("0", "₹0")]
    public void Format_WithRupees(string v, string expected)
        => Assert.Equal(expected, NumberFormatter.Format(decimal.Parse(v, CultureInfo.InvariantCulture), Rupees));

    [Fact]
    public void Format_WithDollars()
        => Assert.Equal("$203.5", NumberFormatter.Format(203.5m, Dollars));

    [Fact]
    public void Format_CurrencyOff_IsPlain()
        => Assert.Equal("1,250", NumberFormatter.Format(1250m, new NumberDisplay(Currency: Currency.Dollar)));

    [Fact]
    public void Format_Error_HasNoSymbol()
        => Assert.Equal(NumberFormatter.ErrorText, NumberFormatter.Format(null, Rupees));

    [Theory]
    [InlineData("1500", "₹1,500")]
    [InlineData("-12.", "-₹12.")]
    [InlineData("", "")]
    public void FormatEntry_WithRupees(string entry, string expected)
        => Assert.Equal(expected, NumberFormatter.FormatEntry(entry, Rupees));

    [Fact]
    public void FormatForCopy_StaysPlain()
        => Assert.Equal("1250", NumberFormatter.FormatForCopy(1250m, Rupees));

    [Fact]
    public void Currency_DefaultsOff_Rupee_AndOlderFilesLoad()
    {
        var d = new NumberDisplay();
        Assert.False(d.ShowCurrency);
        Assert.Equal(Currency.Rupee, d.Currency);

        var path = Path.Combine(Path.GetTempPath(), "hcalc-cur-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{"Numbers":{"ThousandsSeparators":false,"Places":"Fixed2"}}""");
            var s = JsonStore.Load(path, () => new AppSettings());
            Assert.Equal(new NumberDisplay(false, DecimalPlaces.Fixed2), s.Numbers);

            JsonStore.Save(path, s with { Numbers = Dollars });
            Assert.DoesNotContain("Prefix", File.ReadAllText(path));
            Assert.Equal(Dollars, JsonStore.Load(path, () => new AppSettings()).Numbers);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
