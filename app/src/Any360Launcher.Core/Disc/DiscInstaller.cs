using System.Security.Cryptography;

namespace Any360Launcher.Core;

/// <summary>
/// The disc a port needs: its default.xex (size + SHA-256 identify the one
/// version the port supports), the path prefixes not copied, and where the
/// files go, relative to the game's folder ("game" by default). The same
/// shape in a game manifest ("disc") and in the store's catalog.
/// </summary>
public sealed record DiscSpec(string XexSha256, long XexSize, List<string>? Excluded, string? Folder = null)
{
    public const string DefaultFolder = "game";

    public static readonly List<string> DefaultExcluded = ["$SystemUpdate/"];

    /// <summary>The entry XEX's name in an activated game folder, whatever its case on the disc.</summary>
    public const string EntryXex = "default.xex";

    /// <summary>True when the folder holds the entry XEX, in any case (a disc copied by hand may have DEFAULT.XEX).</summary>
    public static bool HoldsEntryXex(string folder) =>
        Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any(f => string.Equals(Path.GetFileName(f), EntryXex, StringComparison.OrdinalIgnoreCase));
}

/// <summary>What an activation did: files copied, the title read from the XEX, its achievement count.</summary>
public sealed record DiscActivation(int Files, TitleFile Title, int Achievements);

/// <summary>
/// Installs a game's files from the player's disc — an Xbox 360 disc image
/// (XDVDFS .iso) or the extracted folder — the step that "activates" a port:
///
///   1. default.xex is checked against the DiscSpec (size + SHA-256);
///   2. every file but the excluded prefixes is copied into a staging folder,
///      each size checked, then swapped in place: a failed or cancelled copy
///      leaves the previous files as they were; the entry XEX is written as
///      default.xex whatever its case on the disc;
///   3. the title's name, icon and achievements are read from the XEX into the
///      metadata folder (title.json, achievements.json, icons/).
///
/// Used by the core (a manifest with "disc", e.g. the standalone launcher) and
/// by the Store module (catalog titles).
/// </summary>
public static class DiscInstaller
{
    private const long SpaceMargin = 64L << 20;

    public static Task<DiscActivation> ActivateAsync(DiscSpec spec, string source, string gameFolder, string metadataFolder, JobProgress progress, CancellationToken cancel) =>
        Task.Run(() => Activate(spec, source, gameFolder, metadataFolder, progress, cancel), cancel);

