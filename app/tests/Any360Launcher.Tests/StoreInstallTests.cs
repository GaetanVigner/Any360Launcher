using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Any360Launcher.Core;
using NetVue.Core;
using Library;
using Store;

namespace Any360Launcher.Tests;

/// <summary>Builds XDVDFS images the way Xbox 360 discs lay them out (tests only).</summary>
public static class DiscImage
{
    private const int Sector = XdvdfsImage.SectorBytes;

    /// <summary>files: path (with '/') → content. Subfolders become directory entries.</summary>
    public static byte[] Build(Dictionary<string, byte[]> files, long partitionOffset = 0)
    {
        var sectors = new List<byte[]>();
        int Allocate(byte[] data)
        {
            var first = 33 + sectors.Count;
            for (var i = 0; i < Math.Max(1, (data.Length + Sector - 1) / Sector); i++)
            {
                var chunk = new byte[Sector];
                data.AsSpan(i * Sector, Math.Min(Sector, Math.Max(0, data.Length - i * Sector))).CopyTo(chunk);
                sectors.Add(chunk);
            }

            return first;
        }

        (int Sector, int Size) Directory(string prefix)
        {
            var names = files.Keys.Where(p => p.StartsWith(prefix, StringComparison.Ordinal))
                .Select(p => p[prefix.Length..].Split('/')[0]).Distinct().ToList();
            var entries = new List<(string Name, int Sector, int Size, bool Dir)>();
            foreach (var name in names)
            {
                if (files.TryGetValue(prefix + name, out var data))
                {
                    entries.Add((name, Allocate(data), data.Length, false));
                }
                else
                {
                    var (s, size) = Directory(prefix + name + "/");
                    entries.Add((name, s, size, true));
                }
            }

            // A right-leaning chain: each entry's right child is the next one.
            var dir = new List<byte>();
            var offsets = new List<int>();
            foreach (var e in entries)
            {
                offsets.Add(dir.Count);
                var length = 14 + e.Name.Length;
                dir.AddRange(new byte[length + (4 - length % 4) % 4]);
            }

            var bytes = dir.ToArray();
            for (var i = 0; i < entries.Count; i++)
            {
                var at = bytes.AsSpan(offsets[i]);
                BinaryPrimitives.WriteUInt16LittleEndian(at, 0);
                BinaryPrimitives.WriteUInt16LittleEndian(at[2..], (ushort)(i + 1 < entries.Count ? offsets[i + 1] / 4 : 0));
                BinaryPrimitives.WriteUInt32LittleEndian(at[4..], (uint)entries[i].Sector);
                BinaryPrimitives.WriteUInt32LittleEndian(at[8..], (uint)entries[i].Size);
                at[12] = (byte)(entries[i].Dir ? 0x10 : 0x20);
                at[13] = (byte)entries[i].Name.Length;
                Encoding.ASCII.GetBytes(entries[i].Name).CopyTo(at[14..]);
            }

            return (Allocate(bytes), bytes.Length);
        }

        var (root, rootSize) = Directory("");
        var descriptor = new byte[Sector];
        var magic = Encoding.ASCII.GetBytes("MICROSOFT*XBOX*MEDIA");
        magic.CopyTo(descriptor, 0);
        magic.CopyTo(descriptor, 0x7EC);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(20), (uint)root);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(24), (uint)rootSize);

        using var image = new MemoryStream();
        image.Write(new byte[partitionOffset + 32L * Sector]);
        image.Write(descriptor);
        foreach (var sector in sectors)
        {
            image.Write(sector);
        }

        return image.ToArray();
    }
}

public sealed class XdvdfsTests
{
    private static string Write(byte[] image)
    {
        var path = Path.Combine(TestEnvironment.NewFolder("iso"), "disc.iso");
        File.WriteAllBytes(path, image);
        return path;
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(0xFD90000L)] // XGD2 game partition
    [InlineData(0x2080000L)] // XGD3 game partition
    public void Lists_files_and_folders_and_reads_them(long partition)
    {
        var big = RandomNumberGenerator.GetBytes(5000);
        var path = Write(DiscImage.Build(new()
        {
            ["default.xex"] = [1, 2, 3],
            ["Audio/Music.xwb"] = big,
            ["Audio/Voices/en.xwb"] = [9],
            ["$SystemUpdate/su.bin"] = [7],
        }, partition));

        using var image = XdvdfsImage.Open(path);
        Assert.Equal(partition, image.PartitionOffset);
        Assert.Equal(["$SystemUpdate/su.bin", "Audio/Music.xwb", "Audio/Voices/en.xwb", "default.xex"], image.Files.Select(f => f.Path).Order(StringComparer.Ordinal));
        var music = image.Find("audio/MUSIC.xwb")!;
        using var copy = new MemoryStream();
        image.CopyTo(music, copy);
        Assert.Equal(big, copy.ToArray());
    }

