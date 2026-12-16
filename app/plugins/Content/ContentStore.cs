using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace Content;

/// <summary>One pack on the game's page: installed, or known from the manifest and not installed.</summary>
public sealed record PackView(
    string ContentId,
    string Name,
    bool Installed,
    long Bytes,
    bool Known,
    bool RequiresTitleUpdate);

/// <summary>
/// A game's packs. <paramref name="Supported"/> is false when the game has no user data folder or no title ID (then
/// <paramref name="Reason"/> says which, and nothing can be added); <paramref name="Running"/>: the game is running,
/// packs cannot change until it ends.
/// </summary>
public sealed record ContentList(bool Supported, string? Reason, string? Folder, bool Running, List<PackView> Packs);

/// <summary>
/// Installs, lists and removes a game's Marketplace packages where the runtime's content manager finds them, the
/// layout of the console and of the reference runtime (Any360's XAM follows it):
///
///   &lt;user data&gt;/0000000000000000/&lt;TITLE ID&gt;/00000002/&lt;CONTENT ID&gt;/…                 the package's files
///   &lt;user data&gt;/0000000000000000/&lt;TITLE ID&gt;/Headers/00000002/&lt;CONTENT ID&gt;.header    its content record
///
/// Marketplace content belongs to the console, not a profile: the zero XUID's folder, beside the profiles' folders
/// (saved games) and never inside them. The .header is the XCONTENT_AGGREGATE_DATA the content manager enumerates
/// (device, type, display name, file name, title ID) followed by the package's licence mask (4 bytes, little-endian)
/// when it has one, which the title gets when it opens the package. Saves and the game's files are never touched.
/// </summary>
public sealed partial class ContentStore(Func<string>? userFolder = null) : IGameDetails
{
    public const string SharedXuid = "0000000000000000";
    public const string MarketplaceFolder = "00000002";
    private const int AggregateBytes = 0x148;
    private const int DisplayNameOffset = 8;
    private const int DisplayNameChars = 128;
    private const int FileNameOffset = 0x108;
    private const int FileNameBytes = 42;
    private const int TitleIdOffset = 0x140;
    private const long SpaceMargin = 64L << 20;

    private IServiceProvider? _services;

    /// <summary>Installs in progress and their results, one per game.</summary>
    public JobRegistry Jobs { get; } = new();

    /// <summary>For tests: the free space a volume reports.</summary>
    public Func<string, long>? AvailableSpace { get; init; }

    public void Use(IServiceProvider services) => _services = services;

    [GeneratedRegex("^[0-9A-F]{40}$")]
    private static partial Regex ContentIdPattern();

    [GeneratedRegex("^[0-9A-Fa-f]{8}$")]
    private static partial Regex TitleIdPattern();

    private GameRunner? Runner => LauncherCore.GameRunnerHolder.From(_services);

    private GameManifest? Find(string id) => id.Length > 0 ? Runner?.Find(id) : null;

    private bool IsRunning(GameManifest game) => Runner?.IsRunning(game.Id) ?? false;

    /// <summary>&lt;user data&gt;/0000000000000000/&lt;TITLE ID&gt;, or null when the game has no user data folder or title ID.</summary>
    public string? SharedRoot(GameManifest game) =>
        game.Supports(GameFeatures.Content) && game.TitleId is { } titleId && TitleIdPattern().IsMatch(titleId) && game.ResolveTitleUserData(userFolder) is { } root
            ? Path.Combine(root, SharedXuid, titleId.ToUpperInvariant())
            : null;

    /// <summary>Why the game cannot receive packs: its build does not read them, no valid title ID, else no user data folder.</summary>
    private static string Unsupported(GameManifest game) =>
        ContentText.T[!game.Supports(GameFeatures.Content) ? "notSupported"
            : game.TitleId is { } titleId && TitleIdPattern().IsMatch(titleId) ? "noUserData" : "noTitleId"];

    private static string PackFolder(string shared, string contentId) => Path.Combine(shared, MarketplaceFolder, contentId);

    private static string HeaderFile(string shared, string contentId) =>
        Path.Combine(shared, "Headers", MarketplaceFolder, contentId + ".header");

