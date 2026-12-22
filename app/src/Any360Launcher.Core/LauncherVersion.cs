using System.Reflection;

namespace Any360Launcher.Core;

/// <summary>
/// The launcher's own version: the one the release set in the editions'
/// tauri.conf.json, stamped into this assembly at build time (see the
/// project file). "0.0.0" when it could not be read.
/// </summary>
public static class LauncherVersion
{
    public static Version Current { get; } = Read();

    public static string Text => Current.ToString(3);

    private static Version Read()
    {
        var informational = typeof(LauncherVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var plain = informational.Split('+', '-')[0];
        return Version.TryParse(plain, out var version) && version.Build >= 0 ? version : new Version(0, 0, 0);
    }
}