    [Fact]
    public void Not_an_image_and_truncated_images_are_reported()
    {
        var notImage = Write(new byte[100_000]);
        Assert.Equal(XdvdfsStatus.NotAnImage, Assert.Throws<XdvdfsException>(() => XdvdfsImage.Open(notImage)).Status);

        // The builder writes the directory last: cutting the end loses it.
        var full = DiscImage.Build(new() { ["default.xex"] = new byte[4096] });
        var truncated = Write(full[..(full.Length - 3000)]);
        Assert.Equal(XdvdfsStatus.Truncated, Assert.Throws<XdvdfsException>(() => XdvdfsImage.Open(truncated)).Status);
    }

    [Theory]
    [InlineData("CON")]
    [InlineData("lpt1.txt")]
    [InlineData("a:b")]
    [InlineData("..")]
    [InlineData("trailing.")]
    public void Unsafe_names_are_refused(string name) => Assert.False(XdvdfsImage.IsSafeName(name));

    [Fact]
    public void Plain_names_are_fine() => Assert.True(XdvdfsImage.IsSafeName("$SystemUpdate"));
}

public sealed class CatalogTests
{
    public static CatalogTitle Title(string id = "demo", string sha = "", long size = 3) => new(
        id, "Demo", "4D5307DC", "owner/demo", "A demo",
        new DiscSpec(sha.Length > 0 ? sha : new string('A', 64), size, null),
        [new CatalogAsset(Catalog.CurrentOs, "Demo-*-x64.zip")],
        [new CatalogExecutable(Catalog.CurrentOs, "bin/demo.exe")],
        ["--game_data_root={game}", "--user_data_root={userData}", "--x"],
        [new ManifestOption("fpsLimit", "--fps={value}")],
        "{userData}/saves");

    [Fact]
    public void A_good_catalog_validates()
    {
        Assert.Empty(Catalog.Validate(new CatalogFile(1, [Title()])));
    }

    [Fact]
    public void Every_problem_is_listed()
    {
        var bad = Title("Bad Id") with { Repo = "nope", Disc = new DiscSpec("xyz", 0, null), Assets = [new CatalogAsset("plan9", "x.zip")], Arguments = ["{gaem}"] };
        var errors = Catalog.Validate(new CatalogFile(2, [bad, Title(), Title()]));
        Assert.Contains(errors, e => e.Contains("version 2"));
        Assert.Contains(errors, e => e.Contains("lowercase"));
        Assert.Contains(errors, e => e.Contains("owner/name"));
        Assert.Contains(errors, e => e.Contains("xexSha256"));
        Assert.Contains(errors, e => e.Contains("no executable for plan9"));
        Assert.Contains(errors, e => e.Contains("{gaem}"));
        Assert.Contains(errors, e => e.Contains("listed twice"));
    }

    [Fact]
    public void A_release_state_other_than_alpha_beta_or_release_is_an_error()
    {
        foreach (var state in Catalog.ReleaseStates)
        {
            Assert.Empty(Catalog.Validate(new CatalogFile(1, [Title() with { State = state, Glyphs = true }])));
        }

        foreach (var state in new[] { "gold", "Beta", "" })
        {
            var errors = Catalog.Validate(new CatalogFile(1, [Title() with { State = state }]));
            Assert.Equal($"'demo': state must be alpha, beta or release, not '{state}'", Assert.Single(errors));
        }
    }

    /// <summary>A catalog.json as Any360Catalog wrote it before "glyphs" and "state", and the same title with them.</summary>
    private static string CatalogJson(string extra = "") => $$"""
        { "version": 1, "titles": [ {
          "id": "demo", "title": "Demo", "titleId": "4D5307DC", "repo": "owner/demo", "description": "A demo",
          "disc": { "xexSha256": "{{new string('A', 64)}}", "xexSize": 3, "excluded": ["$SystemUpdate/"] },
          "assets": [ { "os": "windows", "name": "Demo-*-windows-x64.zip" } ],
          "executable": [ { "os": "windows", "path": "demo.exe" } ],
          "arguments": ["--game_data_root={game}"], "options": null, "saves": null,
          "cover": "art/demo/cover.jpg", "hero": "art/demo/hero.jpg"{{extra}}
        } ] }
        """;