    public static DiscActivation Activate(DiscSpec spec, string source, string gameFolder, string metadataFolder, JobProgress progress, CancellationToken cancel)
    {
        progress.Restart(CoreText.T["disc.reading"], 0);
        using var disc = new DiscSource(source.Trim().Trim('"'));

        var xex = disc.Files.FirstOrDefault(f => string.Equals(f.Path, DiscSpec.EntryXex, StringComparison.OrdinalIgnoreCase));
        if (xex.Path is null)
        {
            throw new InvalidOperationException(CoreText.T["disc.noXex"]);
        }

        progress.Restart(CoreText.T["disc.checking"], xex.Size);
        string sha;
        using (var hasher = new HashingStream())
        {
            disc.CopyTo(xex.Path, hasher, progress.Add, cancel);
            sha = hasher.Hex();
        }

        if (xex.Size != spec.XexSize || !string.Equals(sha, spec.XexSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(CoreText.T["disc.wrongVersion"]);
        }

        var excluded = spec.Excluded ?? DiscSpec.DefaultExcluded;
        var files = disc.Files.Where(f => !excluded.Any(p => f.Path.StartsWith(p, StringComparison.OrdinalIgnoreCase))).ToList();
        var total = files.Sum(f => f.Size);
        var parent = Path.GetDirectoryName(Path.GetFullPath(gameFolder))!;
        Directory.CreateDirectory(parent);
        var free = new DriveInfo(Path.GetPathRoot(parent)!).AvailableFreeSpace;
        if (free < total + SpaceMargin)
        {
            throw new InvalidOperationException(CoreText.T.Format("disc.noSpace", ("needed", Math.Round(total / (double)(1 << 30), 1)), ("free", Math.Round(free / (double)(1 << 30), 1))));
        }

        var staging = Path.GetFullPath(gameFolder) + ".new";
        DeleteDirectory(staging);
        try
        {
            progress.Restart(CoreText.T["disc.copying"], total);
            foreach (var (relative, size) in files)
            {
                cancel.ThrowIfCancellationRequested();
                var target = Path.GetFullPath(Path.Combine(staging, relative == xex.Path ? DiscSpec.EntryXex : relative));
                if (!target.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(CoreText.T.Format("disc.unsafePath", ("path", relative)));
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using (var output = File.Create(target))
                {
                    disc.CopyTo(relative, output, progress.Add, cancel);
                }

                if (new FileInfo(target).Length != size)
                {
                    throw new InvalidOperationException(CoreText.T.Format("disc.incomplete", ("path", relative)));
                }
            }

            progress.Restart(CoreText.T["disc.finishing"], 0);
            Swap(staging, Path.GetFullPath(gameFolder));
        }
        finally
        {
            DeleteDirectory(staging);
        }

        progress.Restart(CoreText.T["disc.achievements"], 0);
        var (title, achievements) = SpaExtractor.Extract(Path.Combine(gameFolder, DiscSpec.EntryXex), metadataFolder);
        return new DiscActivation(files.Count, title, achievements);
    }

    /// <summary>The title's name in its default language, or <paramref name="fallback"/>.</summary>
    public static string Name(TitleFile title, string fallback) => title.Names.GetValueOrDefault(title.DefaultLanguage) ?? fallback;

    /// <summary>Puts a staged folder in place, the previous one kept until the new one is there.</summary>
    public static void Swap(string staged, string target)
    {
        var backup = target + ".old";
        DeleteDirectory(backup);
        if (Directory.Exists(target))
        {
            Directory.Move(target, backup);
        }

        try
        {
            Directory.Move(staged, target);
        }
        catch
        {
            if (Directory.Exists(backup) && !Directory.Exists(target))
            {
                Directory.Move(backup, target);
            }

            throw;
        }

        DeleteDirectory(backup);
    }

    public static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>The source's files: an XDVDFS image, or a folder holding default.xex.</summary>
    private sealed class DiscSource : IDisposable
    {
        private readonly XdvdfsImage? _image;
        private readonly string? _folder;

        public List<(string Path, long Size)> Files { get; }

        public DiscSource(string path)
        {
            if (Directory.Exists(path))
            {
                _folder = path;
                Files = [.. Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                    .Select(f => (Path.GetRelativePath(path, f).Replace('\\', '/'), new FileInfo(f).Length))];
            }
            else if (File.Exists(path))
            {
                try
                {
                    _image = XdvdfsImage.Open(path);
                }
                catch (XdvdfsException e) when (e.Status == XdvdfsStatus.NotAnImage)
                {
                    throw new InvalidOperationException(CoreText.T["disc.notImage"]);
                }

                Files = [.. _image.Files.Select(f => (f.Path, f.Size))];
            }
            else
            {
                throw new InvalidOperationException(CoreText.T["disc.missing"]);
            }
        }

        public void CopyTo(string relative, Stream destination, Action<long> progress, CancellationToken cancel)
        {
            if (_image is not null)
            {
                _image.CopyTo(_image.Find(relative)!, destination, progress, cancel);
                return;
            }

            using var source = File.OpenRead(Path.Combine(_folder!, relative));
            var buffer = new byte[1 << 20];
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                destination.Write(buffer, 0, read);
                progress(read);
            }
        }

        public void Dispose() => _image?.Dispose();
    }

    /// <summary>A write-only stream that hashes what it is given.</summary>
    private sealed class HashingStream : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public string Hex() => Convert.ToHexString(_hash.GetHashAndReset());

        public override void Write(byte[] buffer, int offset, int count) => _hash.AppendData(buffer, offset, count);

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position { get; set; }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
