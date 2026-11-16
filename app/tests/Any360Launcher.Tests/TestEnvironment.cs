using System.Runtime.CompilerServices;
using Any360Launcher.Core;

// Tests share the launcher's data folder (LauncherPaths.DataRoot is resolved
// once per process) and some read environment variables: run them one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Any360Launcher.Tests;

/// <summary>
/// Points the launcher's data folder at a fresh temporary directory before
/// any test touches LauncherPaths, so tests never read or write the real
/// %APPDATA%\Any360Launcher.
/// </summary>
internal static class TestEnvironment
{
    public static readonly string DataRoot = Path.Combine(Path.GetTempPath(), "any360launcher-tests-" + Guid.NewGuid().ToString("N"));

#pragma warning disable CA2255 // Must run before any test: LauncherPaths reads the variable once.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        Directory.CreateDirectory(DataRoot);
        Environment.SetEnvironmentVariable("ANY360_LAUNCHER_DATA", DataRoot);
        // Any360's title bundles too: the Library reads them by default.
        Environment.SetEnvironmentVariable("ANY360_HOME", Path.Combine(DataRoot, "any360-home"));
        Environment.SetEnvironmentVariable("ANY360_LIBRARY", null);
    }

    /// <summary>A fresh folder for one test's manifests or files.</summary>
    public static string NewFolder(string name = "folder")
    {
        var path = Path.Combine(Path.GetTempPath(), $"any360launcher-{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A system shell that exits at once: the "game" launch tests start.</summary>
    public static (string Executable, string[] Arguments) QuickExit =>
        OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("ComSpec") ?? @"C:\Windows\System32\cmd.exe", ["/c", "exit 0"])
            : ("/bin/sh", ["-c", "exit 0"]);

    /// <summary>Writes a manifest file and returns its folder.</summary>
    public static string WriteManifest(string folder, string json, string file = "game.json")
    {
        File.WriteAllText(Path.Combine(folder, file), json);
        return folder;
    }

    public static GameManifest Manifest(
        string id = "game",
        string title = "Game",
        string? executable = null,
        string[]? arguments = null,
        ManifestOption[]? options = null,
        string folder = "") =>
        new(id, title, Repo: null, Version: null,
            Executable: System.Text.Json.JsonSerializer.SerializeToElement(executable),
            WorkingDirectory: null,
            Arguments: arguments is null ? null : [.. arguments],
            Options: options is null ? null : [.. options],
            AchievementsTotal: 0)
        { Folder = folder };
}
