using Any360Launcher.Core;
using Microsoft.Extensions.DependencyInjection;
using NetVue.Engine;

namespace Any360Launcher.Tests;

public sealed class ArtworkTests
{
    private static GameManifest WithArt(string folder, string? cover, string? hero = null) =>
        TestEnvironment.Manifest("art", "Art", folder: folder) with { Cover = cover, Hero = hero };

    private static string FolderWithImage(string relative = "art/cover.png")
    {
        var folder = TestEnvironment.NewFolder("game");
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [0x89, (byte)'P', (byte)'N', (byte)'G']);
        return folder;
    }

    [Fact]
    public void Manifests_read_cover_and_hero()
    {
        var folder = TestEnvironment.WriteManifest(TestEnvironment.NewFolder(), """{ "id": "a", "title": "A", "cover": "c.png", "hero": "https://x/h.jpg" }""");
        var game = Assert.Single(ManifestFolder.Read(folder));
        Assert.Equal("c.png", game.Cover);
        Assert.Equal("https://x/h.jpg", game.Hero);
    }

    [Fact]
    public void A_local_image_inside_the_game_folder_is_served()
    {
        var folder = FolderWithImage();
        Assert.Equal(Path.Combine(folder, "art", "cover.png"), WithArt(folder, "art/cover.png").LocalImage("cover"));
    }

    [Theory]
    [InlineData("../outside.png")]            // leaves the game's folder
    [InlineData("art/missing.png")]           // no such file
    [InlineData("art/notes.txt")]             // not an image
    [InlineData("https://example.com/c.png")] // remote: not a local file
    [InlineData("")]
    public void Anything_else_is_never_served(string value)
    {
        var folder = FolderWithImage();
        File.WriteAllText(Path.Combine(folder, "art", "notes.txt"), "secret");
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(folder)!, "outside.png"), [1]);
        Assert.Null(WithArt(folder, value).LocalImage("cover"));
    }

    [Fact]
    public void Only_cover_and_hero_are_artwork()
    {
        var folder = FolderWithImage();
        Assert.Null(WithArt(folder, "art/cover.png").LocalImage("../cover"));
        Assert.Null(WithArt(folder, "art/cover.png").LocalImage("hero"));
    }

    [Fact]
    public void Remote_images_must_be_https()
    {
        Assert.Equal("https://cdn.example/c.png", WithArt("", "https://cdn.example/c.png").RemoteImage("cover"));
        Assert.Null(WithArt("", "http://cdn.example/c.png").RemoteImage("cover"));
        Assert.Null(WithArt("", "art/c.png").RemoteImage("cover"));
    }

    [Fact]
    public void Views_carry_artwork_urls_only_when_there_is_artwork()
    {
        var folder = FolderWithImage();
        var runner = new GameRunner(new ServiceCollection().BuildServiceProvider(), new OptionsStore());

        var view = runner.View(WithArt(folder, "art/cover.png", "https://cdn.example/h.jpg"));
        Assert.StartsWith("/api/launcher/art?id=art&kind=cover&v=", (string)view["coverUrl"]!);
        Assert.Equal("https://cdn.example/h.jpg", view["heroUrl"]);

        var bare = runner.View(TestEnvironment.Manifest("bare"));
        Assert.Null(bare["coverUrl"]);
        Assert.Null(bare["heroUrl"]);
        Assert.Null(bare["iconUrl"]);
    }

    [Fact]
    public void The_icon_read_from_the_disc_is_in_the_view()
    {
        var folder = FolderWithImage();
        var runner = new GameRunner(new ServiceCollection().BuildServiceProvider(), new OptionsStore());
        var game = WithArt(folder, "art/cover.png");
        Assert.Null(game.TitleIcon());
        Assert.Null(runner.View(game)["iconUrl"]);

        Directory.CreateDirectory(Path.Combine(folder, "icons"));
        File.Copy(Path.Combine(folder, "art", "cover.png"), Path.Combine(folder, "icons", "title.png"));
        Assert.Equal(Path.Combine(folder, "icons", "title.png"), game.TitleIcon());
        Assert.StartsWith("/api/launcher/asset?id=art&path=icons%2Ftitle.png&v=", (string)runner.View(game)["iconUrl"]!);
    }

    [Fact]
    public async Task The_art_route_answers_the_image_or_404()
    {
        var app = TestEnvironment.NewFolder("app");
        var games = Path.Combine(app, "games");
        Directory.CreateDirectory(Path.Combine(games, "art"));
        File.WriteAllBytes(Path.Combine(games, "art", "cover.png"), [1, 2, 3]);
        TestEnvironment.WriteManifest(games, """{ "id": "solo", "title": "Solo", "cover": "art/cover.png" }""");

        var engine = new NetVueEngine(new NetVueEngineOptions
        {
            ContentRoot = app,
            PluginSource = NetVuePluginSource.Static,
            StaticPlugins = [],
            ConfigureServices = s => LauncherCore.AddServices(s, app),
            ConfigureRoutes = LauncherCore.MapRoutes,
        });
        engine.Start();
        await engine.Composition.WaitAsync(TimeSpan.FromSeconds(10));

        async Task<NetVueResponse> Get(string query) =>
            (await engine.HandleAsync(new NetVueRequest { Method = "GET", Path = "/api/launcher/art", Query = NetVueRequest.ParseQuery(query) }))!;

        var image = await Get("id=solo&kind=cover");
        Assert.Equal(200, image.StatusCode);
        Assert.Equal("image/png", image.ContentType);
        Assert.Equal([1, 2, 3], image.Body.ToArray());
        Assert.Contains("immutable", image.Headers!["Cache-Control"]);

        Assert.Equal(404, (await Get("id=solo&kind=hero")).StatusCode);
        Assert.Equal(404, (await Get("id=nope&kind=cover")).StatusCode);
        Assert.Equal(404, (await Get("id=solo")).StatusCode);
    }
}
