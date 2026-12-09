using HCalc.Core;

namespace HCalc.Core.Tests;

public class TapeColumnsTests
{
    // entry 100, name needs at least 50, running total 90: wide from 240 up
    const double Entry = 100, MinName = 50, Total = 90;

    static TapeColumns At(double width, NarrowTapeShows choice)
        => TapeColumns.For(width, Entry, MinName, Total, choice);

    [Theory]
    [InlineData(NarrowTapeShows.Names)]
    [InlineData(NarrowTapeShows.RunningTotals)]
    [InlineData(NarrowTapeShows.EntriesOnly)]
    public void Wide_ShowsAllThree(NarrowTapeShows choice)
    {
        Assert.Equal(new TapeColumns(ShowName: true, ShowTotal: true), At(240, choice));
        Assert.Equal(new TapeColumns(ShowName: true, ShowTotal: true), At(800, choice));
    }

    [Fact]
    public void Narrow_Names_HidesTheTotal()
        => Assert.Equal(new TapeColumns(ShowName: true, ShowTotal: false), At(239, NarrowTapeShows.Names));

    [Fact]
    public void Narrow_RunningTotals_HidesTheNames()
        => Assert.Equal(new TapeColumns(ShowName: false, ShowTotal: true), At(239, NarrowTapeShows.RunningTotals));

    [Fact]
    public void Narrow_EntriesOnly_HidesBoth()
        => Assert.Equal(new TapeColumns(ShowName: false, ShowTotal: false), At(120, NarrowTapeShows.EntriesOnly));

    [Fact]
    public void NotMeasuredYet_ShowsAllThree()
        => Assert.Equal(TapeColumns.All, At(0, NarrowTapeShows.EntriesOnly));

    [Fact]
    public void Setting_DefaultsToNames()
        => Assert.Equal(NarrowTapeShows.Names, new AppSettings().NarrowTapeShows);

    [Fact]
    public void Setting_RoundTrips_AndOlderFileGetsNames()
    {
        var dir = Path.Combine(Path.GetTempPath(), "hcalc-cols-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var saved = Path.Combine(dir, "saved.json");
            JsonStore.Save(saved, new AppSettings { NarrowTapeShows = NarrowTapeShows.EntriesOnly });
            Assert.Contains("\"EntriesOnly\"", File.ReadAllText(saved));
            Assert.Equal(NarrowTapeShows.EntriesOnly, JsonStore.Load(saved, () => new AppSettings()).NarrowTapeShows);

            var older = Path.Combine(dir, "older.json");
            File.WriteAllText(older, """{"ZoomPercent":80}""");
            Assert.Equal(NarrowTapeShows.Names, JsonStore.Load(older, () => new AppSettings()).NarrowTapeShows);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
