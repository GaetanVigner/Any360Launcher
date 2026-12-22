using System.Diagnostics;
using System.Net;
using System.Text;
using LauncherUpdate;

namespace Any360Launcher.Tests;

/// <summary>
/// LauncherUpdate: the signature check (Ed25519, OpenPGP, the release key), the
/// signed manifest, how an install is recognized, and the updater end to end
/// against a fake GitHub (check, throttle, offline, refusals, install).
/// </summary>
public class LauncherUpdateTests
{
    private static byte[] Data(string name)
    {
        // Embedded as TestData/LauncherUpdate/<name> (RecursiveDir keeps Windows' separator: compare with '/').
        var assembly = typeof(LauncherUpdateTests).Assembly;
        var resource = assembly.GetManifestResourceNames().SingleOrDefault(n => n.Replace('\\', '/') == $"TestData/LauncherUpdate/{name}")
            ?? throw new FileNotFoundException(name);
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(string name) => Encoding.ASCII.GetString(Data(name));

    private static OpenPgp.PublicKey TestKey => OpenPgp.ReadPublicKey(Text("test-key.asc"))!;

    // ---- Ed25519 (RFC 8032 §7.1, tests 1–3) ----

    [Theory]
    [InlineData("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a", "",
        "e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b")]
    [InlineData("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c", "72",
        "92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00")]
    [InlineData("fc51cd8e6218a1a38da47ed00230f0580816ed13ba3303ac5deb911548908025", "af82",
        "6291d657deec24024827e69c3abe01a30ce548a284743a445e3680d7db5ac3ac18ff9b538d16f290ae67f760984dc6594a7c15e9716ed28dc027beceea1ec40a")]
    public void Ed25519_verifies_the_rfc_vectors_and_refuses_any_change(string key, string message, string signature)
    {
        var k = Convert.FromHexString(key);
        var m = Convert.FromHexString(message);
        var s = Convert.FromHexString(signature);
        Assert.True(Ed25519.Verify(k, m, s));

        Assert.False(Ed25519.Verify(k, [.. m, 0], s));
        var flipped = (byte[])s.Clone();
        flipped[10] ^= 1;
        Assert.False(Ed25519.Verify(k, m, flipped));
        var otherKey = (byte[])k.Clone();
        otherKey[0] ^= 1;
        Assert.False(Ed25519.Verify(otherKey, m, s));
        Assert.False(Ed25519.Verify(k, m, s.AsSpan(0, 63)));
    }

    // ---- OpenPGP and the release key ----

    [Fact]
    public void The_compiled_in_release_key_is_the_pinned_one()
    {
        Assert.Equal(ReleaseKey.Fingerprint, ReleaseKey.Key.Fingerprint);
        Assert.Equal(32, ReleaseKey.Key.Point.Length);
    }

    [Fact]
    public void A_real_release_signature_verifies_with_the_release_key()
    {
        Assert.True(OpenPgp.VerifyDetached(Data("release-0.3.3.SHA256SUMS"), Text("release-0.3.3.SHA256SUMS.asc"), ReleaseKey.Key));
    }

    [Fact]
    public void A_changed_list_a_changed_signature_or_another_key_is_refused()
    {
        var sums = Data("release-0.3.3.SHA256SUMS");
        var asc = Text("release-0.3.3.SHA256SUMS.asc");

        var tampered = (byte[])sums.Clone();
        tampered[0] = tampered[0] == (byte)'0' ? (byte)'1' : (byte)'0';
        Assert.False(OpenPgp.VerifyDetached(tampered, asc, ReleaseKey.Key));
        Assert.False(OpenPgp.VerifyDetached([.. sums, (byte)'\n'], asc, ReleaseKey.Key));

        // Another key (the tests' own) does not verify the release, nor the release key the tests' fixtures.
        Assert.False(OpenPgp.VerifyDetached(sums, asc, TestKey));
        Assert.False(OpenPgp.VerifyDetached(Data("test-0.4.0.SHA256SUMS"), Text("test-0.4.0.SHA256SUMS.asc"), ReleaseKey.Key));

        // A damaged armor (base64 or checksum line) is not read at all.
        var lines = asc.Replace("\r", "").Split('\n');
        var body = Array.FindIndex(lines, l => l.Length > 40);
        lines[body] = (lines[body][0] == 'A' ? 'B' : 'A') + lines[body][1..];
        Assert.False(OpenPgp.VerifyDetached(sums, string.Join('\n', lines), ReleaseKey.Key));
        Assert.False(OpenPgp.VerifyDetached(sums, "not a signature", ReleaseKey.Key));
    }

    [Fact]
    public void Sha256_and_sha512_signatures_are_both_read()
    {
        var sums = Data("test-0.4.0.SHA256SUMS");
        Assert.True(OpenPgp.VerifyDetached(sums, Text("test-0.4.0.SHA256SUMS.asc"), TestKey));
        Assert.True(OpenPgp.VerifyDetached(sums, Text("test-0.4.0.SHA256SUMS.sha512.asc"), TestKey));
    }

    // ---- The signed manifest ----

    [Fact]
    public void The_manifest_names_each_install_kinds_package_and_the_release_version()
    {
        var manifest = ReleaseManifest.Parse(Text("release-0.3.3.SHA256SUMS"));
        Assert.Equal(new Version(0, 3, 3), manifest.ReleaseVersion());
        Assert.Equal("any360-launcher-0.3.3-windows-x64-setup.exe", manifest.AssetFor(InstallKind.WindowsInstaller)?.Name);
        Assert.Equal("d24c47efa0b581fd33404d7df88be968d1fa6b4e8df2f93c28923cb4cf0febcf", manifest.AssetFor(InstallKind.WindowsInstaller)?.Sha256);
        Assert.Equal("any360-launcher-0.3.3-linux-x86_64.AppImage", manifest.AssetFor(InstallKind.AppImage)?.Name);
        Assert.Equal("any360-launcher-0.3.3-linux-x86_64.flatpak", manifest.AssetFor(InstallKind.Flatpak)?.Name);
        Assert.Equal("any360-launcher_0.3.3_amd64.deb", manifest.AssetFor(InstallKind.Deb)?.Name);
        Assert.Null(manifest.AssetFor(InstallKind.Manual));
    }

    [Fact]
    public void Only_the_release_builds_names_count_and_never_a_path()
    {
        var hash = new string('a', 64);
        var manifest = ReleaseManifest.Parse(
            $"{hash}  Any360.Launcher_0.9.0_x64-setup.exe\n" +
            $"{hash}  ../any360-launcher-0.9.0-windows-x64-setup.exe\n" +
            $"{hash}  dir/any360-launcher-0.9.0-linux-x86_64.AppImage\n" +
            $"{hash} *any360-launcher_0.9.0_amd64.deb\r\n" +
            "nothash  any360-launcher-0.9.0-linux-x86_64.flatpak\n");
        Assert.Null(manifest.AssetFor(InstallKind.WindowsInstaller));
        Assert.Null(manifest.AssetFor(InstallKind.AppImage));
        Assert.Null(manifest.AssetFor(InstallKind.Flatpak));
        Assert.Equal("any360-launcher_0.9.0_amd64.deb", manifest.AssetFor(InstallKind.Deb)?.Name);
        Assert.False(ReleaseManifest.SafeName(".hidden"));
        Assert.False(ReleaseManifest.SafeName("a/b"));
        Assert.False(ReleaseManifest.SafeName("a\\b"));
    }

    [Theory]
    [InlineData("v0.3.4", "0.3.4")]
    [InlineData("0.10.0", "0.10.0")]
    [InlineData("v0.3.4-rc1", null)]
    [InlineData("latest", null)]
    [InlineData(null, null)]
    public void Tags_are_plain_versions(string? tag, string? expected)
    {
        Assert.Equal(expected, ReleaseManifest.ParseTag(tag)?.ToString(3));
    }

    [Fact]
    public void Versions_compare_as_numbers()
    {
        Assert.True(ReleaseManifest.ParseTag("v0.3.10") > ReleaseManifest.ParseTag("v0.3.9"));
    }

    // ---- How the launcher was installed ----

    private static UpdateSystem System(string os, Dictionary<string, string>? variables = null, string? processPath = null, params string[] files) => new()
    {
        Os = os,
        Variable = name => variables?.GetValueOrDefault(name),
        ProcessPath = () => processPath,
        FileExists = path => files.Contains(path.Replace('\\', '/')),
    };

    [Fact]
    public void Install_kinds_are_recognized_from_where_the_launcher_runs()
    {
        Assert.Equal(InstallKind.WindowsInstaller, LauncherUpdater.Probe(System("windows", null, "C:/Apps/Any360 Launcher/any360launcher-open.exe", "C:/Apps/Any360 Launcher/uninstall.exe")));
        Assert.Equal(InstallKind.Manual, LauncherUpdater.Probe(System("windows", null, "C:/dev/Any360Launcher.App.exe")));
        Assert.Equal(InstallKind.Flatpak, LauncherUpdater.Probe(System("linux", new() { ["FLATPAK_ID"] = "io.github.gaetanvigner.any360launcher" }, "/app/bin/any360launcher-open")));
        Assert.Equal(InstallKind.Flatpak, LauncherUpdater.Probe(System("linux", null, "/app/bin/x", "/.flatpak-info")));
        Assert.Equal(InstallKind.AppImage, LauncherUpdater.Probe(System("linux", new() { ["APPIMAGE"] = "/home/deck/Apps/launcher.AppImage" }, "/tmp/.mount_x/usr/bin/x", "/home/deck/Apps/launcher.AppImage")));
        Assert.Equal(InstallKind.Deb, LauncherUpdater.Probe(System("linux", null, "/usr/bin/any360launcher-open")));
        Assert.Equal(InstallKind.Manual, LauncherUpdater.Probe(System("linux", null, "/home/me/build/any360launcher-open")));
        Assert.Equal(InstallKind.Manual, LauncherUpdater.Probe(System("macos", null, "/Applications/Any360 Launcher.app/Contents/MacOS/x")));
        Assert.True(LauncherUpdater.CanInstall(InstallKind.WindowsInstaller));
        Assert.True(LauncherUpdater.CanInstall(InstallKind.AppImage));
        Assert.False(LauncherUpdater.CanInstall(InstallKind.Flatpak));
        Assert.False(LauncherUpdater.CanInstall(InstallKind.Deb));
    }

    [Fact]
    public void The_new_appimage_starts_without_the_old_ones_mount()
    {
        var environment = new Dictionary<string, string?>
        {
            ["APPIMAGE"] = "/home/a/l.AppImage",
            ["APPDIR"] = "/tmp/.mount_abc",
            ["ARGV0"] = "l.AppImage",
            ["OWD"] = "/home/a",
            ["LD_LIBRARY_PATH"] = "/tmp/.mount_abc/usr/lib",
            ["XDG_DATA_DIRS"] = "/tmp/.mount_abc/usr/share:/usr/local/share:/usr/share",
            ["GDK_PIXBUF_MODULE_FILE"] = "/tmp/.mount_abc/usr/lib/loaders.cache",
            ["HOME"] = "/home/a",
            ["PATH"] = "/usr/bin:/bin",
        };
        LauncherUpdater.CleanAppImageEnvironment(environment, "/tmp/.mount_abc");
        Assert.Equal(["HOME", "PATH", "XDG_DATA_DIRS"], environment.Keys.Order().ToArray());
        Assert.Equal("/usr/local/share:/usr/share", environment["XDG_DATA_DIRS"]);
    }

    // ---- The updater against a fake GitHub ----

    private const string Repo = LauncherUpdater.Repository;

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public readonly Dictionary<string, Func<HttpResponseMessage>> Routes = new(StringComparer.Ordinal);
        public readonly List<string> Requests = [];

        public void Latest(string tag) => Routes[$"https://github.com/{Repo}/releases/latest"] = () =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri($"https://github.com/{Repo}/releases/tag/{tag}");
            return response;
        };

