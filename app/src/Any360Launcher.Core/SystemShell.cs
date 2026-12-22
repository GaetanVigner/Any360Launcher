using System.Diagnostics;

namespace Any360Launcher.Core;

/// <summary>The system's own tools a module may hand a path to: its file manager, its web browser.</summary>
public static class SystemShell
{
    /// <summary>
    /// How this system opens a folder in its file manager: Explorer on Windows, open on macOS, xdg-open elsewhere
    /// (Linux desktops, SteamOS's desktop mode).
    /// </summary>
    public static (string File, string[] Arguments) OpenFolderCommand(string folder) =>
        OperatingSystem.IsWindows() ? ("explorer.exe", [folder])
        : OperatingSystem.IsMacOS() ? ("open", [folder])
        : ("xdg-open", [folder]);

    /// <summary>Opens <paramref name="folder"/> (made first if missing) in the file manager. Null, or why it could not.</summary>
    public static string? OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var (file, arguments) = OpenFolderCommand(Path.GetFullPath(folder));
            var start = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            return process is null ? $"{file} did not start" : null;
        }
        catch (Exception e)
        {
            return CoreText.T.Format("openFolderFailed", ("error", e.Message));
        }
    }

    /// <summary>Opens an https:// address in the system's browser (the same commands as a folder). Null, or why it could not.</summary>
    public static string? OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return $"not an https address: {url}";
        }

        try
        {
            var (file, arguments) = OpenFolderCommand(uri.AbsoluteUri);
            var start = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            return process is null ? $"{file} did not start" : null;
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }
}
