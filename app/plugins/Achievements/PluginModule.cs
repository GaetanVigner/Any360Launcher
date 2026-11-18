using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace Achievements;

/// <summary>
/// Achievements: every achievement of a game, unlocked or not.
///
///   The list   — achievements.json in the game's bundle, written by Any360's
///                metadata step from the SPA of the game's XEX (Any360
///                docs/TITLE_BUNDLE.md): name, descriptions, gamerscore, icon.
///   Unlocks    — what the game's runtime records when one is earned:
///                &lt;user data&gt;/achievements/&lt;titleId&gt;.toml, one [unlocked.&lt;id&gt;]
///                table with its filetime per achievement.
///
/// The user data folder is the manifest's "userData", else the game's
/// --user_data_root argument, else the ReXGlue default: Documents/&lt;exe name&gt;.
///
/// Adds "achievements" {unlocked, total} to each game (the hero's stat), and
/// GET /api/Achievements/list?id= for the game page's list. Client: that list.
/// </summary>
public sealed class PluginModule : IAppModule
{
    private readonly AchievementService _service = new();

    public string Name => "Achievements";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [];

    public void ConfigureServices(IServiceCollection services) =>
        services.AddSingleton<IGameDetails>(_service);

    public void UseServices(IServiceProvider services) => _service.Use(services);

    public void MapApi(IPluginApiBuilder api) =>
        api.MapGet("list", query => _service.List(query.GetValueOrDefault("id", "")));
}

/// <summary>One achievement as achievements.json has it.</summary>
public sealed record AchievementEntry(int Id, string Name, string Description, string LockedDescription, int Gamerscore, bool Secret, string? Icon);

public sealed record TitleInfo(string? TitleId);

public sealed record AchievementView(int Id, string Name, string Description, int Gamerscore, bool Secret, string? IconUrl, string? UnlockedAt);

public sealed record AchievementList(List<AchievementView> Items, int Unlocked, int Total, int Gamerscore, int GamerscoreTotal, string? UnlocksFile);

public sealed record AchievementCount(int Unlocked, int Total);

public sealed class AchievementService : IGameDetails
{
    private IServiceProvider? _services;

    public void Use(IServiceProvider services) => _services = services;

    private GameManifest? Find(string id) =>
        id.Length > 0 ? LauncherCore.GameRunnerHolder.From(_services)?.Find(id) : null;

    public void Describe(GameManifest game, IDictionary<string, object?> view)
    {
        var entries = Entries(game);
        if (entries.Count > 0)
        {
            var unlocked = Unlocks(game);
            view["achievements"] = new AchievementCount(entries.Count(e => unlocked.ContainsKey(e.Id)), entries.Count);
        }
    }

    public AchievementList List(string id)
    {
        if (Find(id) is not { } game)
        {
            return new AchievementList([], 0, 0, 0, 0, null);
        }

        var entries = Entries(game);
        var unlocks = Unlocks(game);
        var items = entries.Select(e =>
        {
            var unlocked = unlocks.TryGetValue(e.Id, out var at) ? at : null;
            // A secret one keeps its secret until earned; the locked text is the one the dashboard showed.
            var description = unlocked is not null || e.LockedDescription.Length == 0 ? e.Description : e.LockedDescription;
            var icon = e.Icon is { Length: > 0 } && game.LocalAsset(e.Icon) is not null
                ? $"/api/launcher/asset?id={Uri.EscapeDataString(game.Id)}&path={Uri.EscapeDataString(e.Icon)}"
                : null;
            return new AchievementView(e.Id, e.Name, description, e.Gamerscore, e.Secret, icon, unlocked);
        }).ToList();

        return new AchievementList(
            items,
            items.Count(i => i.UnlockedAt is not null),
            items.Count,
            items.Where(i => i.UnlockedAt is not null).Sum(i => i.Gamerscore),
            items.Sum(i => i.Gamerscore),
            UnlocksFile(game));
    }

    // ---- files ------------------------------------------------------------

    public static List<AchievementEntry> Entries(GameManifest game)
    {
        var path = Path.Combine(game.Folder, "achievements.json");
        try
        {
            return File.Exists(path) ? NetVueJson.Deserialize<List<AchievementEntry>>(File.ReadAllText(path)) ?? [] : [];
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[achievements] Unreadable {path}: {e.Message}");
            return [];
        }
    }

    /// <summary>The game's title id: the manifest's, else its bundle's title.json.</summary>
    public static string? TitleId(GameManifest game)
    {
        if (game.TitleId is { Length: > 0 } id)
        {
            return id;
        }

        var path = Path.Combine(game.Folder, "title.json");
        try
        {
            return File.Exists(path) ? NetVueJson.Deserialize<TitleInfo>(File.ReadAllText(path))?.TitleId : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Where the runtime keeps the game's user data (see the class comment).</summary>
    public static string? UserData(GameManifest game, Func<string>? documents = null)
    {
        if (game.UserData is { Length: > 0 } explicitFolder)
        {
            return Path.GetFullPath(Path.Combine(game.Folder, Environment.ExpandEnvironmentVariables(explicitFolder)));
        }

        const string flag = "--user_data_root=";
        if (game.Arguments?.FirstOrDefault(a => a.StartsWith(flag, StringComparison.Ordinal)) is { } argument)
        {
            // The launcher resolves {folder}, {game} and {userData} at launch: the same here.
            return Path.GetFullPath(Path.Combine(game.Folder, game.ExpandPlaceholders(argument[flag.Length..].Trim('"'))));
        }

        if (game.ResolveExecutable() is { } exe)
        {
            var docs = (documents ?? (() => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)))();
            return docs.Length > 0 ? Path.Combine(docs, Path.GetFileNameWithoutExtension(exe)) : null;
        }

        return null;
    }

    public static string? UnlocksFile(GameManifest game) =>
        UserData(game) is { } root && TitleId(game) is { } titleId
            ? Path.Combine(root, "achievements", titleId.ToUpperInvariant() + ".toml")
            : null;

    /// <summary>Unlocked achievement ids with their date (ISO 8601, UTC).</summary>
    public static Dictionary<int, string> Unlocks(GameManifest game)
    {
        var path = UnlocksFile(game);
        try
        {
            return path is not null && File.Exists(path) ? ParseUnlocks(File.ReadAllText(path)) : [];
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[achievements] Unreadable {path}: {e.Message}");
            return [];
        }
    }

    /// <summary>
    /// The runtime's unlock file: "[unlocked.&lt;id&gt;]" tables with "filetime = &lt;FILETIME&gt;".
    /// Only that shape is read; anything else is ignored. A missing or bad
    /// filetime still counts the achievement as unlocked, with no date.
    /// </summary>
    public static Dictionary<int, string> ParseUnlocks(string toml)
    {
        var unlocks = new Dictionary<int, string>();
        int? current = null;
        foreach (var raw in toml.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();
                current = name.StartsWith("unlocked.", StringComparison.Ordinal)
                    && int.TryParse(name["unlocked.".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                        ? id
                        : null;
                if (current is { } unlockedId)
                {
                    unlocks[unlockedId] = "";
                }

                continue;
            }

            if (current is { } at && line.StartsWith("filetime", StringComparison.Ordinal))
            {
                var value = line[(line.IndexOf('=') + 1)..].Trim();
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var filetime) && filetime > 0)
                {
                    try
                    {
                        unlocks[at] = DateTime.FromFileTimeUtc(filetime).ToString("O", CultureInfo.InvariantCulture);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        // keep it unlocked, without a date
                    }
                }
            }
        }

        return unlocks.ToDictionary(p => p.Key, p => p.Value);
    }
}