        /// <summary>A release file: github.com redirects to the asset host, which serves the bytes.</summary>
        public void File(string tag, string name, byte[] content)
        {
            var asset = $"https://release-assets.example/{tag}/{name}";
            Routes[$"https://github.com/{Repo}/releases/download/{tag}/{name}"] = () =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location = new Uri(asset);
                return response;
            };
            Routes[asset] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            return Task.FromResult(Routes.TryGetValue(url, out var answer) ? answer() : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class Harness : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "any360-update-" + Guid.NewGuid().ToString("N"));
        public readonly FakeGitHub GitHub = new();
        public readonly List<ProcessStartInfo> Started = [];
        public int Exits;
        public bool Online = true;
        public DateTimeOffset Now = DateTimeOffset.Parse("2026-12-22T12:00:00Z");
        public readonly Dictionary<string, string> Variables = [];

        public Harness() => Directory.CreateDirectory(Root);

        public string Data => Path.Combine(Root, "data");

        public LauncherUpdater Updater(string current, string os = "windows", OpenPgp.PublicKey? key = null)
        {
            var exe = Path.Combine(Root, "app", "any360launcher-open.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
            File.WriteAllText(Path.Combine(Root, "app", "uninstall.exe"), "");
            return new LauncherUpdater(new UpdateSystem
            {
                Os = os,
                Current = Version.Parse(current),
                DataRoot = Data,
                Variable = name => Variables.GetValueOrDefault(name),
                ProcessPath = () => exe,
                FileExists = File.Exists,
                NetworkAvailable = () => Online,
                Now = () => Now,
                Handler = GitHub,
                Key = key ?? ReleaseKey.Key,
                Start = Started.Add,
                Exit = () => Exits++,
            });
        }

        /// <summary>The real v0.3.3 release's signed list.</summary>
        public void Release033(string tag = "v0.3.3")
        {
            GitHub.Latest(tag);
            GitHub.File(tag, "SHA256SUMS", LauncherUpdateTests.Data("release-0.3.3.SHA256SUMS"));
            GitHub.File(tag, "SHA256SUMS.asc", LauncherUpdateTests.Data("release-0.3.3.SHA256SUMS.asc"));
        }

        /// <summary>A 0.4.0 release signed by the tests' key, with small fake packages.</summary>
        public void Release040(byte[]? installer = null)
        {
            GitHub.Latest("v0.4.0");
            GitHub.File("v0.4.0", "SHA256SUMS", LauncherUpdateTests.Data("test-0.4.0.SHA256SUMS"));
            GitHub.File("v0.4.0", "SHA256SUMS.asc", LauncherUpdateTests.Data("test-0.4.0.SHA256SUMS.asc"));
            GitHub.File("v0.4.0", "any360-launcher-0.4.0-windows-x64-setup.exe", installer ?? LauncherUpdateTests.Data("any360-launcher-0.4.0-windows-x64-setup.exe"));
            GitHub.File("v0.4.0", "any360-launcher-0.4.0-linux-x86_64.AppImage", LauncherUpdateTests.Data("any360-launcher-0.4.0-linux-x86_64.AppImage"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task<UpdateState> Settled(LauncherUpdater updater)
    {
        for (var i = 0; i < 200; i++)
        {
            var state = updater.State(true);
            if (state.Status is not ("downloading" or "checking"))
            {
                return state;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("the install never finished");
    }

    [Fact]
    public async Task Up_to_date_then_start_up_checks_wait_for_the_interval()
    {
        using var h = new Harness();
        h.Release033();
        var updater = h.Updater("0.3.3");

        var state = await updater.CheckAsync(auto: true, autoCheck: true);
        Assert.Equal("upToDate", state.Status);
        Assert.Equal("0.3.3", state.Latest);
        Assert.Equal("installer", state.Kind);
        Assert.Single(h.GitHub.Requests);
        Assert.DoesNotContain(h.GitHub.Requests, r => r.Contains("api.github.com"));

        // A new session an hour later: no request; seven hours later: one.
        h.Now = h.Now.AddHours(1);
        Assert.Equal("upToDate", (await h.Updater("0.3.3").CheckAsync(true, true)).Status);
        Assert.Single(h.GitHub.Requests);
        h.Now = h.Now.AddHours(6);
        await h.Updater("0.3.3").CheckAsync(true, true);
        Assert.Equal(2, h.GitHub.Requests.Count);

        // "Check now" always asks.
        await updater.CheckAsync(auto: false, autoCheck: true);
        Assert.Equal(3, h.GitHub.Requests.Count);
    }

    [Fact]
    public async Task No_check_when_the_option_is_off_or_offline()
    {
        using var h = new Harness();
        h.Release033();
        var updater = h.Updater("0.3.2");

        var off = await updater.CheckAsync(auto: true, autoCheck: false);
        Assert.Equal("idle", off.Status);
        Assert.False(off.AutoCheck);
        Assert.Empty(h.GitHub.Requests);

        h.Online = false;
        Assert.Equal("offline", (await updater.CheckAsync(auto: false, autoCheck: true)).Status);
        Assert.Empty(h.GitHub.Requests);
    }

    [Fact]
    public async Task A_newer_signed_release_is_offered_with_its_package()
    {
        using var h = new Harness();
        h.Release033();
        var state = await h.Updater("0.3.2").CheckAsync(true, true);
        Assert.Equal("available", state.Status);
        Assert.Equal("0.3.3", state.Latest);
        Assert.Equal("any360-launcher-0.3.3-windows-x64-setup.exe", state.Asset);
        Assert.Equal($"https://github.com/{Repo}/releases/tag/v0.3.3", state.ReleaseUrl);
        Assert.True(state.CanInstall);
        Assert.Null(state.Error);
    }

    [Fact]
    public async Task Flatpak_and_deb_get_the_command_not_an_install()
    {
        using var h = new Harness();
        h.Release033();
        h.Variables["FLATPAK_ID"] = "io.github.gaetanvigner.any360launcher";
        var flatpak = await h.Updater("0.3.2", os: "linux").CheckAsync(true, true);
        Assert.Equal("flatpak", flatpak.Kind);
        Assert.False(flatpak.CanInstall);
        Assert.Equal("flatpak install --user any360-launcher-0.3.3-linux-x86_64.flatpak", flatpak.Command);
    }

    [Fact]
    public async Task A_bad_signature_or_a_replayed_list_is_refused()
    {
        using var h = new Harness();
        h.Release033();
        var tampered = Data("release-0.3.3.SHA256SUMS");
        tampered[0] = tampered[0] == (byte)'0' ? (byte)'1' : (byte)'0';
        h.GitHub.File("v0.3.3", "SHA256SUMS", tampered);
        var bad = await h.Updater("0.3.2").CheckAsync(false, true);
        Assert.Equal("error", bad.Status);
        Assert.Equal("signature", bad.Error);
        Assert.False(bad.CanInstall);

        // The genuine, signed 0.3.3 list served as a "v0.3.5" release: its names say 0.3.3.
        using var r = new Harness();
        r.Release033(tag: "v0.3.5");
        var replay = await r.Updater("0.3.4").CheckAsync(false, true);
        Assert.Equal("manifest", replay.Error);
    }

    [Fact]
    public async Task Github_unreachable_or_odd_answers_are_quiet_errors()
    {
        using var h = new Harness();
        var updater = h.Updater("0.3.2");
        Assert.Equal("http", (await updater.CheckAsync(false, true)).Error);   // 404 on releases/latest

        h.GitHub.Routes[$"https://github.com/{Repo}/releases/latest"] = () => throw new HttpRequestException("no route to host");
        var offline = await updater.CheckAsync(false, true);
        Assert.Equal("offline", offline.Status);
        Assert.Equal("network", offline.Error);
    }

    [Fact]
    public async Task Windows_downloads_checks_and_runs_the_installer_silently()
    {
        using var h = new Harness();
        h.Release040();
        var updater = h.Updater("0.3.4", key: TestKey);
        Assert.Equal("available", (await updater.CheckAsync(true, true)).Status);

        Assert.Equal("downloading", updater.Install(gameRunning: false, autoCheck: true).Status);
        var done = await Settled(updater);

        Assert.Equal("installing", done.Status);
        var start = Assert.Single(h.Started);
        Assert.Equal(Path.Combine(h.Data, "updates", "any360-launcher-0.4.0-windows-x64-setup.exe"), start.FileName);
        Assert.Equal("/P /UPDATE /R", start.Arguments);
        Assert.True(start.UseShellExecute);
        Assert.Equal(1, h.Exits);
        Assert.Equal(Data("any360-launcher-0.4.0-windows-x64-setup.exe"), File.ReadAllBytes(start.FileName));

        // The next start clears the installer it left.
        h.Updater("0.4.0");
        Assert.False(File.Exists(start.FileName));
    }

    [Fact]
    public async Task A_download_that_does_not_match_the_signed_hash_is_deleted_and_never_run()
    {
        using var h = new Harness();
        h.Release040(installer: Encoding.ASCII.GetBytes("something else\n"));
        var updater = h.Updater("0.3.4", key: TestKey);
        await updater.CheckAsync(true, true);
        updater.Install(false, true);
        var state = await Settled(updater);

        Assert.Equal("available", state.Status);
        Assert.Equal("hash", state.Error);
        Assert.Empty(h.Started);
        Assert.Equal(0, h.Exits);
        Assert.False(File.Exists(Path.Combine(h.Data, "updates", "any360-launcher-0.4.0-windows-x64-setup.exe")));
    }

    [Fact]
    public async Task Never_while_a_game_runs_nor_without_a_checked_update()
    {
        using var h = new Harness();
        h.Release040();
        var updater = h.Updater("0.3.4", key: TestKey);
        Assert.Equal("notAvailable", updater.Install(false, true).Error);

        await updater.CheckAsync(true, true);
        var refused = updater.Install(gameRunning: true, autoCheck: true);
        Assert.Equal("gameRunning", refused.Error);
        Assert.Equal("available", refused.Status);
        Assert.Empty(h.Started);
    }

    [Fact]
    public async Task An_appimage_is_replaced_in_place_and_restarted()
    {
        using var h = new Harness();
        h.Release040();
        var appImage = Path.Combine(h.Root, "Apps", "Any360 Launcher.AppImage");
        Directory.CreateDirectory(Path.GetDirectoryName(appImage)!);
        File.WriteAllText(appImage, "old");
        h.Variables["APPIMAGE"] = appImage;
        h.Variables["APPDIR"] = "/tmp/.mount_old";
        var updater = h.Updater("0.3.4", os: "linux", key: TestKey);
        Assert.Equal(InstallKind.AppImage, updater.Kind);

        await updater.CheckAsync(true, true);
        updater.Install(false, true);
        var state = await Settled(updater);

        Assert.Equal("installing", state.Status);
        Assert.Equal(Data("any360-launcher-0.4.0-linux-x86_64.AppImage"), File.ReadAllBytes(appImage));
        Assert.Equal(["Any360 Launcher.AppImage"], Directory.GetFiles(Path.GetDirectoryName(appImage)!).Select(Path.GetFileName));
        var start = Assert.Single(h.Started);
        Assert.Equal(appImage, start.FileName);
        Assert.False(start.UseShellExecute);
        Assert.False(start.Environment.ContainsKey("APPIMAGE"));
        Assert.Equal(1, h.Exits);
    }
}
