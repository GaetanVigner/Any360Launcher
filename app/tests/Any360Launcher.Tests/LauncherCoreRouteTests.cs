using System.Text;
using System.Text.Json;
using Any360Launcher.Core;
using NetVue.Engine;

namespace Any360Launcher.Tests;

/// <summary>The core's HTTP surface, through the real NetVue engine (no transport).</summary>
public sealed class LauncherCoreRouteTests
{
    private static async Task<NetVueEngine> StartAsync(string contentRoot)
    {
        File.Delete(LauncherPaths.OptionsFile);
        var engine = new NetVueEngine(new NetVueEngineOptions
        {
            ContentRoot = contentRoot,
            PluginSource = NetVuePluginSource.Static,
            StaticPlugins = [],
            ConfigureServices = services => LauncherCore.AddServices(services, contentRoot),
            ConfigureRoutes = LauncherCore.MapRoutes,
        });
        engine.Start();
        await engine.Composition.WaitAsync(TimeSpan.FromSeconds(10));
        return engine;
    }

    private static async Task<JsonElement> Call(NetVueEngine engine, string method, string path, string? query = null, string? body = null)
    {
        var response = await engine.HandleAsync(new NetVueRequest
        {
            Method = method,
            Path = path,
            Query = NetVueRequest.ParseQuery(query),
            BodyUtf8 = body is null ? default : Encoding.UTF8.GetBytes(body),
        });
        Assert.NotNull(response);
        Assert.Equal(200, response.StatusCode);
        return JsonDocument.Parse(response.Body).RootElement.Clone();
    }

    private static string AppWithOneGame()
    {
        var app = TestEnvironment.NewFolder("app");
        var games = Directory.CreateDirectory(Path.Combine(app, "games")).FullName;
        var (exe, _) = TestEnvironment.QuickExit;
        TestEnvironment.WriteManifest(games, JsonSerializer.Serialize(new
        {
            id = "solo",
            title = "Solo",
            executable = exe,
            arguments = new[] { "--base" },
            options = new[] { new { key = "fpsLimit", argument = "--fps={value}" } },
        }));
        return app;
    }

    [Fact]
    public async Task Games_lists_the_bundled_game_with_its_core_fields()
    {
        var engine = await StartAsync(AppWithOneGame());
        var game = Assert.Single((await Call(engine, "GET", "/api/launcher/games")).EnumerateArray());

        Assert.Equal("solo", game.GetProperty("id").GetString());
        Assert.Equal("installed", game.GetProperty("state").GetString());
        Assert.False(game.TryGetProperty("playtimeMinutes", out _)); // no Playtime module here
    }

    [Fact]
    public async Task Options_round_trip_and_show_up_in_the_command_line()
    {
        var engine = await StartAsync(AppWithOneGame());

        var set = await Call(engine, "POST", "/api/launcher/options", body: """{"game":"solo","key":"fpsLimit","value":"30"}""");
        Assert.True(set.GetProperty("started").GetBoolean());

        var options = await Call(engine, "GET", "/api/launcher/options", "game=solo");
        // No "features" list: every feature but the ones a build must be listed for.
        var features = options.GetProperty("features").EnumerateArray().Select(f => f.GetString()).ToList();
        Assert.True(features.Contains("fsr") && !features.Contains("guestMsaaOneSample"));
        Assert.Contains("frameRate", features);  // by its own argument
        Assert.Equal("30", options.GetProperty("overrides").GetProperty("fpsLimit").GetString());
        Assert.Equal("-1", options.GetProperty("global").GetProperty("fpsLimit").GetString());
        Assert.Equal(["--base", "--fps=30"], options.GetProperty("arguments").EnumerateArray().Select(a => a.GetString()));

        await Call(engine, "POST", "/api/launcher/options", body: """{"game":"solo","key":"fpsLimit","value":null}""");
        var reset = await Call(engine, "GET", "/api/launcher/options", "game=solo");
        Assert.False(reset.GetProperty("overrides").TryGetProperty("fpsLimit", out _));
    }

    [Fact]
    public async Task Bad_requests_answer_an_error_instead_of_throwing()
    {
        var engine = await StartAsync(AppWithOneGame());

        Assert.False((await Call(engine, "POST", "/api/launcher/launch", body: "{}")).GetProperty("started").GetBoolean());
        Assert.False((await Call(engine, "POST", "/api/launcher/launch", body: "garbage")).GetProperty("started").GetBoolean());
        Assert.StartsWith("Jeu inconnu", (await Call(engine, "POST", "/api/launcher/launch", body: """{"id":"nope"}""")).GetProperty("error").GetString());
        Assert.False((await Call(engine, "POST", "/api/launcher/options", body: """{"key":""}""")).GetProperty("started").GetBoolean());
    }

    [Fact]
    public async Task Launch_through_the_route_starts_the_game()
    {
        var engine = await StartAsync(AppWithOneGame());
        var result = await Call(engine, "POST", "/api/launcher/launch", body: """{"id":"solo"}""");
        Assert.True(result.GetProperty("started").GetBoolean());
    }
}
