using System.IO.Compression;
using Any360Launcher.Core;
using Microsoft.Extensions.DependencyInjection;
using Saves;

namespace Any360Launcher.Tests;

file static class SaveFiles
{
    public static string Folder(params (string Path, string Content)[] files)
    {
        var folder = TestEnvironment.NewFolder("saves");
        Write(folder, files);
        return folder;
    }

    public static void Write(string folder, params (string Path, string Content)[] files)
    {
        foreach (var (path, content) in files)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    }

    public static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));
}

public sealed class SaveArchiveTests
{
    [Fact]
    public void The_hash_depends_on_paths_and_contents_only()
    {
        var a = SaveFiles.Folder(("slot1.sav", "gold=10"), ("sub/slot2.sav", "gold=5"));
        var b = SaveFiles.Folder(("sub/slot2.sav", "gold=5"), ("slot1.sav", "gold=10"));
        File.SetLastWriteTimeUtc(Path.Combine(b, "slot1.sav"), new DateTime(2001, 1, 1));
        Assert.Equal(SaveArchive.Hash(a), SaveArchive.Hash(b));

        SaveFiles.Write(b, ("slot1.sav", "gold=11"));
        Assert.NotEqual(SaveArchive.Hash(a), SaveArchive.Hash(b));
    }

    [Fact]
    public void No_files_means_no_saves()
    {
        Assert.Null(SaveArchive.Hash(TestEnvironment.NewFolder("empty")));
        Assert.Null(SaveArchive.Hash(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid())));
    }

    [Fact]
    public void Pack_is_deterministic_and_unpack_replaces_the_folder()
    {
        var source = SaveFiles.Folder(("a.sav", "1"), ("deep/b.sav", "2"));
        var zip = SaveArchive.Pack(source);
        Assert.Equal(zip, SaveArchive.Pack(source));

        var target = SaveFiles.Folder(("stale.sav", "old"));
        SaveArchive.Unpack(zip, target);
        Assert.Equal(SaveArchive.Hash(source), SaveArchive.Hash(target));
        Assert.False(File.Exists(Path.Combine(target, "stale.sav")));
    }

    [Fact]
    public void An_archive_escaping_the_folder_is_refused_before_touching_anything()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("../evil.txt").Open());
            writer.Write("x");
        }

        var target = SaveFiles.Folder(("keep.sav", "mine"));
        Assert.Throws<InvalidDataException>(() => SaveArchive.Unpack(buffer.ToArray(), target));
        Assert.Equal("mine", SaveFiles.Read(target, "keep.sav"));
    }
}

public sealed class SaveSnapshotTests
{
    private static SaveStore Store() => new(TestEnvironment.NewFolder("data"));

    [Fact]
    public void A_snapshot_is_taken_only_when_something_changed()
    {
        var store = Store();
        var saves = SaveFiles.Folder(("a.sav", "1"));

        Assert.NotNull(store.Snapshot("g", saves, "fin de session"));
        Assert.Null(store.Snapshot("g", saves, "fin de session"));
        SaveFiles.Write(saves, ("a.sav", "2"));
        Assert.NotNull(store.Snapshot("g", saves, "manuel"));

        var list = store.Snapshots("g");
        Assert.Equal(["manuel", "fin de session"], list.Select(s => s.Reason));
        Assert.Null(store.Snapshot("g", TestEnvironment.NewFolder("empty"), "rien"));
    }

    [Fact]
    public void Only_the_newest_snapshots_are_kept()
    {
        var store = Store();
        var saves = SaveFiles.Folder();
        for (var i = 0; i < SaveStore.Keep + 3; i++)
        {
            SaveFiles.Write(saves, ("a.sav", i.ToString()));
            store.Snapshot("g", saves, $"#{i}");
        }

        var list = store.Snapshots("g");
        Assert.Equal(SaveStore.Keep, list.Count);
        Assert.Equal($"#{SaveStore.Keep + 2}", list[0].Reason);
    }

    [Fact]
    public void Restoring_puts_a_snapshot_back_and_keeps_what_was_there()
    {
        var store = Store();
        var saves = SaveFiles.Folder(("a.sav", "old"));
        var old = store.Snapshot("g", saves, "fin de session")!;
        SaveFiles.Write(saves, ("a.sav", "new"));

        store.Restore("g", saves, old.Name);

        Assert.Equal("old", SaveFiles.Read(saves, "a.sav"));
        Assert.Equal("avant restauration", store.Snapshots("g")[0].Reason);
        Assert.Throws<FileNotFoundException>(() => store.Restore("g", saves, "../../options.json"));
    }

