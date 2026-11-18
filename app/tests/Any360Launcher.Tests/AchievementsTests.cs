using Achievements;
using Any360Launcher.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Any360Launcher.Tests;

public sealed class AchievementsTests
{
    private const string List = """
        [
          { "id": 1, "name": "First", "description": "Do it", "lockedDescription": "Do it first", "gamerscore": 20, "secret": false, "icon": "icons/achievements/5.png" },
          { "id": 2, "name": "Hidden", "description": "The twist", "lockedDescription": "Secret achievement", "gamerscore": 30, "secret": true, "icon": "icons/achievements/6.png" },
          { "id": 3, "name": "Last", "description": "End", "lockedDescription": "", "gamerscore": 50, "secret": false, "icon": "icons/missing.png" }
        ]
        """;

    // 2024-01-01T00:00:00Z as a Windows FILETIME.
    private static readonly long Jan2024 = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();

    /// <summary>A bundle folder with achievements.json, two icons and a user data folder holding the unlocks.</summary>
    private static (GameManifest Game, string UserData) Bundle(string? unlocks, bool titleInManifest = true)
    {
        var folder = TestEnvironment.NewFolder("bundle");
        File.WriteAllText(Path.Combine(folder, "achievements.json"), List);
        Directory.CreateDirectory(Path.Combine(folder, "icons", "achievements"));
        File.WriteAllBytes(Path.Combine(folder, "icons", "achievements", "5.png"), [0x89, 0x50]);
        File.WriteAllBytes(Path.Combine(folder, "icons", "achievements", "6.png"), [0x89, 0x50]);
        if (!titleInManifest)
        {
            File.WriteAllText(Path.Combine(folder, "title.json"), """{ "titleId": "4D5307DC" }""");
        }

        var userData = Path.Combine(folder, "user_data");
        if (unlocks is not null)
        {
            Directory.CreateDirectory(Path.Combine(userData, "achievements"));
            File.WriteAllText(Path.Combine(userData, "achievements", "4D5307DC.toml"), unlocks);
        }

        var game = TestEnvironment.Manifest("demo", "Demo", folder: folder) with
        {
            TitleId = titleInManifest ? "4d5307dc" : null,
            UserData = "user_data",
        };
        return (game, userData);
    }

    private static AchievementService Service(GameManifest game)
    {
        File.Delete(LauncherPaths.OptionsFile);
        var services = new ServiceCollection();
        var options = new OptionsStore();
        services.AddSingleton(options);
        services.AddSingleton<IGameSource>(new OneGame(game));
        var holder = new LauncherCore.GameRunnerHolder(options);
        services.AddSingleton(holder);
        var provider = services.BuildServiceProvider();
        holder.For(provider);
        var service = new AchievementService();
        service.Use(provider);
        return service;
    }

    private sealed class OneGame(GameManifest game) : IGameSource
    {
        public IEnumerable<GameManifest> Load() => [game];
    }

    [Fact]
    public void The_runtime_unlock_file_is_read_with_dates()
    {
        var unlocks = AchievementService.ParseUnlocks($"""
            # Achievement unlock state - managed by ReXGlue runtime

            [unlocked.2]
            filetime = {Jan2024}

            [unlocked.40]
            filetime = nope

            [other.3]
            filetime = {Jan2024}
            """);

        Assert.Equal([2, 40], unlocks.Keys.Order());
        Assert.Equal("2024-01-01T00:00:00.0000000Z", unlocks[2]);
        Assert.Equal("", unlocks[40]); // unlocked, date unknown
    }

    [Fact]
    public void The_list_has_every_achievement_unlocked_or_not_with_totals()
    {
        var (game, _) = Bundle($"[unlocked.2]\nfiletime = {Jan2024}\n");
        var list = Service(game).List("demo");

        Assert.Equal(3, list.Total);
        Assert.Equal(1, list.Unlocked);
        Assert.Equal(30, list.Gamerscore);
        Assert.Equal(100, list.GamerscoreTotal);
        Assert.EndsWith(Path.Combine("user_data", "achievements", "4D5307DC.toml"), list.UnlocksFile);

        var first = list.Items[0];
        Assert.Null(first.UnlockedAt);
        Assert.Equal("Do it first", first.Description); // locked: the locked text
        Assert.Equal("/api/launcher/asset?id=demo&path=icons%2Fachievements%2F5.png", first.IconUrl);

        var hidden = list.Items[1];
        Assert.NotNull(hidden.UnlockedAt);
        Assert.Equal("The twist", hidden.Description); // unlocked: the real text
        Assert.True(hidden.Secret);

        Assert.Equal("End", list.Items[2].Description); // no locked text: the description
        Assert.Null(list.Items[2].IconUrl);              // icon file missing
    }

