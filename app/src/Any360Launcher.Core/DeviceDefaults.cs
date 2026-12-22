namespace Any360Launcher.Core;

/// <summary>
/// Default option values for the machine the launcher runs on, where the
/// built-in ones do not fit it. Defaults only: whatever the player sets wins,
/// and "back to the default" returns here.
///
/// Steam Deck: its screen is 1280x800 and a game's own frame about 1280x720.
/// The built-in 2x scale with 4x MSAA renders four times the pixels its GPU
/// has to, for a picture the screen then shrinks.
/// </summary>
public static class DeviceDefaults
{
    /// <summary>The mainboard's name, readable without rights and inside a Flatpak.</summary>
    private const string BoardNameFile = "/sys/class/dmi/id/board_name";

    public static readonly IReadOnlyDictionary<string, string> SteamDeck = new Dictionary<string, string>
    {
        ["scale"] = "1",
        ["msaa"] = "1", // off
    };

    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    private static readonly Lazy<IReadOnlyDictionary<string, string>> ThisMachine =
        new(() => For(BoardName(), Environment.GetEnvironmentVariable("SteamDeck")));

    /// <summary>This machine's defaults (read once: the machine does not change).</summary>
    public static IReadOnlyDictionary<string, string> Current => ThisMachine.Value;

    /// <summary>
    /// By the mainboard first (Jupiter: the LCD Deck, Galileo: the OLED one),
    /// so the defaults are the same in Desktop Mode, where Steam's SteamDeck
    /// variable is not set, and in Gaming Mode.
    /// </summary>
    public static IReadOnlyDictionary<string, string> For(string? boardName, string? steamDeckVariable) =>
        boardName?.Trim() is "Jupiter" or "Galileo" || steamDeckVariable == "1" ? SteamDeck : None;

    private static string? BoardName()
    {
        try
        {
            return OperatingSystem.IsLinux() && File.Exists(BoardNameFile) ? File.ReadAllText(BoardNameFile) : null;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[options] Mainboard name unreadable: {e.Message}");
            return null;
        }
    }
}
