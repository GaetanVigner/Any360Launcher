using System.Buffers.Binary;
using System.Text;
using Any360Launcher.Core;
using Content;
using Microsoft.Extensions.DependencyInjection;
using Saves;
using Store;

namespace Any360Launcher.Tests;

/// <summary>
/// Add-on content: the STFS reader (header, hash tree, file table, block chains, unsafe names), the Content module's
/// install / list / remove where the runtime's content manager finds packs, the catalog's "dlc" and its way into the
/// manifest, and the saves that never carry or remove the packs.
/// </summary>
public sealed class ContentTests
{
    private const uint Crackdown = 0x4D5307DC;
    private static readonly Texts T = Texts.For<ContentStore>();

    private sealed class Games(params GameManifest[] games) : IGameSource
    {
        public IEnumerable<GameManifest> Load() => games;
    }

    private static string Package(StfsBuilder builder, string? folder = null)
    {
        var path = Path.Combine(folder ?? TestEnvironment.NewFolder("pkg"), "package");
        builder.WriteTo(path);
        return path;
    }

    private static StfsBuilder Pack(string name = "Four-Play Pack") =>
        new StfsBuilder { DisplayName = name, LicenseMask = 0x0B }
            .Add("Streaming/FullCity_DLCAgents.resblock", new byte[9000])
            .Add("Digest.txt", "pack");

    /// <summary>A game whose user data is folder/user_data, served by a fresh store.</summary>
    private static (ContentStore Store, GameManifest Game, string UserData) Setup(List<DlcSpec>? dlc = null, string? titleId = "4D5307DC", Func<string, long>? space = null, List<string>? features = null)
    {
        var folder = TestEnvironment.NewFolder("content");
        var game = TestEnvironment.Manifest("crackdown", "Crackdown", folder: folder) with { UserData = "user_data", TitleId = titleId, Dlc = dlc, Features = features };
        File.Delete(LauncherPaths.OptionsFile);
        var services = new ServiceCollection();
        var options = new OptionsStore();
        services.AddSingleton(options);
        services.AddSingleton<IGameSource>(new Games(game));
        services.AddSingleton(new LauncherCore.GameRunnerHolder(options));
        var provider = services.BuildServiceProvider();
        var store = new ContentStore { AvailableSpace = space };
        store.Use(provider);
        return (store, game, Path.Combine(folder, "user_data"));
    }

    private static async Task<JobView> InstallAsync(ContentStore store, string path, bool expectStart = true)
    {
        var result = store.Install("crackdown", path);
        Assert.Equal(expectStart, result.Ok);
        await store.Jobs.WaitAsync("crackdown");
        return store.Jobs.Get("crackdown")!;
    }

    private static string Shared(string userData) => Path.Combine(userData, "0000000000000000", "4D5307DC");

    // ---- STFS --------------------------------------------------------------------------------------------------

    [Fact]
    public void The_header_gives_title_type_content_id_name_and_licence()
    {
        var builder = Pack();
        var path = Path.Combine(TestEnvironment.NewFolder("pkg"), "p");
        var id = builder.WriteTo(path);
        using var package = StfsPackage.Open(path);
        Assert.Equal(Crackdown, package.TitleId);
        Assert.Equal(StfsPackage.MarketplaceContentType, package.ContentType);
        Assert.Equal(id, package.ContentId);
        Assert.Equal("Four-Play Pack", package.DisplayName);
        Assert.Equal(0x0Bu, package.LicenseMask);
    }

