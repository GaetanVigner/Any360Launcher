using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GitHubUpdates;

/// <summary>One release as the client's update history shows it — the shape of @any360/ui's Release.</summary>
public sealed record ReleaseView(string Version, string Date, string Title, List<string> Notes, string? Url, bool Current);

/// <summary>
/// A game's update history: its repository's GitHub releases. Anonymous
/// requests (60 per hour per IP), so results are cached for 30 minutes, and
/// a failure — offline, rate limit, private repository — answers an empty
/// list rather than an error: the history is a bonus, never a blocker.
///
/// Parsed with JsonDocument rather than a typed model: only five fields are
/// read, and it keeps this AOT-safe without a serializer context.
/// </summary>
public sealed class GitHubReleases
{
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, List<ReleaseView> Releases)> _cache = new();

    public GitHubReleases() : this(null) { }

    /// <summary>With a handler of your own — tests answer GitHub's API without the network.</summary>
    public GitHubReleases(HttpMessageHandler? handler)
    {
        _http = CreateClient(handler);
    }

    public async Task<List<ReleaseView>> ForAsync(string repo, string? installedVersion)
    {
        if (_cache.TryGetValue(repo, out var cached) && DateTimeOffset.UtcNow - cached.At < TimeSpan.FromMinutes(30))
        {
            return Mark(cached.Releases, installedVersion);
        }

        List<ReleaseView> releases = [];
        try
        {
            using var response = await _http.GetAsync($"repos/{repo}/releases?per_page=20").ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync().ConfigureAwait(false));
                foreach (var item in document.RootElement.EnumerateArray())
                {
                    var tag = item.GetProperty("tag_name").GetString() ?? "";
                    var name = item.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } s ? s : tag;
                    var body = item.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                    var date = item.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String
                        ? p.GetDateTimeOffset().ToString("d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"))
                        : "";
                    releases.Add(new ReleaseView(tag, date, name, Bullets(body), item.GetProperty("html_url").GetString(), false));
                }
            }
            else
            {
                Console.Error.WriteLine($"[github] {repo}: HTTP {(int)response.StatusCode}");
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[github] {repo}: {e.Message}");
        }

        _cache[repo] = (DateTimeOffset.UtcNow, releases);
        return Mark(releases, installedVersion);
    }

    private static List<ReleaseView> Mark(List<ReleaseView> releases, string? installed) =>
        [.. releases.Select(r => r with
        {
            Current = installed is not null && string.Equals(r.Version.TrimStart('v'), installed.TrimStart('v'), StringComparison.OrdinalIgnoreCase),
        })];

    /// <summary>The release notes' bullet lines, or its first lines when it has none.</summary>
    internal static List<string> Bullets(string body)
    {
        var lines = body.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var bullets = lines.Where(l => l.StartsWith("- ") || l.StartsWith("* ")).Select(l => l[2..].Trim()).ToList();
        return [.. (bullets.Count > 0 ? bullets : lines.Where(l => !l.StartsWith('#'))).Take(5).Select(PlainText)];
    }

    /// <summary>Markdown links, emphasis and code reduced to their text: the history shows prose, not markup.</summary>
    internal static string PlainText(string markdown)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(markdown, @"\[([^\]]*)\]\([^)]*\)", "$1");
        return text.Replace("**", "").Replace("`", "").Trim();
    }

    private static HttpClient CreateClient(HttpMessageHandler? handler)
    {
        var client = new HttpClient(handler ?? new HttpClientHandler()) { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Any360Launcher", "0.1"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }
}
