using System;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TS3PackageFusion;

public static class AppUpdateChecker
{
    public const string ReleasesUrl = "https://github.com/VHSMODDING/TS3-Package-Fusion/releases/latest";
    private const string ApiUrl = "https://api.github.com/repos/VHSMODDING/TS3-Package-Fusion/releases/latest";
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TS3PackageFusion/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static bool IsNewer(string tag, Version current)
    {
        var value = tag.Trim();
        if (value.StartsWith('v') || value.StartsWith('V')) value = value[1..];
        if (!Version.TryParse(value, out var latest) || latest.Major < 0 || latest.Minor < 0) return false;
        var currentNormalized = new Version(current.Major, current.Minor, Math.Max(current.Build, 0), Math.Max(current.Revision, 0));
        var latestNormalized = new Version(latest.Major, latest.Minor, Math.Max(latest.Build, 0), Math.Max(latest.Revision, 0));
        return latestNormalized > currentNormalized;
    }

    public static async Task<string?> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Client.GetAsync(ApiUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        if (!json.RootElement.TryGetProperty("tag_name", out var tagElement) || tagElement.ValueKind != JsonValueKind.String)
            throw new InvalidOperationException("Invalid release response.");
        var tag = tagElement.GetString();
        if (string.IsNullOrWhiteSpace(tag)) throw new InvalidOperationException("Invalid release tag.");
        var current = typeof(AppUpdateChecker).Assembly.GetName().Version ?? new Version(0, 0);
        return IsNewer(tag, current) ? tag : null;
    }
}