    [Fact]
    public void Files_extract_with_every_block_checked_consecutive_or_chained()
    {
        var data = new byte[3 * 4096 + 17];
        new Random(1).NextBytes(data);
        var folder = TestEnvironment.NewFolder("pkg");
        var path = Package(new StfsBuilder().Add("a/b/data.bin", data).Add("chained.bin", data, fragmented: true).Add("empty.txt", ""), folder);
        using var package = StfsPackage.Open(path);
        package.LoadFiles();
        Assert.Equal(["a/b/data.bin", "chained.bin", "empty.txt"], package.Files.Select(f => f.Path).Order().ToArray());
        Assert.Equal(2L * data.Length, package.TotalBytes);
        var output = Path.Combine(folder, "out");
        long progress = 0;
        package.ExtractTo(output, bytes => progress += bytes, CancellationToken.None);
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(output, "a", "b", "data.bin")));
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(output, "chained.bin")));
        Assert.Empty(File.ReadAllBytes(Path.Combine(output, "empty.txt")));
        Assert.Equal(2L * data.Length, progress);
    }

    [Fact]
    public void Packages_over_one_and_two_hash_levels_are_read()
    {
        // 0x200 blocks: three level-0 tables under a level-1 table.
        var data = new byte[0x200 * 4096];
        new Random(2).NextBytes(data);
        var folder = TestEnvironment.NewFolder("pkg");
        var path = Package(new StfsBuilder().Add("big.bin", data).Add("tail.bin", "end", fragmented: true), folder);
        using (var package = StfsPackage.Open(path))
        {
            package.LoadFiles();
            package.ExtractTo(Path.Combine(folder, "out"), null, CancellationToken.None);
            Assert.Equal(data, File.ReadAllBytes(Path.Combine(folder, "out", "big.bin")));
            Assert.Equal("end", File.ReadAllText(Path.Combine(folder, "out", "tail.bin")));
        }

        // More than 0x70E4 blocks (~115 MB): a level-2 table on top. Zeros, written sparsely.
        var huge = Package(new StfsBuilder().AddZeros("huge.bin", (0x70E4L + 0x100) * 4096).Add("last.txt", "last"), folder);
        using (var package = StfsPackage.Open(huge))
        {
            package.LoadFiles();
            Assert.Equal((0x70E4L + 0x100) * 4096 + 4, package.TotalBytes);
            package.ExtractTo(Path.Combine(folder, "huge"), null, CancellationToken.None);
            Assert.Equal("last", File.ReadAllText(Path.Combine(folder, "huge", "last.txt")));
            Assert.Equal((0x70E4L + 0x100) * 4096, new FileInfo(Path.Combine(folder, "huge", "huge.bin")).Length);
        }
    }

    [Fact]
    public void Damaged_packages_are_refused()
    {
        var folder = TestEnvironment.NewFolder("pkg");
        var path = Package(Pack(), folder);
        var bytes = File.ReadAllBytes(path);

        // A data block changed: the extraction stops at it.
        var block = (byte[])bytes.Clone();
        block[StfsBuilder.BlockOffset(2) + 5] ^= 1;
        File.WriteAllBytes(path, block);
        using (var package = StfsPackage.Open(path))
        {
            package.LoadFiles();
            var e = Assert.Throws<StfsException>(() => package.ExtractTo(Path.Combine(folder, "o1"), null, CancellationToken.None));
            Assert.Equal(StfsError.Corrupt, e.Error);
        }

        // The header changed: its hash (the content ID) no longer matches.
        var header = (byte[])bytes.Clone();
        header[0x412] ^= 1;
        File.WriteAllBytes(path, header);
        Assert.Equal(StfsError.Corrupt, Assert.Throws<StfsException>(() => StfsPackage.Open(path)).Error);

        // A hash table changed: the top hash no longer matches.
        var table = (byte[])bytes.Clone();
        table[0xA000 + 3] ^= 1;
        File.WriteAllBytes(path, table);
        using (var package = StfsPackage.Open(path))
        {
            Assert.Equal(StfsError.Corrupt, Assert.Throws<StfsException>(package.LoadFiles).Error);
        }

        // Truncated, and not a package at all.
        File.WriteAllBytes(path, bytes[..(bytes.Length - 4096)]);
        using (var package = StfsPackage.Open(path))
        {
            Assert.Equal(StfsError.Corrupt, Assert.Throws<StfsException>(package.LoadFiles).Error);
        }

        File.WriteAllText(path, "not a package");
        Assert.Equal(StfsError.NotPackage, Assert.Throws<StfsException>(() => StfsPackage.Open(path)).Error);
        Assert.Null(StfsPackage.TryOpen(path));
    }

    [Theory]
    [InlineData("..")]
    [InlineData("a:b")]
    [InlineData("CON")]
    [InlineData("lpt1.txt")]
    [InlineData("trail.")]
    public void Unsafe_entry_names_are_refused_before_anything_is_written(string name)
    {
        var folder = TestEnvironment.NewFolder("pkg");
        var path = Package(new StfsBuilder { RawFirstName = name }.Add("x", "data"), folder);
        using var package = StfsPackage.Open(path);
        Assert.Equal(StfsError.UnsafePath, Assert.Throws<StfsException>(package.LoadFiles).Error);
        Assert.False(Directory.Exists(Path.Combine(folder, "out")));
    }

    // ---- install, list, remove ---------------------------------------------------------------------------------

    [Fact]
    public async Task A_pack_installs_where_the_content_manager_finds_it_with_its_header_and_licence()
    {
        var (store, _, userData) = Setup([new DlcSpec(new string('A', 40), "Free-For-All Pack", true)]);
        var builder = Pack();
        var path = Package(builder);
        var id = StfsPackage.Open(path).ContentId;

        var job = await InstallAsync(store, path);
        Assert.Equal("done", job.Status);
        var shared = Shared(userData);
        Assert.Equal(new byte[9000], File.ReadAllBytes(Path.Combine(shared, "00000002", id, "Streaming", "FullCity_DLCAgents.resblock")));
        Assert.Equal("pack", File.ReadAllText(Path.Combine(shared, "00000002", id, "Digest.txt")));

        // The header: device 1, type 2, display name, file name, title ID, then the licence mask (little-endian).
        var header = File.ReadAllBytes(Path.Combine(shared, "Headers", "00000002", id + ".header"));
        Assert.Equal(0x148 + 4, header.Length);
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32BigEndian(header));
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4)));
        Assert.StartsWith("Four-Play Pack\0", Encoding.BigEndianUnicode.GetString(header, 8, 256));
        Assert.Equal(id, Encoding.ASCII.GetString(header, 0x108, 40));
        Assert.Equal(Crackdown, BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(0x140)));
        Assert.Equal(0x0Bu, BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x148)));

        // Nothing else was left behind (no work folder), and the list shows it beside the known pack not installed.
        Assert.Equal(["00000002", "Headers"], Directory.GetDirectories(shared).Select(d => Path.GetFileName(d)!).Order().ToArray());
        var list = store.List("crackdown");
        Assert.True(list.Supported);
        Assert.Equal(2, list.Packs.Count);
        Assert.Equal(new PackView(id, "Four-Play Pack", true, 9004, false, false), list.Packs[0]);
        Assert.Equal(new PackView(new string('A', 40), "Free-For-All Pack", false, 0, true, true), list.Packs[1]);
    }

    [Fact]
    public async Task A_reinstall_replaces_the_pack_and_a_removal_takes_only_it()
    {
        var (store, game, userData) = Setup();
        var one = Package(Pack("One"));
        var two = Package(new StfsBuilder { DisplayName = "Two" }.Add("two.txt", "2"));
        Assert.Equal("done", (await InstallAsync(store, one)).Status);
        Assert.Equal("done", (await InstallAsync(store, two)).Status);
        Assert.Equal("done", (await InstallAsync(store, one)).Status);
        var shared = Shared(userData);

        // A saved game of the profile and the title's own files beside the shared folder are never touched.
        var save = Path.Combine(userData, "B13EBABEBABEBABE", "4D5307DC", "00000001", "save", "data");
        Directory.CreateDirectory(Path.GetDirectoryName(save)!);
        File.WriteAllText(save, "progress");

        var oneId = StfsPackage.Open(one).ContentId;
        var twoId = StfsPackage.Open(two).ContentId;
        Assert.Equal(["One", "Two"], store.List("crackdown").Packs.Select(p => p.Name).ToArray());
        var view = new Dictionary<string, object?>();
        store.Describe(game, view);
        Assert.Equal(2, view["dlc"]);

        Assert.True(store.Remove("crackdown", oneId.ToLowerInvariant()).Ok);
        Assert.False(Directory.Exists(Path.Combine(shared, "00000002", oneId)));
        Assert.False(File.Exists(Path.Combine(shared, "Headers", "00000002", oneId + ".header")));
        Assert.True(Directory.Exists(Path.Combine(shared, "00000002", twoId)));
        Assert.Equal("progress", File.ReadAllText(save));
        Assert.Equal(["Two"], store.List("crackdown").Packs.Select(p => p.Name).ToArray());

        // Only an installed pack can be removed: not one that is gone, not a folder without its header.
        Assert.Equal(T["notInstalled"], store.Remove("crackdown", oneId).Error);
        var stray = Path.Combine(shared, "00000002", new string('C', 40));
        Directory.CreateDirectory(stray);
        Assert.Equal(T["notInstalled"], store.Remove("crackdown", new string('C', 40)).Error);
        Assert.True(Directory.Exists(stray));
        Assert.Equal(T["notInstalled"], store.Remove("crackdown", "..").Error);
    }

    [Fact]
    public async Task Packages_for_another_game_type_or_unusable_pack_are_refused_before_any_copy()
    {
        var known = Pack("Free-For-All Pack");
        var knownPath = Package(known);
        var knownId = StfsPackage.Open(knownPath).ContentId;
        var (store, _, userData) = Setup([new DlcSpec(knownId, "Free-For-All Pack", RequiresTitleUpdate: true)]);

        Assert.Equal(T.Format("requiresTitleUpdate", ("name", "Free-For-All Pack")), store.Install("crackdown", knownPath).Error);
        var other = Package(new StfsBuilder { TitleId = 0x45410809 }.Add("x", "x"));
        Assert.Equal(T.Format("wrongTitle", ("title", "Crackdown"), ("titleId", "45410809")), store.Install("crackdown", other).Error);
        var update = Package(new StfsBuilder { ContentType = StfsPackage.TitleUpdateContentType }.Add("default.xexp", "x"));
        Assert.Equal(T["titleUpdate"], store.Install("crackdown", update).Error);
        var save = Package(new StfsBuilder { ContentType = 0x00000001 }.Add("x", "x"));
        Assert.Equal(T["notDlc"], store.Install("crackdown", save).Error);
        var text = Path.Combine(TestEnvironment.NewFolder("pkg"), "readme.txt");
        File.WriteAllText(text, "hello");
        Assert.Equal(T["notPackage"], store.Install("crackdown", text).Error);
        Assert.Equal(T["noFile"], store.Install("crackdown", text + ".missing").Error);
        Assert.Equal(T["unknownGame"], store.Install("nope", knownPath).Error);
        Assert.False(Directory.Exists(Path.Combine(userData, "0000000000000000")));

        // Without a title ID there is nothing to install against.
        var (noId, _, _) = Setup([new DlcSpec(knownId, "Free-For-All Pack", true)], titleId: null);
        var list = noId.List("crackdown");
        Assert.False(list.Supported);
        Assert.Equal(T["noTitleId"], list.Reason);
        Assert.Equal(["Free-For-All Pack"], list.Packs.Select(p => p.Name).ToArray()); // the known packs, to say why
        Assert.Equal(T["noTitleId"], noId.Install("crackdown", knownPath).Error);

        // A build the catalog does not list "content" for does not read packs yet: nothing is installed for it.
        var (older, _, olderData) = Setup([new DlcSpec(knownId, "Free-For-All Pack", true)], features: ["fsr"]);
        Assert.False(older.List("crackdown").Supported);
        Assert.Equal(T["notSupported"], older.List("crackdown").Reason);
        Assert.Equal(T["notSupported"], older.Install("crackdown", knownPath).Error);
        Assert.False(Directory.Exists(Path.Combine(olderData, "0000000000000000")));
        var (newer, _, _) = Setup(features: ["fsr", "content"]);
        Assert.True(newer.List("crackdown").Supported);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_damaged_or_too_big_install_leaves_the_installed_copy_as_it_was()
    {
        var (store, _, userData) = Setup();
        var path = Package(Pack());
        Assert.Equal("done", (await InstallAsync(store, path)).Status);
        var id = StfsPackage.Open(path).ContentId;
        var marker = Path.Combine(Shared(userData), "00000002", id, "Digest.txt");

        // The same package with a damaged data block: the job fails, the installed pack stays.
        var bytes = File.ReadAllBytes(path);
        bytes[StfsBuilder.BlockOffset(2) + 1] ^= 1;
        var damaged = Path.Combine(TestEnvironment.NewFolder("pkg"), "damaged");
        File.WriteAllBytes(damaged, bytes);
        var job = await InstallAsync(store, damaged);
        Assert.Equal("error", job.Status);
        Assert.Equal(T["damagedPackage"], job.Message);
        Assert.Equal("pack", File.ReadAllText(marker));
        Assert.Equal(["00000002", "Headers"], Directory.GetDirectories(Shared(userData)).Select(d => Path.GetFileName(d)!).Order().ToArray());

        // Not enough room: refused before the copy.
        var (small, _, smallData) = Setup(space: _ => 1000);
        job = await InstallAsync(small, path);
        Assert.Equal("error", job.Status);
        Assert.StartsWith(T["noSpace"].Split('{')[0], job.Message);
        Assert.False(Directory.Exists(Path.Combine(Shared(smallData), "00000002", id)));
    }

    // ---- saves, catalog, manifest ------------------------------------------------------------------------------

    [Fact]
    public void Saves_never_archive_or_restore_over_installed_packs_or_screenshots()
    {
        var userData = TestEnvironment.NewFolder("ud");
        var shared = Path.Combine(userData, "0000000000000000", "4D5307DC");
        var pack = Path.Combine(shared, "00000002", new string('E', 40), "pack.bin");
        var header = Path.Combine(shared, "Headers", "00000002", new string('E', 40) + ".header");
        var work = Path.Combine(shared, ".install-" + new string('F', 40), "partial.bin");
        var shot = Path.Combine(userData, "screenshots", "any360_1.png");
        var save = Path.Combine(userData, "B13EBABEBABEBABE", "4D5307DC", "00000001", "s", "data");
        // A saved game of a zero-XUID profile (content made with no signed-in user) stays a save.
        var zeroSave = Path.Combine(shared, "00000001", "z", "data");
        foreach (var file in new[] { pack, header, work, shot, save, zeroSave })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "v1");
        }

        Assert.Equal(["0000000000000000/4D5307DC/00000001/z/data", "B13EBABEBABEBABE/4D5307DC/00000001/s/data"],
            SaveArchive.Files(userData).Select(f => f.Relative).ToArray());
        var archive = SaveArchive.Pack(userData);
        var hash = SaveArchive.Hash(userData);
        File.WriteAllText(pack, "v2");
        Assert.Equal(hash, SaveArchive.Hash(userData));

        // A restore puts the saves back, removes a save made since, and leaves packs and screenshots as they are.
        File.WriteAllText(save, "v2");
        File.WriteAllText(zeroSave, "v2");
        var later = Path.Combine(userData, "B13EBABEBABEBABE", "4D5307DC", "00000001", "later", "data");
        Directory.CreateDirectory(Path.GetDirectoryName(later)!);
        File.WriteAllText(later, "new");
        SaveArchive.Unpack(archive, userData);
        Assert.Equal("v1", File.ReadAllText(save));
        Assert.Equal("v1", File.ReadAllText(zeroSave));
        Assert.False(Directory.Exists(Path.GetDirectoryName(later)));
        Assert.Equal("v2", File.ReadAllText(pack));
        Assert.Equal("v1", File.ReadAllText(header));
        Assert.Equal("v1", File.ReadAllText(work));
        Assert.Equal("v1", File.ReadAllText(shot));
    }

    [Fact]
    public void The_catalog_validates_dlc_and_the_manifest_carries_it()
    {
        var disc = new DiscSpec(new string('A', 64), 1, null);
        CatalogTitle Title(List<DlcSpec>? dlc) => new("crackdown", "Crackdown", "4D5307DC", "o/r", null, disc,
            [new CatalogAsset("windows", "a.zip")], [new CatalogExecutable("windows", "a.exe")], null, null, null, Dlc: dlc);

        Assert.Empty(Catalog.Validate(new CatalogFile(1, [Title([new DlcSpec(new string('E', 40), "Pack")])])));
        var errors = Catalog.Validate(new CatalogFile(1, [Title([
            new DlcSpec("e4dd", "Pack"), new DlcSpec(new string('E', 40), ""), new DlcSpec(new string('E', 40), "Again")])]));
        Assert.Contains(errors, e => e.Contains("40 upper-case hex"));
        Assert.Contains(errors, e => e.Contains("has no name"));
        Assert.Contains(errors, e => e.Contains("listed twice"));

        var manifest = NetVue.Core.NetVueJson.Deserialize<GameManifest>("""
            { "id": "crackdown", "title": "Crackdown", "executable": "a.exe", "achievementsTotal": 0,
              "dlc": [ { "contentId": "E4DDBC100F97B6954B84E82ED807E79B5A4314C0", "name": "Four-Play Pack" },
                       { "contentId": "AA10729E62721B4EAF674486684E31CD9B94AC4F", "name": "Free-For-All Pack", "requiresTitleUpdate": true } ] }
            """)!;
        Assert.Equal([new DlcSpec("E4DDBC100F97B6954B84E82ED807E79B5A4314C0", "Four-Play Pack"),
            new DlcSpec("AA10729E62721B4EAF674486684E31CD9B94AC4F", "Free-For-All Pack", true)], manifest.Dlc);
    }
}
