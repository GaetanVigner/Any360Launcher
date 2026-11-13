using System.Text.Json;
using Any360Launcher.Core;

namespace Any360Launcher.Tests;

public sealed class GameManifestTests
{
    private static string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    [Fact]
    public void Executable_as_a_string_is_resolved_against_the_manifest_folder()
    {
        var folder = TestEnvironment.NewFolder();
        var manifest = TestEnvironment.Manifest(executable: "bin/game.exe", folder: folder);

        Assert.Equal(Path.GetFullPath(Path.Combine(folder, "bin/game.exe")), manifest.ResolveExecutable());
    }

    [Fact]
    public void Executable_per_os_picks_this_os_and_keeps_absolute_paths()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "game-here.exe");
        var manifest = TestEnvironment.Manifest() with
        {
            Executable = JsonSerializer.SerializeToElement(new Dictionary<string, string> { [Os] = absolute, ["other"] = "x" }),
        };

        Assert.Equal(Path.GetFullPath(absolute), manifest.ResolveExecutable());
    }

    [Fact]
    public void No_executable_for_this_os_resolves_to_null()
    {
        var manifest = TestEnvironment.Manifest() with
        {
            Executable = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["some-other-os"] = "game" }),
        };

        Assert.Null(manifest.ResolveExecutable());
        Assert.Null((TestEnvironment.Manifest() with { Executable = default }).ResolveExecutable());
    }

    [Fact]
    public void Working_directory_defaults_to_the_executable_folder_and_resolves_relative_ones()
    {
        var folder = TestEnvironment.NewFolder();
        var exe = Path.Combine(folder, "bin", "game.exe");

        Assert.Equal(Path.Combine(folder, "bin"), TestEnvironment.Manifest(folder: folder).ResolveWorkingDirectory(exe));
        Assert.Equal(
            Path.GetFullPath(Path.Combine(folder, "data")),
            (TestEnvironment.Manifest(folder: folder) with { WorkingDirectory = "data" }).ResolveWorkingDirectory(exe));
    }

    [Fact]
    public void Mapped_options_become_arguments_and_unmapped_or_empty_ones_do_not()
    {
        var manifest = TestEnvironment.Manifest(options:
        [
            new ManifestOption("fpsLimit", "--frame_rate={value}"),
            new ManifestOption("scale", "--scale={value}x"),
            new ManifestOption("vsync", "--vsync={value}"),
        ]);

        var arguments = manifest.ArgumentsFor(new Dictionary<string, string>
        {
            ["fpsLimit"] = "30",
            ["scale"] = "",            // empty: not passed
            ["msaa"] = "4",            // not mapped: not passed
        }).ToList();

        Assert.Equal(["--frame_rate=30"], arguments);
    }
}
