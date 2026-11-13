using Any360Launcher.Core;
using Library;

namespace Any360Launcher.Tests;

public sealed class ManifestScanTests
{
    [Fact]
    public void Finds_a_game_manifest_a_few_folders_down_and_ignores_other_json()
    {
        var root = TestEnvironment.NewFolder("games");
        var build = Directory.CreateDirectory(Path.Combine(root, "Crackdown", "build")).FullName;
        TestEnvironment.WriteManifest(build, """{ "id": "crackdown", "title": "Crackdown" }""", ManifestFolder.GameManifestFile);
        TestEnvironment.WriteManifest(build, """{ "id": "config", "title": "Not a game" }""", "settings.json");
        TestEnvironment.WriteManifest(root, """{ "id": "loose", "title": "Loose" }""", "loose.json");

        var game = Assert.Single(ManifestFolder.Scan(root));
        Assert.Equal("crackdown", game.Id);
        Assert.Equal(build, game.Folder);
    }

    [Fact]
    public void Stops_at_the_depth_limit_and_at_a_game_folder()
    {
        var root = TestEnvironment.NewFolder("games");
        var deep = Directory.CreateDirectory(Path.Combine(root, "a", "b", "c", "d")).FullName;
        TestEnvironment.WriteManifest(deep, """{ "id": "deep", "title": "Deep" }""", ManifestFolder.GameManifestFile);
        Assert.Empty(ManifestFolder.Scan(root));
        Assert.Single(ManifestFolder.Scan(root, depth: 4));

        var outer = TestEnvironment.NewFolder("game");
        TestEnvironment.WriteManifest(outer, """{ "id": "outer", "title": "Outer" }""", ManifestFolder.GameManifestFile);
        var inner = Directory.CreateDirectory(Path.Combine(outer, "mods")).FullName;
        TestEnvironment.WriteManifest(inner, """{ "id": "inner", "title": "Inner" }""", ManifestFolder.GameManifestFile);
        Assert.Equal(["outer"], ManifestFolder.Scan(outer).Select(g => g.Id));
    }

    [Fact]
    public void A_missing_folder_scans_as_empty()
    {
        Assert.Empty(ManifestFolder.Scan(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid())));
    }
}

public sealed class LibraryFolderManagementTests
{
    public LibraryFolderManagementTests()
    {
        File.Delete(Path.Combine(LauncherPaths.DataRoot, "library.json"));
    }

    private static string GameFolder(string id, string title)
    {
        var folder = TestEnvironment.NewFolder(id);
        TestEnvironment.WriteManifest(folder, $$"""{ "id": "{{id}}", "title": "{{title}}" }""", ManifestFolder.GameManifestFile);
        return folder;
    }

    [Fact]
    public void Adding_a_game_folder_lists_its_games_and_the_library_loads_them()
    {
        var library = new LibraryFolders();
        var result = library.Add(GameFolder("tdu", "Test Drive Unlimited"));

        Assert.True(result.Ok);
        Assert.Equal(["Test Drive Unlimited"], result.Games);
        Assert.Contains("tdu", library.Load().Select(g => g.Id));
        Assert.Contains("tdu", new LibraryFolders().Load().Select(g => g.Id)); // saved
    }

    [Fact]
    public void A_single_manifest_file_can_be_added()
    {
        var folder = TestEnvironment.WriteManifest(TestEnvironment.NewFolder(), """{ "id": "one", "title": "One" }""", "one.json");
        var library = new LibraryFolders();
        Assert.True(library.Add(Path.Combine(folder, "one.json")).Ok);
        Assert.Contains("one", library.Load().Select(g => g.Id));
    }

    [Fact]
    public void Paths_are_trimmed_unquoted_and_made_absolute()
    {
        var folder = GameFolder("q", "Quoted");
        var library = new LibraryFolders();
        Assert.True(library.Add($"  \"{folder}{Path.DirectorySeparatorChar}\" ").Ok);
        Assert.Equal([folder], library.Folders());
    }

    [Fact]
    public void Refuses_empty_missing_gameless_and_duplicate_folders()
    {
        var library = new LibraryFolders();
        Assert.Equal("Chemin invalide.", library.Add("  ").Error);
        Assert.Equal("Ce dossier n’existe pas.", library.Add(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid())).Error);
        Assert.StartsWith("Aucun jeu Any360 trouvé", library.Add(TestEnvironment.NewFolder("empty")).Error);

        var folder = GameFolder("dup", "Dup");
        Assert.True(library.Add(folder).Ok);
        var again = library.Add(OperatingSystem.IsWindows() ? folder.ToUpperInvariant() : folder);
        Assert.False(again.Ok);
        Assert.Equal("Ce dossier est déjà dans la bibliothèque.", again.Error);
        Assert.Single(library.Folders());
    }

    [Fact]
    public void Describe_shows_each_folder_and_says_when_it_is_gone()
    {
        var library = new LibraryFolders();
        var kept = GameFolder("kept", "Kept");
        var gone = GameFolder("gone", "Gone");
        library.Add(kept);
        library.Add(gone);
        Directory.Delete(gone, recursive: true);

        var views = library.Describe();
        Assert.Equal([kept, gone], views.Select(v => v.Path));
        Assert.Equal(["Kept"], views[0].Games);
        Assert.False(views[1].Exists);
        Assert.Empty(views[1].Games);
    }

    [Fact]
    public void Removing_a_folder_drops_its_games()
    {
        var library = new LibraryFolders();
        var folder = GameFolder("bye", "Bye");
        library.Add(folder);

        Assert.True(library.Remove(folder).Ok);
        Assert.DoesNotContain("bye", library.Load().Select(g => g.Id));
        Assert.False(library.Remove(folder).Ok);
    }

    [Fact]
    public void An_unreadable_settings_file_reads_as_no_folders()
    {
        File.WriteAllText(Path.Combine(LauncherPaths.DataRoot, "library.json"), "{ broken");
        Assert.Empty(new LibraryFolders().Folders());
    }
}
