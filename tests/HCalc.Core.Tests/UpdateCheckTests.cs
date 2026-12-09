using HCalc.Core;

namespace HCalc.Core.Tests;

public class UpdateCheckTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.FromHours(5.5));
    private static readonly Version Current = new(0, 1, 19);

    [Fact]
    public void NeverCheckedIsDue() => Assert.True(UpdateCheck.IsDue(UpdateState.None, Now));

    [Fact]
    public void CheckedWithinADayIsNotDue()
        => Assert.False(UpdateCheck.IsDue(UpdateState.None with { LastCheck = Now.AddHours(-23) }, Now));

    [Fact]
    public void CheckedADayAgoIsDue()
        => Assert.True(UpdateCheck.IsDue(UpdateState.None with { LastCheck = Now.AddHours(-24) }, Now));

    [Fact]
    public void ALastCheckInTheFutureIsDue()
        => Assert.True(UpdateCheck.IsDue(UpdateState.None with { LastCheck = Now.AddDays(3) }, Now));

    [Theory]
    [InlineData("v0.1.20", "0.1.20")]
    [InlineData("0.2.0", "0.2.0")]
    [InlineData("V1.0", "1.0.0")]
    [InlineData(" v0.1.20 ", "0.1.20")]
    public void ParsesTags(string tag, string expected)
        => Assert.Equal(Version.Parse(expected), UpdateCheck.ParseTag(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    [InlineData("v1")]
    [InlineData("v0.1.20-beta")]
    public void RejectsOtherTags(string? tag) => Assert.Null(UpdateCheck.ParseTag(tag));

    [Fact]
    public void ReadsTheLatestRelease()
    {
        const string json = """
            {"tag_name":"v0.1.20","html_url":"https://github.com/motormaroon/HCalc/releases/tag/v0.1.20",
             "draft":false,"prerelease":false,"name":"HCalc 0.1.20","assets":[]}
            """;

        var release = UpdateCheck.ParseLatestRelease(json);

        Assert.NotNull(release);
        Assert.Equal("0.1.20", release.Version);
        Assert.Equal("https://github.com/motormaroon/HCalc/releases/tag/v0.1.20", release.Url);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":"v0.1.20"}""")]
    [InlineData("""{"tag_name":"v0.1.20","html_url":"http://evil.example/x"}""")]
    [InlineData("""{"tag_name":"v0.1.20","html_url":"https://github.com/motormaroon/HCalc/releases/tag/v0.1.20","prerelease":true}""")]
    [InlineData("""{"tag_name":"nightly","html_url":"https://github.com/motormaroon/HCalc/releases/tag/nightly"}""")]
    public void IgnoresAnAnswerItCannotUse(string json) => Assert.Null(UpdateCheck.ParseLatestRelease(json));

    [Fact]
    public void ANewerVersionIsShown()
    {
        var state = UpdateState.None with { LatestVersion = "0.1.20", LatestUrl = "https://github.com/motormaroon/HCalc/releases/tag/v0.1.20" };
        Assert.Equal("0.1.20", UpdateCheck.ToShow(state, Current, forBanner: true)?.Version);
    }

    [Theory]
    [InlineData("0.1.19")]
    [InlineData("0.1.2")]
    [InlineData(null)]
    public void TheSameOrAnOlderVersionIsNot(string? latest)
    {
        var state = UpdateState.None with { LatestVersion = latest, LatestUrl = "https://github.com/motormaroon/HCalc/releases" };
        Assert.Null(UpdateCheck.ToShow(state, Current, forBanner: true));
    }

    [Fact]
    public void ADismissedVersionLeavesTheBannerButStaysInSettings()
    {
        var state = UpdateState.None with
        {
            LatestVersion = "0.1.20",
            LatestUrl = "https://github.com/motormaroon/HCalc/releases/tag/v0.1.20",
            DismissedVersion = "0.1.20",
        };

        Assert.Null(UpdateCheck.ToShow(state, Current, forBanner: true));
        Assert.NotNull(UpdateCheck.ToShow(state, Current, forBanner: false));
    }

    [Fact]
    public void AVersionNewerThanTheDismissedOneIsShownAgain()
    {
        var state = UpdateState.None with
        {
            LatestVersion = "0.1.21",
            LatestUrl = "https://github.com/motormaroon/HCalc/releases/tag/v0.1.21",
            DismissedVersion = "0.1.20",
        };

        Assert.Equal("0.1.21", UpdateCheck.ToShow(state, Current, forBanner: true)?.Version);
    }

    private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;

    [Fact]
    public void DescribesANeverCheckedState()
        => Assert.Equal("Not checked yet.", UpdateCheck.Describe(UpdateState.None, Current, Now, failed: false, Invariant));

    [Fact]
    public void DescribesAFailedCheck()
        => Assert.Equal("Could not reach GitHub. Try again later.",
            UpdateCheck.Describe(UpdateState.None with { LastCheck = Now }, Current, Now, failed: true, Invariant));

    [Theory]
    [InlineData(0, "Up to date. Checked today at 12:00.")]
    [InlineData(-14, "Up to date. Checked yesterday at 22:00.")]
    [InlineData(-50, "Up to date. Checked on 7 Dec at 10:00.")]
    public void DescribesWhenItLastChecked(int hours, string expected)
    {
        var state = UpdateState.None with { LastCheck = Now.AddHours(hours), LatestVersion = "0.1.19", LatestUrl = "https://github.com/motormaroon/HCalc/releases" };
        Assert.Equal(expected, UpdateCheck.Describe(state, Current, Now, failed: false, Invariant));
    }

    [Fact]
    public void DescribesANewerVersionEvenWhenItsBannerWasClosed()
    {
        var state = UpdateState.None with
        {
            LastCheck = Now,
            LatestVersion = "0.1.20",
            LatestUrl = "https://github.com/motormaroon/HCalc/releases/tag/v0.1.20",
            DismissedVersion = "0.1.20",
        };

        Assert.Equal("HCalc 0.1.20 is available. Checked today at 12:00.",
            UpdateCheck.Describe(state, Current, Now, failed: false, Invariant));
    }

    [Fact]
    public void DescribesTheCheckInLocalTime()
    {
        var state = UpdateState.None with { LastCheck = new DateTimeOffset(2026, 12, 9, 6, 30, 0, TimeSpan.Zero) };
        Assert.Equal("Up to date. Checked today at 12:00.", UpdateCheck.Describe(state, Current, Now, failed: false, Invariant));
    }

    [Fact]
    public void TheCurrentVersionHasThreeParts()
        => Assert.Equal(new Version(0, 1, 19), UpdateCheck.Normalize(new Version(0, 1, 19, 0)));
}