    [Theory]
    [InlineData("crackdown", "crackdown")]
    [InlineData("a/b\\c", "a_b_c")]
    [InlineData("..", "_")]
    public void Game_ids_become_safe_file_names(string id, string name) => Assert.Equal(name, SaveStore.Safe(id));
}

public sealed class SaveSyncTests
{
    /// <summary>Two devices sharing one synced folder, each with its own launcher data.</summary>
    private sealed class Devices
    {
        public readonly string Cloud = TestEnvironment.NewFolder("cloud");
        public readonly SaveStore StoreA = new(TestEnvironment.NewFolder("dataA"));
        public readonly SaveStore StoreB = new(TestEnvironment.NewFolder("dataB"));
        public readonly string SavesA = SaveFiles.Folder();
        public readonly string SavesB = SaveFiles.Folder();

        public SyncResult SyncA() => StoreA.Sync("g", "Game", SavesA, Cloud);

        public SyncResult SyncB() => StoreB.Sync("g", "Game", SavesB, Cloud);
    }

    [Fact]
    public void Without_a_sync_folder_nothing_happens()
    {
        var store = new SaveStore(TestEnvironment.NewFolder("data"));
        Assert.Equal("disabled", store.Sync("g", "Game", SaveFiles.Folder(("a", "1")), null).Status);
        Assert.Equal("disabled", store.Sync("g", "Game", SaveFiles.Folder(("a", "1")), " ").Status);
    }

    [Fact]
    public void A_first_sync_uploads_and_another_device_downloads()
    {
        var d = new Devices();
        SaveFiles.Write(d.SavesA, ("slot.sav", "level 3"));

        Assert.Equal("uploaded", d.SyncA().Status);
        var index = SaveStore.ReadIndex(d.Cloud);
        Assert.Equal("Game", index.Find("g")!.Title);
        Assert.True(File.Exists(Path.Combine(d.Cloud, "g.zip")));

        Assert.Equal("downloaded", d.SyncB().Status);
        Assert.Equal("level 3", SaveFiles.Read(d.SavesB, "slot.sav"));
        Assert.Equal("unchanged", d.SyncB().Status);
    }

    [Fact]
    public void Playing_on_one_device_then_the_other_carries_the_save_both_ways()
    {
        var d = new Devices();
        SaveFiles.Write(d.SavesA, ("slot.sav", "1"));
        d.SyncA();
        d.SyncB();

        SaveFiles.Write(d.SavesB, ("slot.sav", "2"));
        Assert.Equal("uploaded", d.SyncB().Status);
        Assert.Equal("downloaded", d.SyncA().Status);
        Assert.Equal("2", SaveFiles.Read(d.SavesA, "slot.sav"));
        Assert.Equal("avant téléchargement", d.StoreA.Snapshots("g")[0].Reason);
    }

    [Fact]
    public void When_both_changed_both_are_kept_and_the_local_one_wins()
    {
        var d = new Devices();
        SaveFiles.Write(d.SavesA, ("slot.sav", "base"));
        d.SyncA();
        d.SyncB();

        SaveFiles.Write(d.SavesA, ("slot.sav", "from A"));
        d.SyncA();
        SaveFiles.Write(d.SavesB, ("slot.sav", "from B"));

        var result = d.SyncB();
        Assert.Equal("conflict", result.Status);
        Assert.Equal("from B", SaveFiles.Read(d.SavesB, "slot.sav"));
        var kept = d.StoreB.Snapshots("g").First(s => s.Reason.StartsWith("conflit"));
        Assert.Equal(SaveArchive.Hash(d.SavesA), kept.Hash);

        Assert.Equal("downloaded", d.SyncA().Status); // B's save is now the synced one
        Assert.Equal("from B", SaveFiles.Read(d.SavesA, "slot.sav"));
    }

    [Fact]
    public void The_last_result_is_remembered_for_the_game_page()
    {
        var d = new Devices();
        SaveFiles.Write(d.SavesA, ("slot.sav", "1"));
        d.SyncA();
        var state = d.StoreA.State("g");
        Assert.Equal("uploaded", state.LastStatus);
        Assert.Equal(SaveArchive.Hash(d.SavesA), state.LastSyncedHash);
        Assert.NotNull(state.LastSync);
    }