    [Theory]
    [InlineData("", null, null)]
    [InlineData(""", "glyphs": true, "state": "beta" """, true, "beta")]
    [InlineData(""", "glyphs": false, "state": "alpha" """, false, "alpha")]
    public async Task A_catalog_loads_with_or_without_glyphs_and_state(string extra, bool? glyphs, string? state)
    {
        var file = Path.Combine(TestEnvironment.NewFolder("catalog"), "catalog.json");
        File.WriteAllText(file, CatalogJson(extra));
        Environment.SetEnvironmentVariable("ANY360_CATALOG", file);
        try
        {
            var (catalog, problem) = await new CatalogClient().LoadAsync();
            Assert.Null(problem);
            var title = Assert.Single(catalog.Titles);
            Assert.Equal("demo", title.Id);
            Assert.Equal(glyphs, title.Glyphs);
            Assert.Equal(state, title.State);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_CATALOG", null);
        }
    }

    [Fact]
    public async Task A_catalog_with_an_unknown_state_is_refused()
    {
        var file = Path.Combine(TestEnvironment.NewFolder("catalog"), "catalog.json");
        File.WriteAllText(file, CatalogJson(""", "state": "gold" """));
        Environment.SetEnvironmentVariable("ANY360_CATALOG", file);
        try
        {
            var (_, problem) = await new CatalogClient().LoadAsync();
            Assert.Contains("state must be alpha, beta or release", problem);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_CATALOG", null);
        }
    }

    [Theory]
    [InlineData("Demo-*-x64.zip", "Demo-v1.2-x64.zip", true)]
    [InlineData("Demo-*-x64.zip", "demo-v1.2-X64.ZIP", true)]
    [InlineData("Demo-*-x64.zip", "Demo-v1.2-arm64.zip", false)]
    [InlineData("Demo.zip", "Demo.zip.sha256", false)]
    [InlineData("CrackdownRewrite-*-windows-x64.zip", "CrackdownRewrite-v2026.11.16-windows-x64-standalone.zip", false)] // the release's standalone archive is never the store's download
    public void Asset_patterns(string pattern, string name, bool matches) => Assert.Equal(matches, Catalog.AssetMatches(pattern, name));

    [Fact]
    public void Placeholders_become_the_bundle_folders()
    {
        var paths = new InstallPaths("/b");
        Assert.Equal($"--game_data_root={Path.Combine("/b", "game")}", Catalog.Resolve("--game_data_root={game}", paths));
        Assert.Equal(Path.Combine("/b", "user_data") + "/saves", Catalog.Resolve("{userData}/saves", paths));
    }

    [Fact]
    public async Task The_catalog_is_read_from_a_file_and_falls_back_to_the_last_good_one()
    {
        var file = Path.Combine(TestEnvironment.NewFolder("catalog"), "catalog.json");
        File.WriteAllBytes(file, NetVue.Core.NetVueJson.SerializeToUtf8Bytes(new CatalogFile(1, [Title()])));
        Environment.SetEnvironmentVariable("ANY360_CATALOG", file);
        try
        {
            var (catalog, problem) = await new CatalogClient().LoadAsync();
            Assert.Null(problem);
            Assert.Equal("demo", Assert.Single(catalog.Titles).Id);

            File.WriteAllText(file, "{ broken");
            var (cached, why) = await new CatalogClient().LoadAsync();
            Assert.Equal("demo", Assert.Single(cached.Titles).Id);
            Assert.Contains("dernière version connue", why);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_CATALOG", null);
        }
    }
}

public sealed class InstallerTests
{
    private static readonly byte[] Xex = StoreSpaTests.Xex(StoreSpaTests.DemoSpa());
    private static readonly string XexSha = Convert.ToHexString(SHA256.HashData(Xex));

    private static CatalogTitle Title(string id) => CatalogTests.Title(id, XexSha, Xex.Length);

