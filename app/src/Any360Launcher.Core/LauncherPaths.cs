namespace Any360Launcher.Core;

/// <summary>
/// Where the launcher keeps its own data: the per-user application data folder
/// (%APPDATA%\Any360Launcher on Windows, ~/.config/Any360Launcher on Linux),
/// or ANY360_LAUNCHER_DATA when set (tests, portable installs).
/// </summary>
public static class LauncherPaths
{
    public static string DataRoot { get; } = Resolve();

    /// <summary>Global options and per-game overrides.</summary>
    public static string OptionsFile => Path.Combine(DataRoot, "options.json");

    private static string Resolve()
    {
        var root = Environment.GetEnvironmentVariable("ANY360_LAUNCHER_DATA");
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Any360Launcher");
        }

        Directory.CreateDirectory(root);
        return root;
    }
}