    [Fact]
    public void An_index_entry_without_its_archive_is_ignored()
    {
        var d = new Devices();
        SaveFiles.Write(d.SavesA, ("slot.sav", "1"));
        d.SyncA();
        File.Delete(Path.Combine(d.Cloud, "g.zip"));
        SaveFiles.Write(d.SavesB, ("slot.sav", "mine"));
        Assert.Equal("uploaded", d.SyncB().Status);
    }

    [Fact]
    public void Several_games_share_the_folder_without_touching_each_other()
    {
        var cloud = TestEnvironment.NewFolder("cloud");
        var store = new SaveStore(TestEnvironment.NewFolder("data"));
        store.Sync("one", "One", SaveFiles.Folder(("a", "1")), cloud);
        store.Sync("two", "Two", SaveFiles.Folder(("a", "2")), cloud);
        Assert.Equal(["one", "two"], SaveStore.ReadIndex(cloud).Games.Select(g => g.Id));
    }
}

public sealed class SaveServiceTests
{
    private sealed class OneGame(GameManifest game) : IGameSource
    {
        public IEnumerable<GameManifest> Load() => [game];
    }

    private static (SaveService Service, GameManifest Game, string Saves, string Cloud, SaveStore Store) Setup(bool withSaves = true)
    {
        File.Delete(LauncherPaths.OptionsFile);
        var folder = TestEnvironment.NewFolder("game");
        var saves = Path.Combine(folder, "user_data");
        SaveFiles.Write(saves, ("slot.sav", "1"));
        var game = TestEnvironment.Manifest("g", "Game", folder: folder) with { Saves = withSaves ? "user_data" : null };
        var cloud = TestEnvironment.NewFolder("cloud");

        var options = new OptionsStore(() => new Dictionary<string, string> { [SaveService.SyncFolderOption] = cloud });
        var services = new ServiceCollection();
        services.AddSingleton(options);
        services.AddSingleton<IGameSource>(new OneGame(game));
        var holder = new LauncherCore.GameRunnerHolder(options);
        services.AddSingleton(holder);
        var provider = services.BuildServiceProvider();
        holder.For(provider);

        var store = new SaveStore(TestEnvironment.NewFolder("data"));
        var service = new SaveService(store);
        service.Use(provider);
        return (service, game, saves, cloud, store);
    }

    [Fact]
    public void A_session_is_snapshotted_and_synced_at_both_ends()
    {
        var (service, game, saves, cloud, store) = Setup();

        service.Starting(game);
        Assert.Equal("avant la session", store.Snapshots("g")[0].Reason);
        Assert.True(File.Exists(Path.Combine(cloud, "g.zip")));

        SaveFiles.Write(saves, ("slot.sav", "2"));
        service.Ended(game, TimeSpan.FromMinutes(5));
        Assert.Equal("fin de session", store.Snapshots("g")[0].Reason);
        Assert.Equal(SaveArchive.Hash(saves), SaveStore.ReadIndex(cloud).Find("g")!.Hash);
    }

    [Fact]
    public void Games_without_a_save_folder_are_left_alone()
    {
        var (service, game, _, cloud, store) = Setup(withSaves: false);
        service.Starting(game);
        service.Ended(game, TimeSpan.Zero);
        Assert.Empty(store.Snapshots("g"));
        Assert.False(File.Exists(Path.Combine(cloud, SaveStore.IndexFile)));

        var view = new Dictionary<string, object?>();
        service.Describe(game, view);
        Assert.Equal(false, view["savesTracked"]);
        Assert.False(service.State("g").Tracked);
        Assert.False(service.SnapshotNow("g").Ok);
    }

    [Fact]
    public void The_routes_snapshot_restore_and_sync()
    {
        var (service, _, saves, _, _) = Setup();

        Assert.Equal("Instantané créé.", service.SnapshotNow("g").Message);
        var state = service.State("g");
        Assert.True(state.Tracked);
        Assert.Equal(saves, state.Folder);
        var first = Assert.Single(state.Snapshots);

        SaveFiles.Write(saves, ("slot.sav", "changed"));
        Assert.True(service.Restore(new SaveRequest("g", first.Name)).Ok);
        Assert.Equal("1", SaveFiles.Read(saves, "slot.sav"));
        Assert.False(service.Restore(new SaveRequest("g", null)).Ok);
        Assert.False(service.Restore(new SaveRequest("nope", first.Name)).Ok);

        Assert.True(service.SyncNow("g").Ok);
        Assert.Equal("uploaded", service.State("g").Sync.LastStatus);
    }

