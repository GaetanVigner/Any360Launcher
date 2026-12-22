using System.Text.RegularExpressions;

namespace LauncherUpdate;

/// <summary>How this copy of the launcher was installed, which decides how it can update itself.</summary>
public enum InstallKind
{
    /// <summary>Unknown (development host, unpacked folder, macOS): the release page only.</summary>
    Manual,

    /// <summary>Windows, installed by the release's NSIS installer: download it and run it silently.</summary>
    WindowsInstaller,

    /// <summary>Linux AppImage (APPIMAGE set): replace the file in place.</summary>
    AppImage,

    /// <summary>Flatpak: the user installs the new bundle (flatpak install --user).</summary>
    Flatpak,

    /// <summary>Debian package: the user installs the new .deb (apt).</summary>
    Deb,
}

/// <summary>
/// A release's <c>SHA256SUMS</c>, once its signature is checked: the files of
/// the release and their hashes. It is the update's manifest: the version and
/// the exact file to download come from it, never from anything unsigned.
/// Only the names the release build gives the Open edition's packages
/// (tools/ci/build-local.ps1 + sign-release.sh) are recognized:
/// <c>any360-launcher-&lt;v&gt;-windows-x64-setup.exe</c>,
/// <c>any360-launcher-&lt;v&gt;-linux-x86_64.AppImage</c>,
/// <c>any360-launcher-&lt;v&gt;-linux-x86_64.flatpak</c>,
/// <c>any360-launcher_&lt;v&gt;_amd64.deb</c>.
/// </summary>
public sealed partial class ReleaseManifest
{
    private readonly Dictionary<string, string> _hashes;

    private ReleaseManifest(Dictionary<string, string> hashes) => _hashes = hashes;

    /// <summary>File name → lower-case SHA-256.</summary>
    public IReadOnlyDictionary<string, string> Hashes => _hashes;

    /// <summary>The lines "&lt;sha256&gt;  &lt;name&gt;" (sha256sum's format, text or binary mode); names with a path are ignored.</summary>
    public static ReleaseManifest Parse(string text)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var match = SumLine().Match(raw.TrimEnd('\r'));
            if (match.Success && SafeName(match.Groups[2].Value))
            {
                hashes[match.Groups[2].Value] = match.Groups[1].Value.ToLowerInvariant();
            }
        }

        return new ReleaseManifest(hashes);
    }

    /// <summary>The package this kind of install updates from, with its version and hash; null if the release has none.</summary>
    public (string Name, Version Version, string Sha256)? AssetFor(InstallKind kind)
    {
        var pattern = kind switch
        {
            InstallKind.WindowsInstaller => WindowsSetup(),
            InstallKind.AppImage => AppImageName(),
            InstallKind.Flatpak => FlatpakName(),
            InstallKind.Deb => DebName(),
            _ => null,
        };

        foreach (var (name, hash) in _hashes)
        {
            if (pattern?.Match(name) is { Success: true } match && Version.TryParse(match.Groups[1].Value, out var version))
            {
                return (name, version, hash);
            }
        }

        return null;
    }

    /// <summary>The release's version: the one every recognized package name carries (the Windows installer first).</summary>
    public Version? ReleaseVersion() =>
        new[] { InstallKind.WindowsInstaller, InstallKind.AppImage, InstallKind.Flatpak, InstallKind.Deb }
            .Select(AssetFor).FirstOrDefault(a => a is not null)?.Version;

    /// <summary>"v0.3.4" / "0.3.4" → 0.3.4 (major.minor.patch, numbers only); null otherwise.</summary>
    public static Version? ParseTag(string? tag)
    {
        var match = TagPattern().Match(tag ?? "");
        return match.Success && Version.TryParse(match.Groups[1].Value, out var version) ? version : null;
    }

    /// <summary>A plain file name: no folder, no "..", nothing a path could be made of.</summary>
    internal static bool SafeName(string name) =>
        name.Length is > 0 and < 200 && SafeNamePattern().IsMatch(name) && !name.StartsWith('.');

    [GeneratedRegex(@"^([0-9a-fA-F]{64}) [ *]([^\s]+)$")]
    private static partial Regex SumLine();

    [GeneratedRegex(@"^[A-Za-z0-9._+-]+$")]
    private static partial Regex SafeNamePattern();

    [GeneratedRegex(@"^v?(\d+\.\d+\.\d+)$")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"^any360-launcher-(\d+\.\d+\.\d+)-windows-x64-setup\.exe$")]
    private static partial Regex WindowsSetup();

    [GeneratedRegex(@"^any360-launcher-(\d+\.\d+\.\d+)-linux-x86_64\.AppImage$")]
    private static partial Regex AppImageName();

    [GeneratedRegex(@"^any360-launcher-(\d+\.\d+\.\d+)-linux-x86_64\.flatpak$")]
    private static partial Regex FlatpakName();

    [GeneratedRegex(@"^any360-launcher_(\d+\.\d+\.\d+)_amd64\.deb$")]
    private static partial Regex DebName();
}