    [Fact]
    public void Games_get_their_count_for_the_hero_and_others_get_nothing()
    {
        var (game, _) = Bundle($"[unlocked.1]\nfiletime = {Jan2024}\n[unlocked.3]\nfiletime = {Jan2024}\n");
        var view = new Dictionary<string, object?>();
        Service(game).Describe(game, view);
        Assert.Equal(new AchievementCount(2, 3), view["achievements"]);

        var bare = new Dictionary<string, object?>();
        new AchievementService().Describe(TestEnvironment.Manifest(folder: TestEnvironment.NewFolder()), bare);
        Assert.False(bare.ContainsKey("achievements"));
    }

    [Fact]
    public void No_unlock_file_means_nothing_unlocked_and_the_title_id_can_come_from_title_json()
    {
        var (game, _) = Bundle(null, titleInManifest: false);
        var list = Service(game).List("demo");
        Assert.Equal(0, list.Unlocked);
        Assert.Equal(3, list.Total);
        Assert.Equal("4D5307DC", AchievementService.TitleId(game));
        var unknown = Service(game).List("unknown");
        Assert.Empty(unknown.Items);
        Assert.Equal((0, 0, null), (unknown.Total, unknown.Unlocked, unknown.UnlocksFile));
    }

    [Fact]
    public void User_data_is_the_manifest_s_then_the_argument_then_documents_slash_exe_name()
    {
        var folder = TestEnvironment.NewFolder("game");
        var explicitOne = TestEnvironment.Manifest(folder: folder) with { UserData = "ud" };
        Assert.Equal(Path.Combine(folder, "ud"), AchievementService.UserData(explicitOne));

        // An absolute path on every system (F:/… is relative on Linux), and one relative to the game's folder.
        var absolute = Path.Combine(Path.GetTempPath(), "Games", "Crackdown", "user_data");
        var fromArgument = TestEnvironment.Manifest(folder: folder, arguments: ["--x", $"--user_data_root={absolute}"]);
        Assert.Equal(Path.GetFullPath(absolute), AchievementService.UserData(fromArgument));
        var relative = TestEnvironment.Manifest(folder: folder, arguments: ["--user_data_root=saves/ud"]);
        Assert.Equal(Path.GetFullPath(Path.Combine(folder, "saves", "ud")), AchievementService.UserData(relative));

        // A placeholder, as release manifests write it: resolved as at launch.
        var placeholder = TestEnvironment.Manifest(folder: folder, arguments: ["--user_data_root={folder}/user_data"]);
        Assert.Equal(Path.GetFullPath(Path.Combine(folder, "user_data")), AchievementService.UserData(placeholder));

        var byDefault = TestEnvironment.Manifest(folder: folder, executable: "out/codbo.exe");
        Assert.Equal(Path.Combine("D:/Docs", "codbo"), AchievementService.UserData(byDefault, () => "D:/Docs"));
    }

    [Fact]
    public void A_module_route_works_as_the_first_request_of_the_session()
    {
        var (game, _) = Bundle(null);
        File.Delete(LauncherPaths.OptionsFile);
        var services = new ServiceCollection();
        var options = new OptionsStore();
        services.AddSingleton(options);
        services.AddSingleton<IGameSource>(new OneGame(game));
        services.AddSingleton(new LauncherCore.GameRunnerHolder(options)); // no route has created the runner yet
        var service = new AchievementService();
        service.Use(services.BuildServiceProvider());

        Assert.Equal(3, service.List("demo").Total);
    }

    [Fact]
    public void A_broken_achievements_json_is_an_empty_list()
    {
        var folder = TestEnvironment.NewFolder("bundle");
        File.WriteAllText(Path.Combine(folder, "achievements.json"), "{ nope");
        Assert.Empty(AchievementService.Entries(TestEnvironment.Manifest(folder: folder)));
    }
}

public sealed class AssetRouteTests
{
    [Fact]
    public void Assets_are_images_inside_the_game_folder_only()
    {
        var folder = TestEnvironment.NewFolder("game");
        Directory.CreateDirectory(Path.Combine(folder, "icons"));
        File.WriteAllBytes(Path.Combine(folder, "icons", "a.png"), [1]);
        File.WriteAllText(Path.Combine(folder, "secrets.txt"), "x");
        var game = TestEnvironment.Manifest(folder: folder);

        Assert.Equal(Path.Combine(folder, "icons", "a.png"), game.LocalAsset("icons/a.png"));
        Assert.Null(game.LocalAsset("secrets.txt"));
        Assert.Null(game.LocalAsset("../outside.png"));
        Assert.Null(game.LocalAsset("https://x/a.png"));
        Assert.Null(game.LocalAsset(""));
    }
}
