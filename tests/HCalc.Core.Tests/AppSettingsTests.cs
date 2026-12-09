using System.Collections.Immutable;
using HCalc.Core;

namespace HCalc.Core.Tests;

public class AppSettingsTests : IDisposable
{
    private readonly string _dir;

    public AppSettingsTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "hcalc-settings-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string At(string name) => Path.Combine(_dir, name);

    [Fact]
    public void Load_Missing_ReturnsDefaults()
    {
        var s = JsonStore.Load<AppSettings>(At("missing.json"), () => new AppSettings());

        Assert.Equal(ThemeChoice.Dark, s.Theme);
        Assert.Equal(TapeSide.Left, s.TapeSide);
        Assert.Equal(100, s.ZoomPercent);
        Assert.Equal(70, s.SeeThroughPercent);
        Assert.False(s.CloseToTray);
    }

    [Fact]
    public void Load_Corrupt_ReturnsDefaults()
    {
        var path = At("corrupt.json");
        File.WriteAllText(path, "{ this is not json");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.Equal(ThemeChoice.Dark, s.Theme);
        Assert.Equal(100, s.ZoomPercent);
    }

    [Fact]
    public void SaveLoad_RoundTrips()
    {
        var path = At("settings.json");
        var saved = new AppSettings
        {
            Theme = ThemeChoice.Light,
            AccentHex = "#4CC2FF",
            ZoomPercent = 125,
            TapeTextPercent = 140,
            TapeSide = TapeSide.Right,
            TapeVisible = false,
            TapesFolder = @"C:\Tapes",
            SeeThrough = false,
            SeeThroughPercent = 40,
            CloseToTray = true,
            StartWithWindows = true,
            Pinned = true,
            Placement = new WindowPlacement(10, 20, 640, 480),
            ExpandedWidth = 900,
        };

        JsonStore.Save(path, saved);
        var loaded = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.Equal(saved, loaded);
    }

    [Fact]
    public void SessionState_RoundTrips_DraftOnlyWithoutPath()
    {
        var path = At("session.json");
        var saved = new SessionState(null, null, "5", "Total", true, false, ImmutableList<string>.Empty);

        JsonStore.Save(path, saved);
        var loaded = JsonStore.Load<SessionState>(path, () => new SessionState(null, null, "", "", false, false, ImmutableList<string>.Empty));

        Assert.Null(loaded.OpenTapePath);
        Assert.Equal("5", loaded.Entry);
        Assert.True(loaded.EntryIsPercent);
    }

    [Fact]
    public void Zoom_IsClampedOnLoad()
    {
        var path = At("zoom.json");
        File.WriteAllText(path, """{"ZoomPercent":500}""");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.Equal(200, s.ZoomPercent);
    }

    [Fact]
    public void TapeTextPercent_DefaultsTo100()
        => Assert.Equal(100, new AppSettings().TapeTextPercent);

    [Fact]
    public void TapeTextPercent_IsClampedOnLoad()
    {
        var high = At("tape-high.json");
        File.WriteAllText(high, """{"TapeTextPercent":500}""");
        var low = At("tape-low.json");
        File.WriteAllText(low, """{"TapeTextPercent":10}""");

        Assert.Equal(200, JsonStore.Load<AppSettings>(high, () => new AppSettings()).TapeTextPercent);
        Assert.Equal(80, JsonStore.Load<AppSettings>(low, () => new AppSettings()).TapeTextPercent);
    }

    [Fact]
    public void OlderFile_WithoutCheckForUpdates_ChecksForUpdates()
    {
        var path = At("older-updates.json");
        File.WriteAllText(path, """{"ZoomPercent":80}""");

        Assert.True(JsonStore.Load<AppSettings>(path, () => new AppSettings()).CheckForUpdates);
    }

    [Fact]
    public void OlderFile_WithoutTapeTextPercent_KeepsZoomAndGets100()
    {
        var path = At("older.json");
        File.WriteAllText(path, """{"ZoomPercent":80}""");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.Equal(80, s.ZoomPercent);
        Assert.Equal(100, s.TapeTextPercent);
    }

    [Fact]
    public void UniformAmounts_OffByDefault_LeadingZerosOn()
    {
        var path = At("older-uniform.json");
        File.WriteAllText(path, """{"ZoomPercent":100}""");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.False(s.UniformAmounts);
        Assert.True(s.UniformLeadingZeros);
    }

    [Fact]
    public void UniformAmounts_RoundTrips()
    {
        var path = At("uniform.json");
        JsonStore.Save(path, new AppSettings { UniformAmounts = true, UniformLeadingZeros = false });

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.True(s.UniformAmounts);
        Assert.False(s.UniformLeadingZeros);
    }

    [Fact]
    public void MinimizedPlacement_IsDroppedOnLoad()
    {
        // Windows reports a minimized window at -32000,-32000 with a title-bar-sized rect
        var path = At("minimized.json");
        File.WriteAllText(path, """{"Placement":{"X":-32000,"Y":-32000,"Width":237,"Height":39}}""");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        Assert.Null(s.Placement);
    }

    [Fact]
    public void NormalPlacement_IsKeptOnLoad()
    {
        var path = At("normal.json");
        File.WriteAllText(path, """{"Placement":{"X":-1500,"Y":200,"Width":768,"Height":672}}""");

        var s = JsonStore.Load<AppSettings>(path, () => new AppSettings());

        // a window on a monitor left of the primary has a negative X and is kept
        Assert.Equal(new WindowPlacement(-1500, 200, 768, 672), s.Placement);
    }

    [Fact]
    public void Save_DoesNotWriteIsUsable()
    {
        var path = At("written.json");
        JsonStore.Save(path, new AppSettings { Placement = new WindowPlacement(1, 2, 300, 400) });

        Assert.DoesNotContain("IsUsable", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(-32000, -32000, 237, 39, false)]
    [InlineData(100, 100, 237, 39, false)]
    [InlineData(100, 100, 768, 672, true)]
    [InlineData(-1500, -300, 768, 672, true)]
    public void WindowPlacement_IsUsable(int x, int y, int width, int height, bool usable)
        => Assert.Equal(usable, new WindowPlacement(x, y, width, height).IsUsable);

    [Fact]
    public void RecentList_MovesToFront_AndCaps()
        => Assert.Equal(["c", "a"], RecentList.Touch(["a", "b", "c"], "c", 2));
}
