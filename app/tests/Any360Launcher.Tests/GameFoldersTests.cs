using Any360Launcher.Core;

namespace Any360Launcher.Tests;

/// <summary>The install folders: next to the launcher by default, Any360's titles folder, the ones the player adds.</summary>
public sealed class GameFoldersTests : IDisposable
{
    private readonly string _app = TestEnvironment.NewFolder("app");

    public GameFoldersTests()
    {
        File.Delete(Path.Combine(LauncherPaths.DataRoot, "install-folders.json"));
        GameFolders.UseAppFolder(() => _app);
    }

    public void Dispose()
    {
        GameFolders.UseAppFolder(() => null);
        File.Delete(Path.Combine(LauncherPaths.DataRoot, "install-folders.json"));
    }

    private string Launcher => Path.Combine(_app, GameFolders.LibraryName);

    [Fact]
    public void The_launcher_folder_is_the_default_then_Any360s()
    {
        Assert.Equal([Launcher, GameFolders.Normalize(LauncherPaths.TitlesRoot)!], GameFolders.All());
        Assert.Equal(Launcher, GameFolders.Default());
        var views = GameFolders.Describe();
        Assert.Equal(["launcher", "any360"], views.Select(v => v.Kind));
        Assert.True(views[0].IsDefault);
        Assert.NotNull(views[0].FreeBytes);
    }

    [Fact]
    public void Without_a_launcher_folder_games_go_to_Any360s()
    {
        GameFolders.UseAppFolder(() => null); // the development host
        Assert.Equal(GameFolders.Normalize(LauncherPaths.TitlesRoot), GameFolders.Default());
    }

    [Fact]
    public void A_launcher_folder_that_cannot_be_written_is_skipped()
    {
        // A file where the folder would be: nothing can be created there (as Program Files without rights).
        var blocked = TestEnvironment.NewFolder("blocked");
        File.WriteAllText(Path.Combine(blocked, GameFolders.LibraryName), "");
        GameFolders.UseAppFolder(() => blocked);
        Assert.Null(GameFolders.LauncherLibrary());
        Assert.Equal(GameFolders.Normalize(LauncherPaths.TitlesRoot), GameFolders.Default());
    }

    [Fact]
    public void A_chosen_folder_is_used_as_it_is_when_empty_else_a_library_is_made_inside()
    {
        var empty = TestEnvironment.NewFolder("empty");
        Assert.Equal((empty, (string?)null), GameFolders.Add(empty));

        var busy = TestEnvironment.NewFolder("busy");
        File.WriteAllText(Path.Combine(busy, "notes.txt"), "mine");
        var (folder, error) = GameFolders.Add(busy);
        Assert.Null(error);
        Assert.Equal(Path.Combine(busy, GameFolders.LibraryName), folder);
        Assert.True(Directory.Exists(folder));

        Assert.Equal([Launcher, GameFolders.Normalize(LauncherPaths.TitlesRoot)!, empty, folder!], GameFolders.All());
        Assert.Equal((folder, (string?)null), GameFolders.Add(folder)); // already there: just selected
        Assert.Equal(4, GameFolders.All().Count);
    }

    [Fact]
    public void Folders_inside_one_another_and_bad_paths_are_refused()
    {
        Assert.Equal("nested", GameFolders.Add(Path.Combine(Launcher, "sub")).Error);
        Assert.Equal((Launcher, (string?)null), GameFolders.Add(_app)); // the launcher's folder: its library
        Assert.Equal("badPath", GameFolders.Add("  ").Error);
    }

    [Fact]
    public void The_default_follows_the_players_choice_and_a_removed_folder_falls_back()
    {
        var other = TestEnvironment.NewFolder("other");
        GameFolders.Add(other);
        Assert.Null(GameFolders.SetDefault(other));
        Assert.Equal(other, GameFolders.Default());
        Assert.Equal("unknown", GameFolders.SetDefault(TestEnvironment.NewFolder("stranger")));

        Assert.Null(GameFolders.Remove(other));
        Assert.Equal(Launcher, GameFolders.Default());
        Assert.Equal("unknown", GameFolders.Remove(Launcher)); // the launcher's and Any360's are not the player's to remove
    }

    [Fact]
    public void A_game_is_where_its_build_or_game_is_and_a_folder_with_games_stays()
    {
        var other = TestEnvironment.NewFolder("other");
        GameFolders.Add(other);
        var id = "g" + Guid.NewGuid().ToString("N")[..8];
        Assert.Null(GameFolders.BundleOf(id));

        // Artwork alone is the store's cache, not an install.
        Directory.CreateDirectory(Path.Combine(LauncherPaths.TitlesRoot, id, "art"));
        Assert.Null(GameFolders.BundleOf(id));

        Directory.CreateDirectory(Path.Combine(other, id, "build"));
        Assert.Equal(Path.Combine(other, id), GameFolders.BundleOf(id));
        Assert.Equal([id], GameFolders.GamesIn(other));
        Assert.Equal("notEmpty", GameFolders.Remove(other));
    }

    [Fact]
    public void A_bundle_moves_to_another_drive_by_copy_and_on_the_same_drive_by_rename()
    {
        var from = TestEnvironment.NewFolder("from");
        var bundle = Path.Combine(from, "game1");
        Directory.CreateDirectory(Path.Combine(bundle, "build"));
        File.WriteAllBytes(Path.Combine(bundle, "build", "port.exe"), new byte[3000]);
        var to = TestEnvironment.NewFolder("to");
        Directory.CreateDirectory(Path.Combine(to, "game1", "art")); // the store's cached artwork is replaced

        var progress = new JobProgress();
        var moved = BundleMover.Move(bundle, to, progress, "Moving", CancellationToken.None);
        Assert.Equal(Path.Combine(to, "game1"), moved);
        Assert.True(File.Exists(Path.Combine(moved, "build", "port.exe")));
        Assert.False(Directory.Exists(bundle));
        Assert.Equal(3000, progress.Total);
        Assert.Equal(progress.Total, progress.Done);

        // A folder that already holds the game is not overwritten.
        Directory.CreateDirectory(Path.Combine(from, "game1", "game"));
        Assert.Throws<IOException>(() => BundleMover.Move(moved, from, new JobProgress(), "Moving", CancellationToken.None));
        Assert.True(File.Exists(Path.Combine(moved, "build", "port.exe")));
    }
}
