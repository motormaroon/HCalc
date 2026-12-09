using System.Text.Json;

namespace HCalc.Core;

/// <summary>
/// What the update check knows, kept in its own file (update.json) beside the settings: the
/// settings window writes the settings back whole, and would undo what a check in the
/// background had just stored there.
/// </summary>
/// <param name="LastCheck">When GitHub last answered; null when it never has.</param>
/// <param name="LatestVersion">The newest release GitHub reported, as "0.1.20".</param>
/// <param name="LatestUrl">The page of that release.</param>
/// <param name="DismissedVersion">The version whose banner the owner closed.</param>
public sealed record UpdateState(
    DateTimeOffset? LastCheck,
    string? LatestVersion,
    string? LatestUrl,
    string? DismissedVersion)
{
    /// <summary>Nothing known yet.</summary>
    public static UpdateState None { get; } = new(null, null, null, null);
}

/// <summary>A newer release to point the owner to.</summary>
public sealed record AvailableUpdate(string Version, string Url);

/// <summary>
/// The update check (§14): once a day HCalc asks GitHub for its latest release. A newer one is
/// shown as a banner, until it is closed, and in Settings › About. HCalc never downloads or
/// installs anything itself.
/// </summary>
public static class UpdateCheck
{
    /// <summary>GitHub's answer for the latest release (drafts and pre-releases left out).</summary>
    public const string LatestReleaseApi = "https://api.github.com/repos/motormaroon/HCalc/releases/latest";

    /// <summary>The only pages a release link may lead to.</summary>
    private const string ReleasePages = "https://github.com/motormaroon/HCalc/releases/";

    /// <summary>How long after an answer the next check waits.</summary>
    public static TimeSpan Interval { get; } = TimeSpan.FromDays(1);

    /// <summary>
    /// Whether it is time to ask GitHub: never asked, asked a day ago or more, or a last check
    /// in the future (the clock was set back).
    /// </summary>
    public static bool IsDue(UpdateState state, DateTimeOffset now)
        => state.LastCheck is not { } last || now - last >= Interval || last > now;

    /// <summary>
    /// The version of a release tag: "v0.1.20" or "0.1.20" gives 0.1.20, "v1.0" gives 1.0.0.
    /// Anything else, a pre-release suffix included, gives null.
    /// </summary>
    public static Version? ParseTag(string? tag)
    {
        var text = tag?.Trim().TrimStart('v', 'V');
        if (string.IsNullOrEmpty(text) || text.Count(c => c == '.') is < 1 or > 2
            || !Version.TryParse(text, out var version))
        {
            return null;
        }

        return Normalize(version);
    }

    /// <summary>A version as major.minor.build, so 0.1.19 and 0.1.19.0 compare equal.</summary>
    public static Version Normalize(Version version)
        => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    /// <summary>
    /// Reads GitHub's answer for the latest release. Null when it is not JSON, is a
    /// pre-release or draft, has a tag that is no version, or links anywhere but HCalc's
    /// own release pages.
    /// </summary>
    public static AvailableUpdate? ParseLatestRelease(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || IsTrue(root, "draft") || IsTrue(root, "prerelease")
                || !root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("html_url", out var url) || url.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var version = ParseTag(tag.GetString());
            var link = url.GetString();
            if (version is null || link is null || !link.StartsWith(ReleasePages, StringComparison.Ordinal))
            {
                return null;
            }

            return new AvailableUpdate(version.ToString(), link);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The newer release to show, or null. The banner leaves out a version the owner closed;
    /// Settings › About shows it all the same.
    /// </summary>
    public static AvailableUpdate? ToShow(UpdateState state, Version current, bool forBanner)
    {
        var latest = ParseTag(state.LatestVersion);
        if (latest is null || state.LatestUrl is null || latest <= Normalize(current))
        {
            return null;
        }

        if (forBanner && ParseTag(state.DismissedVersion) is { } dismissed && dismissed >= latest)
        {
            return null;
        }

        return new AvailableUpdate(latest.ToString(), state.LatestUrl);
    }

    /// <summary>
    /// The line under "Check for updates" in Settings: what the last check found and when.
    /// <paramref name="failed"/> is true when the check just asked for could not get an answer.
    /// </summary>
    public static string Describe(UpdateState state, Version current, DateTimeOffset now, bool failed, IFormatProvider? culture = null)
    {
        if (failed)
        {
            return "Could not reach GitHub. Try again later.";
        }

        if (state.LastCheck is not { } last)
        {
            return "Not checked yet.";
        }

        var when = When(last.ToOffset(now.Offset), now, culture);
        return ToShow(state, current, forBanner: false) is { } update
            ? $"HCalc {update.Version} is available. Checked {when}."
            : $"Up to date. Checked {when}.";
    }

    /// <summary>"today at 18:20", "yesterday at 09:05" or "on 7 Dec at 18:20".</summary>
    private static string When(DateTimeOffset at, DateTimeOffset now, IFormatProvider? culture)
    {
        var time = at.ToString("HH:mm", culture);
        var days = (now.Date - at.Date).Days;
        return days switch
        {
            0 => $"today at {time}",
            1 => $"yesterday at {time}",
            _ => $"on {at.ToString("d MMM", culture)} at {time}",
        };
    }

    private static bool IsTrue(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
