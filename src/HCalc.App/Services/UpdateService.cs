using System.Net.Http;
using System.Reflection;
using HCalc.Core;

namespace HCalc.App.Services;

/// <summary>
/// Asks GitHub for HCalc's latest release (§14). The request carries no account and nothing
/// about the owner or the tapes; any failure (offline, GitHub down, a strange answer) is
/// silent, and the next start tries again.
/// </summary>
public static class UpdateService
{
    /// <summary>The version of this HCalc, as major.minor.build.</summary>
    public static Version CurrentVersion { get; } =
        UpdateCheck.Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 0));

    /// <summary>The latest release GitHub reports, or null when there is no usable answer.</summary>
    public static async Task<AvailableUpdate?> FetchLatestAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            using var request = new HttpRequestMessage(HttpMethod.Get, UpdateCheck.LatestReleaseApi);

            // GitHub asks every caller to name itself; a generic name, nothing more
            request.Headers.UserAgent.ParseAdd("HCalc-update-check");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await client.SendAsync(request).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return UpdateCheck.ParseLatestRelease(json);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
