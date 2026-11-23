using System.Text;
using System.Text.Json;
using Any360Launcher.Core;
using Microsoft.Extensions.DependencyInjection;
using NetVue.Engine;
using Screenshots;

namespace Any360Launcher.Tests;

/// <summary>
/// Screenshots: where a title's user data is on every system (GameManifest.ResolveTitleUserData), the images of it the
/// core serves (user-image), the module's list and its file manager command.
/// </summary>
public sealed class ScreenshotsTests
{
    private sealed class Games(params GameManifest[] games) : IGameSource
    {
        public IEnumerable<GameManifest> Load() => games;
    }

    /// <summary>A game whose user data is <c>folder/user_data</c>, with screenshots written at the given times.</summary>
    private static (GameManifest Game, string Shots) Game(params (string Name, DateTime When)[] files)
    {
        var folder = TestEnvironment.NewFolder("shots");
        var game = TestEnvironment.Manifest("demo", "Demo", folder: folder) with { UserData = "user_data" };
        var shots = Path.Combine(folder, "user_data", ScreenshotService.FolderName);
        Directory.CreateDirectory(shots);
        foreach (var (name, when) in files)
        {
            var path = Path.Combine(shots, name);
            File.WriteAllBytes(path, [0x89, 0x50, 0x4E, 0x47]);
            File.SetLastWriteTimeUtc(path, when);
        }

        return (game, shots);
    }

    private static ScreenshotService Service(GameManifest game)
    {
        File.Delete(LauncherPaths.OptionsFile);
        var services = new ServiceCollection();
        var options = new OptionsStore();
        services.AddSingleton(options);
        services.AddSingleton<IGameSource>(new Games(game));
        services.AddSingleton(new LauncherCore.GameRunnerHolder(options));
        var service = new ScreenshotService();
        service.Use(services.BuildServiceProvider());
        return service;
    }

    [Fact]
    public void Title_user_data_is_the_manifest_s_then_the_argument_then_the_runtime_s_default()
    {
        var folder = TestEnvironment.NewFolder("game");
        Assert.Equal(Path.Combine(folder, "ud"), (TestEnvironment.Manifest(folder: folder) with { UserData = "ud" }).ResolveTitleUserData());

        var argument = TestEnvironment.Manifest(folder: folder, arguments: ["--user_data_root={folder}/user_data"]);
        Assert.Equal(Path.GetFullPath(Path.Combine(folder, "user_data")), argument.ResolveTitleUserData());

        // Without either: the runtime's user folder and the executable's name, as ReXGlue does.
        var bare = TestEnvironment.Manifest(folder: folder, executable: "build/tdu.exe");
        Assert.Equal(Path.Combine("/home/p/.local/share", "tdu"), bare.ResolveTitleUserData(() => "/home/p/.local/share"));
        Assert.Null(bare.ResolveTitleUserData(() => ""));
        Assert.Null(TestEnvironment.Manifest(folder: folder).ResolveTitleUserData(() => "/x"));
    }

