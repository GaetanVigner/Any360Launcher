namespace Any360Launcher.Core;

/*
  What a module implements to extend the launcher. A module registers its
  implementations in IAppModule.ConfigureServices; the core asks the service
  provider for every implementation at the moment it needs them, so adding a
  module never touches the core and removing one never breaks it.
*/

/// <summary>
/// Somewhere games come from. The core ships one (manifests bundled with the
/// app — the standalone launcher's single game); the Library module adds the
/// user's own library folders; a store module would add installed downloads.
/// The first source to provide an id wins.
/// </summary>
public interface IGameSource
{
    IEnumerable<GameManifest> Load();
}

/// <summary>
/// Told when a game starts and stops — playtime, saves sync, Steam rich
/// presence. Called on a background thread; must not throw (failures are
/// logged and ignored, a broken observer must not break playing).
/// </summary>
public interface ISessionObserver
{
    /// <summary>
    /// Just before the game's process starts, on the launching thread: the
    /// last moment to prepare its files (Saves: pull from the cloud folder,
    /// snapshot). Keep it short, the player is waiting.
    /// </summary>
    void Starting(GameManifest game)
    {
    }

    void Started(GameManifest game);

    void Ended(GameManifest game, TimeSpan duration);
}

/// <summary>
/// Adds fields to a game as the client sees it — "playtimeMinutes" and
/// "lastPlayed" from Playtime, "achievements" from Achievements. Keys are
/// camelCase; a field no module provides is simply absent, and the client
/// shows nothing for it.
/// </summary>
public interface IGameDetails
{
    void Describe(GameManifest game, IDictionary<string, object?> view);
}

/// <summary>
/// Adds arguments to a game's command line from its options — Controls: the
/// player's button layouts, written to a file the game reads. Asked after
/// Any360's own switches and before the free "launchArguments" option, also
/// when the options window shows the command line (so keep it cheap and
/// idempotent). Return nothing when the options leave the game as it is.
/// </summary>
public interface ILaunchArguments
{
    IEnumerable<string> ArgumentsFor(GameManifest game, IReadOnlyDictionary<string, string> effective);
}
