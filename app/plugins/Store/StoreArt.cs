namespace Store;

public sealed record CatalogArtFile(string File, string Source);

/// <summary>
/// The catalog's covers and banners, copied into each title's bundle
/// (&lt;bundle&gt;/art/cover.jpg, hero.jpg; a game not installed: Any360's titles folder) — the Any360 bundle layout,
/// which the store shows through the core's bundle-art route and the library
/// uses once the game is installed. art/catalog-art.json records what came
/// from the catalog: a file that is not in it was made by someone else (Any360's
/// title_art.py, the player) and is never replaced; a catalog file is replaced
/// when the catalog points somewhere else.
/// </summary>
public static class StoreArt
{
    public static readonly string[] Kinds = ["cover", "hero"];

    private static string Folder(string id) => Path.Combine(InstallPaths.For(id).Bundle, "art");

    private static string TrackFile(string id) => Path.Combine(Folder(id), "catalog-art.json");

    public static List<CatalogArtFile> Tracked(string id)
    {
        try
        {
            return File.Exists(TrackFile(id)) ? NetVueJson.Deserialize<List<CatalogArtFile>>(File.ReadAllText(TrackFile(id))) ?? [] : [];
        }
        catch
        {
            return [];
        }
    }

    /// <summary>The bundle's image of that kind (cover, hero), whatever its type, or null.</summary>
    public static string? Existing(string id, string kind) =>
        new[] { ".jpg", ".jpeg", ".png", ".webp" }.Select(ext => Path.Combine(Folder(id), kind + ext)).FirstOrDefault(File.Exists);

    /// <summary>Copies what is missing or changed; returns how many files were written. Failures are logged, never thrown.</summary>
    public static async Task<int> SyncAsync(CatalogTitle title, CatalogClient client, CancellationToken cancel = default)
    {
        var written = 0;
        var tracked = Tracked(title.Id);
        foreach (var (kind, value) in new[] { ("cover", title.Cover), ("hero", title.Hero) })
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var source = CatalogClient.ResolveRelative(value);
            var name = kind + Path.GetExtension(new Uri(source, UriKind.RelativeOrAbsolute).IsAbsoluteUri ? new Uri(source).AbsolutePath : source).ToLowerInvariant();
            var existing = Existing(title.Id, kind);
            var mine = tracked.FirstOrDefault(t => t.File == name);
            if (existing is not null && (mine is null || mine.Source == source))
            {
                continue; // someone else's image, or the catalog's, unchanged
            }

            try
            {
                var bytes = await client.ReadAsync(source, cancel);
                Directory.CreateDirectory(Folder(title.Id));
                if (existing is not null && Path.GetFileName(existing) != name)
                {
                    File.Delete(existing);
                }

                File.WriteAllBytes(Path.Combine(Folder(title.Id), name), bytes);
                tracked.RemoveAll(t => t.File == name);
                tracked.Add(new CatalogArtFile(name, source));
                written++;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[store] {title.Id} {kind}: {e.Message}");
            }
        }

        if (written > 0)
        {
            File.WriteAllBytes(TrackFile(title.Id), NetVueJson.SerializeToUtf8Bytes(tracked));
        }

        return written;
    }

    /// <summary>The URL the page loads a bundle image from, or null when there is none yet.</summary>
    public static string? Url(string id, string kind) =>
        Existing(id, kind) is { } path
            ? $"/api/launcher/bundle-art?id={Uri.EscapeDataString(id)}&kind={kind}&v={File.GetLastWriteTimeUtc(path).Ticks}"
            : null;
}
