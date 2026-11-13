using System.Net;
using System.Text;
using Any360Launcher.Core;
using GitHubUpdates;
using Library;
using Playtime;

namespace Any360Launcher.Tests;

public sealed class LibraryFoldersTests
{
    [Fact]
    public void Reads_the_default_library_folder_and_every_ANY360_LIBRARY_folder()
    {
        var defaultFolder = Path.Combine(LauncherPaths.DataRoot, "library");
        Directory.CreateDirectory(defaultFolder);
        TestEnvironment.WriteManifest(defaultFolder, """{ "id": "home", "title": "Home" }""", "home-test.json");
        var extraA = TestEnvironment.WriteManifest(TestEnvironment.NewFolder(), """{ "id": "extra-a", "title": "A" }""");
        var extraB = TestEnvironment.WriteManifest(TestEnvironment.NewFolder(), """{ "id": "extra-b", "title": "B" }""");

        Environment.SetEnvironmentVariable("ANY360_LIBRARY", $"{extraA}{Path.PathSeparator} {extraB} ");
        try
        {
            var ids = new LibraryFolders().Load().Select(g => g.Id).ToList();
            Assert.Contains("home", ids);
            Assert.Contains("extra-a", ids);
            Assert.Contains("extra-b", ids);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_LIBRARY", null);
            File.Delete(Path.Combine(defaultFolder, "home-test.json"));
        }
    }
}

public sealed class PlaytimeStoreTests
{
    public PlaytimeStoreTests()
    {
        File.Delete(Path.Combine(LauncherPaths.DataRoot, "playtime.json"));
    }

    [Fact]
    public void A_game_never_played_shows_zero_and_no_last_session()
    {
        var view = new Dictionary<string, object?>();
        new PlaytimeStore().Describe(TestEnvironment.Manifest("new"), view);
        Assert.Equal(0, view["playtimeMinutes"]);
        Assert.Null(view["lastPlayed"]);
    }

    [Fact]
    public void Sessions_add_up_and_survive_a_restart()
    {
        var game = TestEnvironment.Manifest("played");
        var store = new PlaytimeStore();
        store.Started(game);
        store.Ended(game, TimeSpan.FromSeconds(90));
        store.Ended(game, TimeSpan.FromMinutes(2));

        var view = new Dictionary<string, object?>();
        new PlaytimeStore().Describe(game, view); // a new store reads the file
        Assert.Equal(3, view["playtimeMinutes"]);
        Assert.True(DateTimeOffset.Parse((string)view["lastPlayed"]!) > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public void Games_are_counted_separately_and_ids_ignore_case()
    {
        var store = new PlaytimeStore();
        store.Ended(TestEnvironment.Manifest("one"), TimeSpan.FromMinutes(5));
        store.Ended(TestEnvironment.Manifest("ONE"), TimeSpan.FromMinutes(5));
        store.Ended(TestEnvironment.Manifest("two"), TimeSpan.FromMinutes(1));

        var one = new Dictionary<string, object?>();
        var two = new Dictionary<string, object?>();
        store.Describe(TestEnvironment.Manifest("one"), one);
        store.Describe(TestEnvironment.Manifest("two"), two);
        Assert.Equal(10, one["playtimeMinutes"]);
        Assert.Equal(1, two["playtimeMinutes"]);
    }
}

public sealed class GitHubReleasesTests
{
    private sealed class FakeGitHub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private sealed class Offline : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host");
    }

    private const string Releases = """
        [
          { "tag_name": "v0.4.2", "name": "Ombres natives", "published_at": "2026-11-11T10:00:00Z",
            "html_url": "https://github.com/o/r/releases/v0.4.2",
            "body": "## Notes\n- Ombres **40 %** plus rapides\n- Voir [la PR](https://github.com/o/r/pull/1)\n" },
          { "tag_name": "v0.4.1", "name": "", "published_at": "2026-11-02T10:00:00Z",
            "html_url": "https://github.com/o/r/releases/v0.4.1", "body": "Première ligne\nSeconde ligne" }
        ]
        """;

    [Fact]
    public async Task Parses_releases_newest_first_with_plain_text_notes()
    {
        var github = new FakeGitHub(HttpStatusCode.OK, Releases);
        var releases = await new GitHubReleases(github).ForAsync("o/r", installedVersion: null);

        Assert.Equal("https://api.github.com/repos/o/r/releases?per_page=20", github.LastUri!.ToString());
        Assert.Equal(["v0.4.2", "v0.4.1"], releases.Select(r => r.Version));
        Assert.Equal("Ombres natives", releases[0].Title);
        Assert.Equal("v0.4.1", releases[1].Title); // no name: the tag
        Assert.Equal(["Ombres 40 % plus rapides", "Voir la PR"], releases[0].Notes);
        Assert.Equal(["Première ligne", "Seconde ligne"], releases[1].Notes);
        Assert.Contains("2026", releases[0].Date);
    }

    [Theory]
    [InlineData("0.4.2")]
    [InlineData("v0.4.2")]
    public async Task Marks_the_installed_version_with_or_without_v(string installed)
    {
        var releases = await new GitHubReleases(new FakeGitHub(HttpStatusCode.OK, Releases)).ForAsync("o/r", installed);
        Assert.Equal([true, false], releases.Select(r => r.Current));
    }

    [Fact]
    public async Task A_private_repository_or_an_outage_answers_an_empty_history()
    {
        Assert.Empty(await new GitHubReleases(new FakeGitHub(HttpStatusCode.NotFound, "{}")).ForAsync("o/private", null));
        Assert.Empty(await new GitHubReleases(new Offline()).ForAsync("o/r", null));
    }

    [Fact]
    public async Task Results_are_cached_per_repository()
    {
        var github = new FakeGitHub(HttpStatusCode.OK, Releases);
        var releases = new GitHubReleases(github);
        await releases.ForAsync("o/r", null);
        await releases.ForAsync("o/r", "0.4.1");
        await releases.ForAsync("o/other", null);
        Assert.Equal(2, github.Calls);
    }

    [Theory]
    [InlineData("[texte](https://x)", "texte")]
    [InlineData("**gras** et `code`", "gras et code")]
    [InlineData("  rien  ", "rien")]
    public void Markdown_is_reduced_to_its_text(string markdown, string text)
    {
        Assert.Equal(text, GitHubReleases.PlainText(markdown));
    }
}