    // ---- listing ------------------------------------------------------------------------------------------------

    private sealed record Installed(string ContentId, string Name, long Bytes);

    /// <summary>The packs installed for this title: folders named by a content ID whose header names this title.</summary>
    private static List<Installed> InstalledPacks(string shared, uint titleId)
    {
        var folder = Path.Combine(shared, MarketplaceFolder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var packs = new List<Installed>();
        try
        {
            foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories())
            {
                if (!ContentIdPattern().IsMatch(dir.Name) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)
                    || ReadHeader(HeaderFile(shared, dir.Name), titleId, dir.Name) is not { } name)
                {
                    continue;
                }

                packs.Add(new Installed(dir.Name, name.Length > 0 ? name : dir.Name, FolderBytes(dir)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[content] Unreadable {folder}: {e.Message}");
        }

        return [.. packs.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static long FolderBytes(DirectoryInfo dir)
    {
        try
        {
            return dir.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .Sum(f => f.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>The display name a header keeps, or null when it is missing or names another title, type or package.</summary>
    public static string? ReadHeader(string file, uint titleId, string contentId)
    {
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }

            var data = File.ReadAllBytes(file);
            if (data.Length < AggregateBytes
                || BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4)) != StfsPackage.MarketplaceContentType
                || BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(TitleIdOffset)) != titleId
                || Encoding.ASCII.GetString(data, FileNameOffset, FileNameBytes).TrimEnd('\0') != contentId)
            {
                return null;
            }

            var name = Encoding.BigEndianUnicode.GetString(data, DisplayNameOffset, DisplayNameChars * 2);
            var end = name.IndexOf('\0');
            return (end >= 0 ? name[..end] : name).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The content record the content manager reads, then the licence mask when the package has one.</summary>
    public static byte[] BuildHeader(uint titleId, string contentId, string displayName, uint licenseMask)
    {
        var header = new byte[AggregateBytes + (licenseMask != 0 ? 4 : 0)];
        BinaryPrimitives.WriteUInt32BigEndian(header, 1); // the hard drive
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), StfsPackage.MarketplaceContentType);
        var name = displayName.Length > DisplayNameChars - 1 ? displayName[..(DisplayNameChars - 1)] : displayName;
        Encoding.BigEndianUnicode.GetBytes(name).CopyTo(header, DisplayNameOffset);
        Encoding.ASCII.GetBytes(contentId).CopyTo(header, FileNameOffset);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(TitleIdOffset), titleId);
        if (licenseMask != 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(AggregateBytes), licenseMask);
        }

        return header;
    }

    private static uint TitleIdOf(GameManifest game) => Convert.ToUInt32(game.TitleId, 16);

    private static DlcSpec? Known(GameManifest game, string contentId) =>
        game.Dlc?.FirstOrDefault(d => string.Equals(d.ContentId, contentId, StringComparison.OrdinalIgnoreCase));

    public void Describe(GameManifest game, IDictionary<string, object?> view)
    {
        if (SharedRoot(game) is { } shared && InstalledPacks(shared, TitleIdOf(game)).Count is > 0 and var count)
        {
            view["dlc"] = count;
        }
    }

    public ContentList List(string id)
    {
        if (Find(id) is not { } game)
        {
            return new ContentList(false, ContentText.T["unknownGame"], null, false, []);
        }

        if (SharedRoot(game) is not { } shared)
        {
            return new ContentList(false, Unsupported(game), null, false, [.. (game.Dlc ?? [])
                .Select(d => new PackView(d.ContentId.ToUpperInvariant(), d.Name, false, 0, true, d.RequiresTitleUpdate))]);
        }

        var installed = InstalledPacks(shared, TitleIdOf(game));
        var packs = installed.Select(p => Known(game, p.ContentId) is { } known
                ? new PackView(p.ContentId, known.Name, true, p.Bytes, true, known.RequiresTitleUpdate)
                : new PackView(p.ContentId, p.Name, true, p.Bytes, false, false))
            .ToList();
        packs.AddRange((game.Dlc ?? [])
            .Where(d => installed.All(p => !string.Equals(p.ContentId, d.ContentId, StringComparison.OrdinalIgnoreCase)))
            .Select(d => new PackView(d.ContentId.ToUpperInvariant(), d.Name, false, 0, true, d.RequiresTitleUpdate)));
        return new ContentList(true, null, Path.Combine(shared, MarketplaceFolder), IsRunning(game), packs);
    }

