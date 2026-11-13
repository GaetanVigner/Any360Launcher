using Any360Launcher.Core;

namespace Any360Launcher.Tests;

public sealed class ManifestFolderTests
{
    [Fact]
    public void Reads_every_valid_manifest_recursively_and_records_its_folder()
    {
        var root = TestEnvironment.NewFolder("library");
        var nested = Directory.CreateDirectory(Path.Combine(root, "sub")).FullName;
        TestEnvironment.WriteManifest(root, """{ "id": "a", "title": "A", "executable": "a.exe" }""", "a.json");
        TestEnvironment.WriteManifest(nested, """{ "id": "b", "title": "B", "executable": "b.exe", "arguments": ["--x"] }""", "b.json");

        var games = ManifestFolder.Read(root).OrderBy(g => g.Id).ToList();

        Assert.Equal(["a", "b"], games.Select(g => g.Id));
        Assert.Equal(nested, games[1].Folder);
        Assert.Equal(["--x"], games[1].Arguments!);
    }

    [Fact]
    public void Skips_broken_files_and_manifests_without_id_or_title()
    {
        var root = TestEnvironment.NewFolder("library");
        TestEnvironment.WriteManifest(root, "{ not json", "broken.json");
        TestEnvironment.WriteManifest(root, """{ "title": "No id" }""", "noid.json");
        TestEnvironment.WriteManifest(root, """{ "id": "x" }""", "notitle.json");
        TestEnvironment.WriteManifest(root, """{ "id": "ok", "title": "Ok" }""", "ok.json");

        Assert.Equal(["ok"], ManifestFolder.Read(root).Select(g => g.Id));
    }

    [Fact]
    public void A_missing_folder_reads_as_empty()
    {
        Assert.Empty(ManifestFolder.Read(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid())));
    }

    [Fact]
    public void Bundled_games_come_from_games_next_to_the_app_resolved_when_asked()
    {
        var first = TestEnvironment.NewFolder("app");
        var second = TestEnvironment.NewFolder("app");
        Directory.CreateDirectory(Path.Combine(second, "games"));
        TestEnvironment.WriteManifest(Path.Combine(second, "games"), """{ "id": "solo", "title": "Solo" }""");

        var root = first;
        var source = new BundledGameSource(() => root);
        Assert.Empty(source.Load());

        root = second; // e.g. the shell's folder, known only once the engine started
        Assert.Equal(["solo"], source.Load().Select(g => g.Id));
    }
}