    [Fact]
    public void The_runtime_s_user_folders_are_documents_then_local_app_data_on_windows_and_xdg_data_home_elsewhere()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal([Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)], GameManifest.RuntimeUserFolders());
            return;
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        try
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", "/data/home");
            Assert.Equal(["/data/home"], GameManifest.RuntimeUserFolders());
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", null);
            Assert.Equal([Path.Combine(Environment.GetEnvironmentVariable("HOME")!, ".local", "share")], GameManifest.RuntimeUserFolders());
        }
        finally
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", xdg);
        }
    }

    [Fact]
    public void Without_a_folder_given_the_runtime_s_default_is_the_one_that_exists()
    {
        // The real folders: a title whose data is only under the second one (the local app data on Windows) is found there.
        var folders = GameManifest.RuntimeUserFolders();
        var name = "any360-test-" + Guid.NewGuid().ToString("N")[..8];
        var game = TestEnvironment.Manifest(folder: TestEnvironment.NewFolder(), executable: name + ".exe");
        Assert.Equal(Path.Combine(folders[0], name), game.ResolveTitleUserData()); // none yet: the first
        if (folders.Count > 1)
        {
            var second = Directory.CreateDirectory(Path.Combine(folders[1], name)).FullName;
            try
            {
                Assert.Equal(second, game.ResolveTitleUserData());
            }
            finally
            {
                Directory.Delete(second);
            }
        }
    }

    [Fact]
    public void User_data_images_stay_inside_the_user_data_folder()
    {
        var (game, shots) = Game(("any360_1.png", DateTime.UtcNow));
        File.WriteAllText(Path.Combine(shots, "notes.txt"), "x");
        Assert.Equal(Path.Combine(shots, "any360_1.png"), game.UserDataImage("screenshots/any360_1.png"));
        Assert.Null(game.UserDataImage("screenshots/notes.txt"));
        Assert.Null(game.UserDataImage("screenshots/missing.png"));
        Assert.Null(game.UserDataImage("../../outside.png"));
        Assert.Null(game.UserDataImage("https://x/a.png"));
        Assert.Null(TestEnvironment.Manifest(folder: TestEnvironment.NewFolder()).UserDataImage("a.png", () => ""));
    }

    [Fact]
    public void The_list_is_the_screenshots_newest_first_with_their_dated_urls()
    {
        var (game, shots) = Game(
            ("any360_1.png", new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc)),
            ("any360_3.png", new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc)),
            ("any360_2.jpg", new DateTime(2026, 11, 21, 10, 0, 0, DateTimeKind.Utc)));
        File.WriteAllText(Path.Combine(shots, "any360_4.a360cap"), "not an image");
        var service = Service(game);

        var list = service.List("demo");
        Assert.Equal(["any360_3.png", "any360_2.jpg", "any360_1.png"], list.Items.Select(i => i.Name));
        Assert.Equal(shots, list.Folder);
        var newest = list.Items[0];
        Assert.StartsWith("/api/launcher/user-image?id=demo&path=screenshots%2Fany360_3.png&v=", newest.Url);
        Assert.Equal(new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc), DateTime.Parse(newest.TakenAt).ToUniversalTime());
        Assert.Equal(4, newest.Bytes);

        var view = new Dictionary<string, object?>();
        service.Describe(game, view);
        Assert.Equal(3, view["screenshots"]);

        Assert.Empty(service.List("unknown").Items);
        Assert.Null(service.List("unknown").Folder);
    }

    [Fact]
    public void A_game_without_screenshots_has_an_empty_list_and_no_count()
    {
        var folder = TestEnvironment.NewFolder("empty");
        var game = TestEnvironment.Manifest("demo", "Demo", folder: folder) with { UserData = "user_data" };
        var service = Service(game);
        var list = service.List("demo");
        Assert.Empty(list.Items);
        Assert.Equal(Path.Combine(folder, "user_data", "screenshots"), list.Folder); // where they will go
        var view = new Dictionary<string, object?>();
        service.Describe(game, view);
        Assert.False(view.ContainsKey("screenshots"));
        Assert.False(service.Open("unknown").Ok);
    }

    [Fact]
    public void The_file_manager_is_this_system_s()
    {
        var (file, arguments) = SystemShell.OpenFolderCommand("/games/demo/user_data/screenshots");
        var expected = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
        Assert.Equal(expected, file);
        Assert.Equal(["/games/demo/user_data/screenshots"], arguments);
    }

    [Fact]
    public async Task The_core_serves_a_screenshot_and_refuses_anything_else()
    {
        var (game, shots) = Game(("any360_1.png", DateTime.UtcNow));
        var root = TestEnvironment.NewFolder("route");
        Directory.CreateDirectory(Path.Combine(root, "games"));
        File.WriteAllText(Path.Combine(root, "games", "demo.json"), JsonSerializer.Serialize(new
        {
            id = "demo", title = "Demo", executable = "x.exe", userData = Path.Combine(Path.GetDirectoryName(shots)!),
        }));
        File.Delete(LauncherPaths.OptionsFile);
        var engine = new NetVueEngine(new NetVueEngineOptions
        {
            ContentRoot = root,
            PluginSource = NetVuePluginSource.Static,
            StaticPlugins = [],
            ConfigureServices = services => LauncherCore.AddServices(services, root),
            ConfigureRoutes = LauncherCore.MapRoutes,
        });
        engine.Start();
        await engine.Composition.WaitAsync(TimeSpan.FromSeconds(10));

        async Task<NetVueResponse?> Get(string query) => await engine.HandleAsync(new NetVueRequest
        {
            Method = "GET", Path = "/api/launcher/user-image", Query = NetVueRequest.ParseQuery(query), BodyUtf8 = default,
        });

        var image = await Get("id=demo&path=screenshots/any360_1.png");
        Assert.NotNull(image);
        Assert.Equal(200, image.StatusCode);
        Assert.Equal("image/png", image.ContentType);
        Assert.Equal(4, image.Body.Length);
        Assert.Equal(404, (await Get("id=demo&path=../demo.json"))!.StatusCode);
        Assert.Equal(404, (await Get("id=nope&path=screenshots/any360_1.png"))!.StatusCode);
    }
}