    // ---- install ------------------------------------------------------------------------------------------------

    private static string Message(StfsException e) => ContentText.T[e.Error switch
    {
        StfsError.NotPackage => "notPackage",
        StfsError.Unsupported => "unsupportedPackage",
        _ => "damagedPackage",
    }];

    /// <summary>
    /// Checks the package's header (this game, Marketplace content, a pack this port can use), then installs it in
    /// the background: its hash tree and every block are checked as it is copied. Null when the install started,
    /// else why not.
    /// </summary>
    public ContentResult Install(string id, string path)
    {
        if (Find(id) is not { } game)
        {
            return new ContentResult(false, ContentText.T["unknownGame"]);
        }

        if (SharedRoot(game) is not { } shared)
        {
            return new ContentResult(false, Unsupported(game));
        }

        if (IsRunning(game))
        {
            return new ContentResult(false, ContentText.T["running"]);
        }

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return new ContentResult(false, ContentText.T["noFile"]);
        }

        StfsPackage package;
        try
        {
            package = StfsPackage.Open(path);
        }
        catch (StfsException e)
        {
            Console.Error.WriteLine($"[content] {path}: {e.Message}");
            return new ContentResult(false, Message(e));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ContentResult(false, ContentText.T.Format("unreadable", ("error", e.Message)));
        }

        var titleId = TitleIdOf(game);
        string? refused = null;
        if (package.TitleId != titleId)
        {
            refused = ContentText.T.Format("wrongTitle", ("title", game.Title), ("titleId", package.TitleId.ToString("X8")));
        }
        else if (package.ContentType == StfsPackage.TitleUpdateContentType)
        {
            refused = ContentText.T["titleUpdate"];
        }
        else if (package.ContentType != StfsPackage.MarketplaceContentType)
        {
            refused = ContentText.T["notDlc"];
        }
        else if (Known(game, package.ContentId) is { RequiresTitleUpdate: true } needs)
        {
            refused = ContentText.T.Format("requiresTitleUpdate", ("name", needs.Name));
        }

        if (refused is not null)
        {
            package.Dispose();
            return new ContentResult(false, refused);
        }

        var name = Known(game, package.ContentId)?.Name ?? (package.DisplayName.Length > 0 ? package.DisplayName : package.ContentId);
        var error = Jobs.Start(game.Id, "dlc", async (progress, cancel) =>
        {
            using (package)
            {
                await Task.Yield();
                InstallPackage(package, shared, titleId, name, progress, cancel);
                return ContentText.T.Format("installed", ("name", name));
            }
        });
        if (error is not null)
        {
            package.Dispose();
        }

