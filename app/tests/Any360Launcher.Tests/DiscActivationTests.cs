using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Any360Launcher.Core;
using NetVue.Engine;

namespace Any360Launcher.Tests;

/// <summary>
/// Activating a game with its disc from the core: a manifest with "disc" (the
/// standalone launcher's one game), DiscInstaller, the activate/jobs routes,
/// and placeholders resolved at launch so the unpacked game can move.
/// </summary>
public sealed class DiscActivationTests
{
    private static readonly byte[] Xex = StoreSpaTests.Xex(StoreSpaTests.DemoSpa());
    private static readonly string XexSha = Convert.ToHexString(SHA256.HashData(Xex));
    private static DiscSpec Spec => new(XexSha, Xex.Length, null);

    private static string Iso(byte[]? xex = null, string xexName = "default.xex")
    {
        var files = new Dictionary<string, byte[]> { [xexName] = xex ?? Xex, ["data/level1.pak"] = [1, 2, 3, 4], ["$SystemUpdate/su.bin"] = [5] };
        var path = Path.Combine(TestEnvironment.NewFolder("iso"), "disc.iso");
        File.WriteAllBytes(path, DiscImage.Build(files));
        return path;
    }

    /// <summary>A standalone launcher's folder: games/demo/ is a title bundle whose build is a quick-exit shell.</summary>
    private static string StandaloneRoot()
    {
        var root = TestEnvironment.NewFolder("standalone");
        var bundle = Directory.CreateDirectory(Path.Combine(root, "games", "demo")).FullName;
        var (exe, args) = TestEnvironment.QuickExit;
        var manifest = new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["title"] = "Demo",
            ["executable"] = exe,
            ["arguments"] = args.Concat(["--game_data_root={game}", "--user_data_root={userData}"]).ToList(),
            ["userData"] = "user_data",
            ["disc"] = new { xexSha256 = XexSha, xexSize = Xex.Length },
        };
        File.WriteAllText(Path.Combine(bundle, ManifestFolder.GameManifestFile), JsonSerializer.Serialize(manifest));
        // The port's own JSON files are not games.
        Directory.CreateDirectory(Path.Combine(bundle, "build"));
        File.WriteAllText(Path.Combine(bundle, "build", "settings.json"), """{"id":"stray","title":"Not a game"}""");
        return root;
    }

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

    private static async Task<JsonElement> WaitForJob(NetVueEngine engine, string id)
    {
        for (var i = 0; i < 200; i++)
        {
            var job = (await Call(engine, "GET", "/api/launcher/jobs")).EnumerateArray().Single(j => j.GetProperty("titleId").GetString() == id);
            if (job.GetProperty("status").GetString() != "running")
            {
                return job;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The activation did not end.");
    }

    [Fact]
    public async Task A_standalone_game_is_activated_with_its_disc_then_plays_and_can_move()
    {
        var root = StandaloneRoot();
        var engine = await StartAsync(root);

        var game = Assert.Single((await Call(engine, "GET", "/api/launcher/games")).EnumerateArray());
        Assert.Equal("needs-disc", game.GetProperty("state").GetString());

        var refused = await Call(engine, "POST", "/api/launcher/launch", body: """{"id":"demo"}""");
        Assert.False(refused.GetProperty("started").GetBoolean());
        Assert.Contains("disque", refused.GetProperty("error").GetString());

        var started = await Call(engine, "POST", "/api/launcher/activate", body: JsonSerializer.Serialize(new { id = "demo", path = Iso() }));
        Assert.True(started.GetProperty("started").GetBoolean());
        var job = await WaitForJob(engine, "demo");
        Assert.Equal("done", job.GetProperty("status").GetString());
        Assert.Contains("2 succès", job.GetProperty("message").GetString());

        var bundle = Path.Combine(root, "games", "demo");
        Assert.True(File.Exists(Path.Combine(bundle, "game", "data", "level1.pak")));
        Assert.False(Directory.Exists(Path.Combine(bundle, "game", "$SystemUpdate")));
        Assert.True(File.Exists(Path.Combine(bundle, "achievements.json")));
        game = Assert.Single((await Call(engine, "GET", "/api/launcher/games")).EnumerateArray());
        Assert.Equal("installed", game.GetProperty("state").GetString());

        var command = (await Call(engine, "GET", "/api/launcher/options", "game=demo")).GetProperty("arguments").EnumerateArray().Select(a => a.GetString()).ToList();
        Assert.Contains($"--game_data_root={Path.Combine(bundle, "game")}", command);
        Assert.Contains($"--user_data_root={Path.Combine(bundle, "user_data")}", command);
        Assert.True((await Call(engine, "POST", "/api/launcher/launch", body: """{"id":"demo"}""")).GetProperty("started").GetBoolean());

        // Unpacked elsewhere: the paths follow.
        var moved = TestEnvironment.NewFolder("moved");
        Directory.Delete(moved);
        Directory.Move(root, moved);
        var again = await StartAsync(moved);
        command = (await Call(again, "GET", "/api/launcher/options", "game=demo")).GetProperty("arguments").EnumerateArray().Select(a => a.GetString()).ToList();
        Assert.Contains($"--game_data_root={Path.Combine(moved, "games", "demo", "game")}", command);
        Assert.Equal("installed", Assert.Single((await Call(again, "GET", "/api/launcher/games")).EnumerateArray()).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Activation_requests_say_what_is_wrong()
    {
        var root = StandaloneRoot();
        File.WriteAllText(Path.Combine(root, "games", "plain.json"), """{"id":"plain","title":"Plain","executable":"x.exe"}""");
        var engine = await StartAsync(root);

        async Task<string?> Error(object body) =>
            (await Call(engine, "POST", "/api/launcher/activate", body: JsonSerializer.Serialize(body))).GetProperty("error").GetString();

        Assert.Contains("inconnu", await Error(new { id = "nope", path = "x" }));
        Assert.Contains("ne s'active pas", await Error(new { id = "plain", path = "x" }));
        Assert.Contains("Choisissez", await Error(new { id = "demo", path = " " }));

        // A wrong disc ends the job with the reason; nothing is copied.
        await Error(new { id = "demo", path = Iso(StoreSpaTests.Xex(StoreSpaTests.DemoSpa(), titleId: 0x11111111)) });
        var job = await WaitForJob(engine, "demo");
        Assert.Equal("error", job.GetProperty("status").GetString());
        Assert.Contains("pas la version", job.GetProperty("message").GetString());
        Assert.False(Directory.Exists(Path.Combine(root, "games", "demo", "game")));
        Assert.False((await Call(engine, "POST", "/api/launcher/cancel", body: """{"id":"demo"}""")).GetProperty("started").GetBoolean());
    }

    [Fact]
    public void Bundled_games_are_manifest_files_or_title_bundles_never_their_inner_json()
    {
        var root = StandaloneRoot();
        File.WriteAllText(Path.Combine(root, "games", "plain.json"), """{"id":"plain","title":"Plain","executable":"x.exe"}""");
        Directory.CreateDirectory(Path.Combine(root, "games", "demo", "game", "deep"));
        File.WriteAllText(Path.Combine(root, "games", "demo", "game", "deep", "x.json"), """{"id":"deep","title":"Deep"}""");
        var ids = new BundledGameSource(() => root).Load().Select(g => g.Id).Order().ToList();
        Assert.Equal(["demo", "plain"], ids);
        Assert.Empty(new BundledGameSource(() => TestEnvironment.NewFolder("empty")).Load());
    }

    [Fact]
    public void Placeholders_and_disc_state_come_from_the_manifest_folder()
    {
        var folder = TestEnvironment.NewFolder("manifest");
        var game = TestEnvironment.Manifest(folder: folder) with { UserData = "ud", Disc = Spec with { Folder = "disc" } };
        Assert.Equal(Path.Combine(folder, "disc"), game.ResolveGameFolder());
        Assert.Equal(Path.Combine(folder, "ud"), game.ResolveUserData());
        Assert.Equal($"{folder}|{Path.Combine(folder, "disc")}|{Path.Combine(folder, "ud")}", game.ExpandPlaceholders("{folder}|{game}|{userData}"));
        Assert.Equal("--plain", game.ExpandPlaceholders("--plain"));
        Assert.True(game.NeedsDisc());
        Directory.CreateDirectory(Path.Combine(folder, "disc"));
        File.WriteAllBytes(Path.Combine(folder, "disc", "default.xex"), [1]);
        Assert.False(game.NeedsDisc());

        // Without a disc or user data, those placeholders stay as they are.
        var plain = TestEnvironment.Manifest(folder: folder);
        Assert.Null(plain.ResolveGameFolder());
        Assert.False(plain.NeedsDisc());
        Assert.Equal("{game}/{userData}", plain.ExpandPlaceholders("{game}/{userData}"));
    }

    [Fact]
    public async Task The_disc_installer_writes_the_files_and_the_title_metadata_where_asked()
    {
        var target = TestEnvironment.NewFolder("target");
        var done = await DiscInstaller.ActivateAsync(Spec, Iso(), Path.Combine(target, "files"), Path.Combine(target, "meta"), new JobProgress(), CancellationToken.None);
        Assert.Equal(2, done.Files);
        Assert.Equal(2, done.Achievements);
        Assert.Equal("4D5307DC", done.Title.TitleId);
        Assert.True(File.Exists(Path.Combine(target, "files", "default.xex")));
        Assert.True(File.Exists(Path.Combine(target, "meta", "title.json")));
        Assert.Equal("Demo", DiscInstaller.Name(done.Title with { Names = [] }, "Demo"));

        var missing = Assert.Throws<InvalidOperationException>(() =>
            DiscInstaller.Activate(Spec, Path.Combine(target, "nothing.iso"), Path.Combine(target, "x"), target, new JobProgress(), CancellationToken.None));
        Assert.Contains("n'existe pas", missing.Message);
    }

    [Fact]
    public async Task An_upper_case_entry_xex_is_written_as_default_xex()
    {
        var target = TestEnvironment.NewFolder("upper");
        var files = Path.Combine(target, "files");
        var done = await DiscInstaller.ActivateAsync(Spec, Iso(xexName: "DEFAULT.XEX"), files, Path.Combine(target, "meta"), new JobProgress(), CancellationToken.None);
        Assert.Equal(2, done.Achievements);
        Assert.Equal(["data", "default.xex"], Directory.EnumerateFileSystemEntries(files).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(Xex, File.ReadAllBytes(Path.Combine(files, "default.xex")));
        Assert.True(File.Exists(Path.Combine(target, "meta", "title.json")));
    }

    [Fact]
    public void A_folder_holding_DEFAULT_XEX_holds_the_entry_xex()
    {
        var folder = TestEnvironment.NewFolder("entry");
        Assert.False(DiscSpec.HoldsEntryXex(folder));
        Assert.False(DiscSpec.HoldsEntryXex(Path.Combine(folder, "missing")));
        Directory.CreateDirectory(Path.Combine(folder, "default.xex.d"));
        Assert.False(DiscSpec.HoldsEntryXex(folder));
        File.WriteAllBytes(Path.Combine(folder, "DEFAULT.XEX"), [1]);
        Assert.True(DiscSpec.HoldsEntryXex(folder));
    }
}