    [Fact]
    public void The_sync_folder_option_accepts_the_data_placeholder()
    {
        var (service, game, _, _, _) = Setup();
        Assert.NotNull(service.SyncFolder(game));
        Assert.Equal(Path.GetFullPath(Path.Combine(LauncherPaths.DataRoot, "cloud")), Path.GetFullPath(Edition.Expand("{data}/cloud")));
    }
}

public sealed class EditionTests
{
    [Fact]
    public void Without_edition_json_the_edition_is_Open_with_no_defaults()
    {
        var edition = new Edition(() => TestEnvironment.NewFolder("app"));
        Assert.Equal("Open", edition.Name);
        Assert.Empty(edition.Defaults);
    }

    [Fact]
    public void Edition_json_names_the_edition_and_its_defaults_with_data_expanded()
    {
        var app = TestEnvironment.WriteManifest(TestEnvironment.NewFolder("app"),
            """{ "name": "Steam", "defaults": { "savesSyncFolder": "{data}/steam-cloud" } }""", Edition.FileName);
        var edition = new Edition(() => app);
        Assert.Equal("Steam", edition.Name);
        Assert.Equal(Path.Combine(LauncherPaths.DataRoot, "steam-cloud").Replace('\\', '/'), edition.Defaults["savesSyncFolder"].Replace('\\', '/'));
    }

    [Fact]
    public void A_broken_edition_json_reads_as_the_default_edition()
    {
        var app = TestEnvironment.WriteManifest(TestEnvironment.NewFolder("app"), "{ nope", Edition.FileName);
        Assert.Equal("Open", new Edition(() => app).Name);
    }

    [Theory]
    [InlineData(null, null, null, false, false)]
    [InlineData("480", null, null, true, false)]
    [InlineData(null, "1", null, false, true)]
    [InlineData("480", null, "1", true, true)]
    [InlineData(null, "0", null, false, false)]
    public void The_environment_says_Steam_and_TV_mode(string? appId, string? deck, string? tenfoot, bool steam, bool tv)
    {
        var vars = new Dictionary<string, string?> { ["SteamAppId"] = appId, ["SteamDeck"] = deck, ["SteamTenfoot"] = tenfoot };
        var env = EnvironmentProbe.Describe(new Edition(() => TestEnvironment.NewFolder("app")), name => vars.GetValueOrDefault(name));
        Assert.Equal(steam, env.Steam);
        Assert.Equal(tv, env.Tv);
        Assert.Equal("Open", env.Edition);
    }
}

public sealed class ManifestSavesTests
{
    [Fact]
    public void Saves_resolve_against_the_manifest_folder_or_stay_absolute()
    {
        var folder = TestEnvironment.NewFolder("game");
        Assert.Equal(Path.Combine(folder, "user_data", "saves"),
            (TestEnvironment.Manifest(folder: folder) with { Saves = "user_data/saves" }).ResolveSaves()!.Replace('/', Path.DirectorySeparatorChar));
        var absolute = Path.Combine(Path.GetTempPath(), "abs-saves");
        Assert.Equal(absolute, (TestEnvironment.Manifest(folder: folder) with { Saves = absolute }).ResolveSaves());
        Assert.Null(TestEnvironment.Manifest(folder: folder).ResolveSaves());
    }

    [Fact]
    public void Home_and_environment_variables_are_expanded()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.StartsWith(home, (TestEnvironment.Manifest() with { Saves = "~/Saves/Game" }).ResolveSaves());
        Environment.SetEnvironmentVariable("ANY360_TEST_SAVES", Path.GetTempPath());
        try
        {
            var value = OperatingSystem.IsWindows() ? "%ANY360_TEST_SAVES%\\x" : "$ANY360_TEST_SAVES/x";
            if (OperatingSystem.IsWindows())
            {
                Assert.StartsWith(Path.GetTempPath().TrimEnd('\\'), (TestEnvironment.Manifest() with { Saves = value }).ResolveSaves());
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_TEST_SAVES", null);
        }
    }
}