        return new ContentResult(error is null, error);
    }

    private void InstallPackage(StfsPackage package, string shared, uint titleId, string name, JobProgress progress, CancellationToken cancel)
    {
        progress.Restart(ContentText.T["phase.checking"], 0);
        try
        {
            package.LoadFiles();
        }
        catch (StfsException e)
        {
            Console.Error.WriteLine($"[content] {package.ContentId}: {e.Message}");
            throw new InvalidOperationException(Message(e));
        }

        if (package.Files.Count == 0)
        {
            throw new InvalidOperationException(ContentText.T["damagedPackage"]);
        }

        Directory.CreateDirectory(Path.Combine(shared, MarketplaceFolder));
        Directory.CreateDirectory(Path.GetDirectoryName(HeaderFile(shared, package.ContentId))!);
        RefuseLinks(shared);
        var available = AvailableSpace?.Invoke(shared) ?? new DriveInfo(Path.GetPathRoot(Path.GetFullPath(shared))!).AvailableFreeSpace;
        if (available < package.TotalBytes + SpaceMargin)
        {
            throw new InvalidOperationException(ContentText.T.Format("noSpace",
                ("needed", Sizes.Text(package.TotalBytes + SpaceMargin)), ("free", Sizes.Text(available))));
        }

        // Extracted beside the type folder (the content manager never lists it), then moved in whole: the pack is
        // either absent, the previous copy, or complete. The header goes last.
        var work = Path.Combine(shared, ".install-" + package.ContentId);
        var previous = Path.Combine(shared, ".previous-" + package.ContentId);
        var target = PackFolder(shared, package.ContentId);
        var header = HeaderFile(shared, package.ContentId);
        DeleteFolder(work);
        DeleteFolder(previous);
        try
        {
            Directory.CreateDirectory(work);
            progress.Restart(ContentText.T["phase.copying"], package.TotalBytes);
            package.ExtractTo(work, progress.Add, cancel);
            cancel.ThrowIfCancellationRequested();
            if (Directory.Exists(target))
            {
                Directory.Move(target, previous);
            }

            try
            {
                Directory.Move(work, target);
                File.WriteAllBytes(header + ".tmp", BuildHeader(titleId, package.ContentId, name, package.LicenseMask));
                File.Move(header + ".tmp", header, overwrite: true);
            }
            catch
            {
                DeleteFolder(target);
                if (Directory.Exists(previous))
                {
                    Directory.Move(previous, target);
                }

                throw;
            }
        }
        catch (StfsException e)
        {
            Console.Error.WriteLine($"[content] {package.ContentId}: {e.Message}");
            throw new InvalidOperationException(Message(e));
        }
        finally
        {
            DeleteFolder(work);
            DeleteFolder(previous);
            TryDelete(header + ".tmp");
        }
    }

    // Nothing between the user data folder and the packs may be a link: removing or replacing a pack must not reach
    // anything outside it.
    private static void RefuseLinks(string shared)
    {
        foreach (var path in new[] { shared, Path.Combine(shared, MarketplaceFolder), Path.Combine(shared, "Headers"), Path.Combine(shared, "Headers", MarketplaceFolder) })
        {
            if (Directory.Exists(path) && new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new InvalidOperationException(ContentText.T.Format("linkedFolder", ("folder", path)));
            }
        }
    }

    private static void DeleteFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        if (new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            Directory.Delete(path); // the link only, never what it points to
            return;
        }

        Directory.Delete(path, recursive: true);
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    // ---- removal ------------------------------------------------------------------------------------------------

    /// <summary>Removes one installed pack (its folder and its header) and nothing else.</summary>
    public ContentResult Remove(string id, string contentId)
    {
        if (Find(id) is not { } game)
        {
            return new ContentResult(false, ContentText.T["unknownGame"]);
        }

        if (SharedRoot(game) is not { } shared)
        {
            return new ContentResult(false, Unsupported(game));
        }

        if (IsRunning(game))
        {
            return new ContentResult(false, ContentText.T["running"]);
        }

        contentId = contentId.ToUpperInvariant();
        if (!ContentIdPattern().IsMatch(contentId)
            || InstalledPacks(shared, TitleIdOf(game)).All(p => p.ContentId != contentId))
        {
            return new ContentResult(false, ContentText.T["notInstalled"]);
        }

        try
        {
            RefuseLinks(shared);
            // Out of the type folder at once (one rename), then deleted: the game never sees half a pack.
            var removing = Path.Combine(shared, ".remove-" + contentId);
            DeleteFolder(removing);
            Directory.Move(PackFolder(shared, contentId), removing);
            File.Delete(HeaderFile(shared, contentId));
            DeleteFolder(removing);
            return new ContentResult(true, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Console.Error.WriteLine($"[content] remove {contentId}: {e}");
            return new ContentResult(false, ContentText.T.Format("removeFailed", ("error", e.Message)));
        }
    }
}

/// <summary>Byte counts for messages: "1.2 GB" in the current language's number format.</summary>
internal static class Sizes
{
    public static string Text(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(unit == 0 ? "0" : "0.0", System.Globalization.CultureInfo.GetCultureInfo(Localization.Current)) + " " + units[unit];
    }
}