    /// <summary>GitHub's latest release of owner/demo, with a build zip.</summary>
    private sealed class FakeGitHub(byte[] zip, string assetName = "Demo-v1.0-x64.zip", HttpStatusCode latest = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (url.EndsWith("/releases/latest", StringComparison.Ordinal))
            {
                var json = $$"""{ "tag_name": "v1.0", "assets": [ { "name": "{{assetName}}", "url": "https://api.github.com/repos/owner/demo/releases/assets/1", "size": {{zip.Length}} } ] }""";
                return Task.FromResult(new HttpResponseMessage(latest) { Content = new StringContent(json) });
            }

            Assert.Contains("application/octet-stream", request.Headers.Accept.ToString());
            Assert.Equal("Any360Launcher/1.0", request.Headers.UserAgent.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) });
        }
    }

    private static byte[] BuildZip(bool withExe = true, string top = "Demo-v1.0")
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (withExe)
            {
                using var w = zip.CreateEntry($"{top}/bin/demo.exe").Open();
                w.Write([0x4D, 0x5A]);
            }

            using var r = zip.CreateEntry($"{top}/README.txt").Open();
            r.Write("hi"u8);
        }

        return buffer.ToArray();
    }

    private static string Iso(Dictionary<string, byte[]>? extra = null, byte[]? xex = null)
    {
        var files = new Dictionary<string, byte[]> { ["default.xex"] = xex ?? Xex, ["data/level1.pak"] = [1, 2, 3, 4], ["$SystemUpdate/su.bin"] = [5] };
        foreach (var (k, v) in extra ?? [])
        {
            files[k] = v;
        }

        var path = Path.Combine(TestEnvironment.NewFolder("iso"), "disc.iso");
        File.WriteAllBytes(path, DiscImage.Build(files));
        return path;
    }

    private static string NewId() => "t" + Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Download_then_disc_makes_a_game_of_the_library()
    {
        var id = NewId();
        var title = Title(id);
        var installer = new Installer(new FakeGitHub(BuildZip()));
        Assert.Equal("available", Installer.State(title));

        var message = await installer.DownloadBuildAsync(title, null, new JobProgress(), CancellationToken.None);
        Assert.Contains("v1.0", message);
        Assert.Equal("needs-disc", Installer.State(title));
        var paths = InstallPaths.For(id);
        Assert.True(File.Exists(Path.Combine(paths.Build, "bin", "demo.exe"))); // the zip's top folder is the build
        Assert.False(File.Exists(paths.Manifest));

        var progress = new JobProgress();
        var activated = await installer.ActivateDiscAsync(title, Iso(), null, progress, CancellationToken.None);
        Assert.Contains("2 succès", activated);
        Assert.Equal("installed", Installer.State(title));
        Assert.True(File.Exists(Path.Combine(paths.Game, "data", "level1.pak")));
        Assert.False(Directory.Exists(Path.Combine(paths.Game, "$SystemUpdate")));
        Assert.True(File.Exists(Path.Combine(paths.Bundle, "achievements.json")));

        using var manifest = JsonDocument.Parse(File.ReadAllText(paths.Manifest));
        var m = manifest.RootElement;
        Assert.Equal("build/bin/demo.exe", m.GetProperty("executable").GetProperty(Catalog.CurrentOs).GetString());
        Assert.Equal($"--game_data_root={paths.Game}", m.GetProperty("arguments")[0].GetString());
        Assert.Equal("v1.0", m.GetProperty("version").GetString());
        Assert.Equal(2, m.GetProperty("achievementsTotal").GetInt32());
        Assert.False(m.TryGetProperty("cover", out _)); // no artwork yet

        // Artwork arriving later is picked up by the manifest.
        Directory.CreateDirectory(Path.Combine(paths.Bundle, "art"));
        File.WriteAllBytes(Path.Combine(paths.Bundle, "art", "cover.jpg"), [1]);
        Assert.True(Installer.WriteManifestIfReady(title));
        using (var again = JsonDocument.Parse(File.ReadAllText(paths.Manifest)))
        {
            Assert.Equal("art/cover.jpg", again.RootElement.GetProperty("cover").GetString());
        }
        Assert.Equal("4D5307DC", m.GetProperty("titleId").GetString());

        // The library finds it without any folder added.
        var game = new LibraryFolders().Load().Single(g => g.Id == id);
        Assert.Equal(Path.Combine(paths.Build, "bin", "demo.exe"), game.ResolveExecutable());
    }

    [Fact]
    public async Task The_manifest_carries_the_catalog_s_release_state_and_follows_its_changes()
    {
        var id = NewId();
        var alpha = Title(id) with { State = "alpha", Glyphs = true };
        var installer = new Installer(new FakeGitHub(BuildZip()));
        await installer.DownloadBuildAsync(alpha, null, new JobProgress(), CancellationToken.None);
        await installer.ActivateDiscAsync(alpha, Iso(), null, new JobProgress(), CancellationToken.None);

        var library = () => new LibraryFolders().Load().Single(g => g.Id == id);
        Assert.Equal("alpha", library().ReleaseState);
        Assert.False(Installer.ManifestIsBehind(alpha));

        // The catalog moves the port to beta: the manifest is behind until it is written again.
        var beta = alpha with { State = "beta" };
        Assert.True(Installer.ManifestIsBehind(beta));
        Assert.True(Installer.WriteManifestIfReady(beta));
        Assert.False(Installer.ManifestIsBehind(beta));
        Assert.Equal("beta", library().ReleaseState);

        // A catalog without a state (an older one) leaves none.
        var none = alpha with { State = null };
        Assert.True(Installer.ManifestIsBehind(none));
        Assert.True(Installer.WriteManifestIfReady(none));
        Assert.Null(library().ReleaseState);

        // Not installed: nothing to follow.
        Assert.False(Installer.ManifestIsBehind(Title(NewId()) with { State = "beta" }));
    }

    [Fact]
    public async Task The_manifest_carries_the_catalog_s_add_on_packs_and_follows_its_changes()
    {
        // A port installed before the catalog listed its packs: its manifest has no "dlc".
        var id = NewId();
        var before = Title(id);
        var installer = new Installer(new FakeGitHub(BuildZip()));
        await installer.DownloadBuildAsync(before, null, new JobProgress(), CancellationToken.None);
        await installer.ActivateDiscAsync(before, Iso(), null, new JobProgress(), CancellationToken.None);
        var library = () => new LibraryFolders().Load().Single(g => g.Id == id);
        Assert.Null(library().Dlc);
        Assert.False(Installer.ManifestIsBehind(before));

        // The catalog now lists them: the manifest is behind until it is written again, then carries them.
        var packs = before with { Dlc = [new DlcSpec(new string('E', 40), "Pack"), new DlcSpec(new string('A', 40), "Needs TU", true)] };
        Assert.True(Installer.ManifestIsBehind(packs));
        Assert.True(Installer.WriteManifestIfReady(packs));
        Assert.False(Installer.ManifestIsBehind(packs));
        Assert.Equal(packs.Dlc, library().Dlc);

        // A changed pack (now usable) is followed too; a catalog without packs removes them.
        var usable = packs with { Dlc = [new DlcSpec(new string('E', 40), "Pack"), new DlcSpec(new string('A', 40), "Needs TU")] };
        Assert.True(Installer.ManifestIsBehind(usable));
        Assert.True(Installer.ManifestIsBehind(before));
        Assert.True(Installer.WriteManifestIfReady(before));
        Assert.Null(library().Dlc);

        // The features the catalog says the release supports follow the same way; none listed: every feature.
        Assert.Null(library().Features);
        var features = before with { Features = ["fpsOverlay", "fsr"] };
        Assert.True(Installer.ManifestIsBehind(features));
        Assert.True(Installer.WriteManifestIfReady(features));
        Assert.False(Installer.ManifestIsBehind(features));
        Assert.Equal(["fpsOverlay", "fsr"], library().Features!);
        Assert.False(library().Supports(GameFeatures.GameLanguage));
        Assert.True(Installer.ManifestIsBehind(features with { Features = ["fpsOverlay", "fsr", "gameLanguage"] }));
        Assert.True(Installer.ManifestIsBehind(before));
    }

    [Fact]
    public async Task An_installed_game_follows_the_catalog_s_options_and_arguments()
    {
        // Installed when the catalog mapped only fpsLimit: the launch gets no scale argument.
        var id = NewId();
        var before = Title(id);
        var installer = new Installer(new FakeGitHub(BuildZip()));
        await installer.DownloadBuildAsync(before, null, new JobProgress(), CancellationToken.None);
        await installer.ActivateDiscAsync(before, Iso(), null, new JobProgress(), CancellationToken.None);
        var library = () => new LibraryFolders().Load().Single(g => g.Id == id);
        var effective = new Dictionary<string, string> { ["fpsLimit"] = "60", ["scale"] = "2" };
        Assert.Equal(["--fps=60"], library().ArgumentsFor(effective));
        Assert.False(Installer.ManifestIsBehind(before));

        // The catalog now maps scale too: the manifest is behind until written again, then the launch gets it.
        var mapped = before with { Options = [new ManifestOption("fpsLimit", "--fps={value}"), new ManifestOption("scale", "--any360_gpu_scale={value}")] };
        Assert.True(Installer.ManifestIsBehind(mapped));
        Assert.True(Installer.WriteManifestIfReady(mapped));
        Assert.False(Installer.ManifestIsBehind(mapped));
        Assert.Equal(["--fps=60", "--any360_gpu_scale=2"], library().ArgumentsFor(effective));

        // A changed argument of an option, no options at all, and changed fixed arguments are followed the same way.
        Assert.True(Installer.ManifestIsBehind(mapped with { Options = [new ManifestOption("fpsLimit", "--frame_rate={value}")] }));
        Assert.True(Installer.ManifestIsBehind(mapped with { Options = null }));
        var arguments = mapped with { Arguments = [.. mapped.Arguments!, "--any360_gpu_vblank_hz=1000"] };
        Assert.True(Installer.ManifestIsBehind(arguments));
        Assert.True(Installer.WriteManifestIfReady(arguments));
        Assert.False(Installer.ManifestIsBehind(arguments));
        Assert.Contains("--any360_gpu_vblank_hz=1000", library().Arguments!);
    }

    [Fact]
    public async Task An_option_adds_the_arguments_of_its_value()
    {
        var id = NewId();
        var unlimited = Title(id) with { Options =
        [
            new ManifestOption("fpsLimit", "--fps={value}", new() { ["0"] = ["--any360_gpu_vblank_hz=1000", "--vsync=false"] }),
            new ManifestOption("vsync", "", new() { ["false"] = ["--vsync=false"] }),
        ] };
        var installer = new Installer(new FakeGitHub(BuildZip()));
        await installer.DownloadBuildAsync(unlimited, null, new JobProgress(), CancellationToken.None);
        await installer.ActivateDiscAsync(unlimited, Iso(), null, new JobProgress(), CancellationToken.None);
        var game = new LibraryFolders().Load().Single(g => g.Id == id);
        Assert.Equal(unlimited.Options, game.Options!);
        Assert.False(Installer.ManifestIsBehind(unlimited));

        Assert.Equal(["--fps=0", "--any360_gpu_vblank_hz=1000", "--vsync=false"], game.ArgumentsFor(new Dictionary<string, string> { ["fpsLimit"] = "0" }));
        Assert.Equal(["--fps=60"], game.ArgumentsFor(new Dictionary<string, string> { ["fpsLimit"] = "60", ["vsync"] = "true" }));
        Assert.Equal(["--vsync=false"], game.ArgumentsFor(new Dictionary<string, string> { ["vsync"] = "false" }));

        // A changed per-value argument makes the manifest behind.
        Assert.True(Installer.ManifestIsBehind(unlimited with { Options =
        [
            new ManifestOption("fpsLimit", "--fps={value}", new() { ["0"] = ["--any360_gpu_vblank_hz=500", "--vsync=false"] }),
            unlimited.Options![1],
        ] }));
    }

    [Fact]
    public void A_manifest_option_without_values_still_reads()
    {
        var old = NetVueJson.Deserialize<ManifestOption>("""{"key":"fpsLimit","argument":"--fps={value}"}""")!;
        Assert.Equal(new ManifestOption("fpsLimit", "--fps={value}"), old);
        Assert.Equal(["--fps=0"], old.ArgumentsFor("0"));
        var withValues = NetVueJson.Deserialize<ManifestOption>("""{"key":"fpsLimit","argument":"--fps={value}","values":{"0":["--a","--b"]}}""")!;
        Assert.Equal(["--fps=0", "--a", "--b"], withValues.ArgumentsFor("0"));
        Assert.Equal(withValues, NetVueJson.Deserialize<ManifestOption>(Encoding.UTF8.GetString(NetVueJson.SerializeToUtf8Bytes(withValues))));
        Assert.NotEqual(old, withValues);
    }

    [Fact]
    public void The_catalog_s_options_are_checked()
    {
        var bad = Title(NewId()) with { Options =
        [
            new ManifestOption("fpsLimit", "--fps={value}"),
            new ManifestOption("fpsLimit", "--again={value}"),
            new ManifestOption("", "--x"),
            new ManifestOption("vsync", ""),
            new ManifestOption("scale", "", new() { ["2"] = [] }),
        ] };
        var errors = Catalog.Validate(new CatalogFile(1, [bad]));
        Assert.Contains(errors, e => e.Contains("option fpsLimit listed twice"));
        Assert.Contains(errors, e => e.Contains("an option has no key"));
        Assert.Contains(errors, e => e.Contains("option vsync needs an argument or values"));
        Assert.Contains(errors, e => e.Contains("option scale value '2' needs arguments"));
        Assert.Empty(Catalog.Validate(new CatalogFile(1, [Title(NewId()) with { Options = [new ManifestOption("vsync", "", new() { ["false"] = ["--vsync=false"] })] }])));
    }

    [Fact]
    public async Task A_port_installs_in_the_folder_chosen_and_moves_where_the_game_is_activated()
    {
        File.Delete(Path.Combine(LauncherPaths.DataRoot, "install-folders.json"));
        var first = GameFolders.Add(TestEnvironment.NewFolder("lib1")).Folder!;
        var second = GameFolders.Add(TestEnvironment.NewFolder("lib2")).Folder!;
        try
        {
            var id = NewId();
            var title = Title(id);
            // The store's cached artwork follows the game.
            Directory.CreateDirectory(Path.Combine(LauncherPaths.TitlesRoot, id, "art"));
            File.WriteAllBytes(Path.Combine(LauncherPaths.TitlesRoot, id, "art", "cover.jpg"), [7]);

            await new Installer(new FakeGitHub(BuildZip())).DownloadBuildAsync(title, first, new JobProgress(), CancellationToken.None);
            Assert.Equal(Path.Combine(first, id), InstallPaths.For(id).Bundle);
            Assert.True(File.Exists(Path.Combine(first, id, "art", "cover.jpg")));

            await new Installer().ActivateDiscAsync(title, Iso(), second, new JobProgress(), CancellationToken.None);
            var paths = InstallPaths.For(id);
            Assert.Equal(Path.Combine(second, id), paths.Bundle);
            Assert.False(Directory.Exists(Path.Combine(first, id)));
            Assert.Equal("installed", Installer.State(title));
            using var manifest = JsonDocument.Parse(File.ReadAllText(paths.Manifest));
            Assert.Equal($"--game_data_root={paths.Game}", manifest.RootElement.GetProperty("arguments")[0].GetString());
            Assert.Equal("art/cover.jpg", manifest.RootElement.GetProperty("cover").GetString());

            // The library finds it there.
            Assert.Equal(paths.Bundle, new LibraryFolders().Load().Single(g => g.Id == id).Folder);
        }
        finally
        {
            File.Delete(Path.Combine(LauncherPaths.DataRoot, "install-folders.json"));
        }
    }

    [Fact]
    public async Task The_wrong_version_of_the_game_is_refused_and_nothing_is_copied()
    {
        var id = NewId();
        var title = Title(id);
        var other = StoreSpaTests.Xex(StoreSpaTests.DemoSpa(), titleId: 0x11111111);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Installer().ActivateDiscAsync(title, Iso(xex: other), null, new JobProgress(), CancellationToken.None));
        Assert.Contains("pas la version", error.Message);
        Assert.False(Directory.Exists(InstallPaths.For(id).Game));
    }

    [Fact]
    public async Task An_extracted_disc_folder_works_too()
    {
        var id = NewId();
        var folder = TestEnvironment.NewFolder("disc");
        File.WriteAllBytes(Path.Combine(folder, "default.xex"), Xex);
        Directory.CreateDirectory(Path.Combine(folder, "data"));
        File.WriteAllBytes(Path.Combine(folder, "data", "a.pak"), [1]);

        await new Installer().ActivateDiscAsync(Title(id), folder, null, new JobProgress(), CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(InstallPaths.For(id).Game, "data", "a.pak")));
        Assert.Equal("needs-build", Installer.State(Title(id)));
    }

    [Fact]
    public async Task A_cancelled_copy_keeps_the_previous_game_files()
    {
        var id = NewId();
        var title = Title(id);
        await new Installer().ActivateDiscAsync(title, Iso(), null, new JobProgress(), CancellationToken.None);
        var before = Directory.GetFiles(InstallPaths.For(id).Game, "*", SearchOption.AllDirectories).Length;

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new Installer().ActivateDiscAsync(title, Iso(), null, new JobProgress(), cancel.Token));
        Assert.Equal(before, Directory.GetFiles(InstallPaths.For(id).Game, "*", SearchOption.AllDirectories).Length);
        Assert.False(Directory.Exists(InstallPaths.For(id).Game + ".new"));
    }

    [Fact]
    public async Task Release_problems_say_what_is_missing()
    {
        var title = Title(NewId());
        var none = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Installer(new FakeGitHub(BuildZip(), latest: HttpStatusCode.NotFound)).DownloadBuildAsync(title, null, new JobProgress(), CancellationToken.None));
        Assert.Contains("aucune version", none.Message);

        var wrongAsset = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Installer(new FakeGitHub(BuildZip(), "Other.zip")).DownloadBuildAsync(title, null, new JobProgress(), CancellationToken.None));
        Assert.Contains("Demo-*-x64.zip", wrongAsset.Message);

        var noExe = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new Installer(new FakeGitHub(BuildZip(withExe: false))).DownloadBuildAsync(title, null, new JobProgress(), CancellationToken.None));
        Assert.Contains("bin/demo.exe", noExe.Message);
    }

    [Fact]
    public async Task Jobs_run_in_the_background_one_per_title()
    {
        var jobs = new JobRegistry();
        var gate = new TaskCompletionSource();
        Assert.Null(jobs.Start("a", "install", async (p, c) => { p.Restart("x", 10); p.Add(4); await gate.Task; return "ok"; }));
        Assert.NotNull(jobs.Start("a", "install", (p, c) => Task.FromResult("again")));
        await Task.Delay(50);
        Assert.Equal(("running", 4L, 10L), (jobs.Get("a")!.Status, jobs.Get("a")!.Done, jobs.Get("a")!.Total));
        gate.SetResult();
        await jobs.WaitAsync("a");
        Assert.Equal(("done", "ok"), (jobs.Get("a")!.Status, jobs.Get("a")!.Message));

        Assert.Null(jobs.Start("b", "activate", (p, c) => throw new InvalidOperationException("boom")));
        await jobs.WaitAsync("b");
        Assert.Equal(("error", "boom"), (jobs.Get("b")!.Status, jobs.Get("b")!.Message));

        Assert.Null(jobs.Start("c", "activate", async (p, c) => { await Task.Delay(5000, c); return "never"; }));
        Assert.True(jobs.Cancel("c"));
        await jobs.WaitAsync("c");
        Assert.Equal("cancelled", jobs.Get("c")!.Status);
    }

    [Fact]
    public async Task Catalog_artwork_goes_into_the_bundle_without_replacing_anyone_else_s()
    {
        var source = TestEnvironment.NewFolder("catalog");
        Directory.CreateDirectory(Path.Combine(source, "art", "x"));
        File.WriteAllBytes(Path.Combine(source, "art", "x", "cover.jpg"), [1]);
        File.WriteAllBytes(Path.Combine(source, "art", "x", "hero.png"), [2]);
        File.WriteAllText(Path.Combine(source, "catalog.json"), "{}");
        Environment.SetEnvironmentVariable("ANY360_CATALOG", Path.Combine(source, "catalog.json"));
        try
        {
            var id = NewId();
            var title = Title(id) with { Cover = "art/x/cover.jpg", Hero = "art/x/hero.png" };
            var client = new CatalogClient();
            var art = Path.Combine(InstallPaths.For(id).Bundle, "art");

            Assert.Equal(2, await StoreArt.SyncAsync(title, client));
            Assert.Equal([1], File.ReadAllBytes(Path.Combine(art, "cover.jpg")));
            Assert.Equal([2], File.ReadAllBytes(Path.Combine(art, "hero.png")));
            Assert.StartsWith($"/api/launcher/bundle-art?id={id}&kind=hero&v=", StoreArt.Url(id, "hero"));
            Assert.Equal(Path.Combine(art, "cover.jpg"), LauncherCore.BundleArt(id, "cover"));
            Assert.Equal(0, await StoreArt.SyncAsync(title, client)); // unchanged

            // The catalog changes its cover: replaced. The player's own banner: kept.
            File.WriteAllBytes(Path.Combine(source, "art", "x", "cover2.jpg"), [3]);
            File.WriteAllBytes(Path.Combine(art, "hero.png"), [9]);
            File.WriteAllText(Path.Combine(art, "catalog-art.json"), """[ { "file": "cover.jpg", "source": "old" } ]""");
            Assert.Equal(1, await StoreArt.SyncAsync(title with { Cover = "art/x/cover2.jpg" }, client));
            Assert.Equal([3], File.ReadAllBytes(Path.Combine(art, "cover.jpg")));
            Assert.Equal([9], File.ReadAllBytes(Path.Combine(art, "hero.png")));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_CATALOG", null);
        }
    }

    [Theory]
    [InlineData("../x", "cover")]
    [InlineData("a/b", "cover")]
    [InlineData("demo", "icon")]
    [InlineData("", "hero")]
    public void Bundle_art_serves_only_cover_and_hero_of_a_plain_id(string id, string kind) =>
        Assert.Null(LauncherCore.BundleArt(id, kind));

    [Theory]
    [InlineData("art/x/cover.jpg", true)]
    [InlineData("https://cdn.example/c.webp", true)]
    [InlineData("art/../secret.jpg", false)]
    [InlineData("http://x/c.jpg", false)]
    [InlineData("art/x/cover.gif", false)]
    public void Catalog_artwork_paths(string value, bool valid) =>
        Assert.Equal(valid, Catalog.Validate(new CatalogFile(1, [CatalogTests.Title() with { Cover = value }])).Count == 0);

    [Fact]
    public void A_github_token_is_sent_when_set()
    {
        Environment.SetEnvironmentVariable("ANY360_GITHUB_TOKEN", "t0k");
        try
        {
            using var http = new HttpClient();
            GitHubAuth.Apply(http);
            Assert.Equal("Bearer t0k", http.DefaultRequestHeaders.Authorization!.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANY360_GITHUB_TOKEN", null);
        }

        using var anonymous = new HttpClient();
        GitHubAuth.Apply(anonymous);
        Assert.Null(Environment.GetEnvironmentVariable("GITHUB_TOKEN") is null ? anonymous.DefaultRequestHeaders.Authorization : null);
    }

    [Fact]
    public void The_windows_file_filter_is_well_formed() =>
        Assert.Equal("Image (*.iso)\0*.iso\0Tous les fichiers (*.*)\0*.*\0\0", FilePicker.WindowsFilter("Image", "*.iso"));
}
