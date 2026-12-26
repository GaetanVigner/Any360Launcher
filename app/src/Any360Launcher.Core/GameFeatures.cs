namespace Any360Launcher.Core;

/// <summary>
/// The launcher features a port's build may or may not support, by the names
/// the catalog's "features" list and a game manifest use. Each depends on the
/// Any360 version the port was built with, so the catalog says, title by
/// title, what its current release supports; the launcher offers an option for
/// a game, and passes it, only when the game supports it
/// (<see cref="GameManifest.Supports"/>). A name the launcher does not know is
/// ignored, so the catalog can list a feature before a launcher offers it.
/// </summary>
public static class GameFeatures
{
    /// <summary>Any360's frame counter (--any360_fps_overlay), Any360 0.1.568 and later.</summary>
    public const string FpsOverlay = "fpsOverlay";

    /// <summary>FSR 1 upscaling (--any360_upscale=fsr1, --any360_fsr_sharpness), Any360 0.1.797 and later.</summary>
    public const string Fsr = "fsr";

    /// <summary>The console's language the game sees (--any360_language), Any360 0.1.854 and later.</summary>
    public const string GameLanguage = "gameLanguage";

    /// <summary>Add-on content (Marketplace DLC) the Content module installs, read by Any360 0.1.855 and later.</summary>
    public const string Content = "content";

    /// <summary>
    /// The game's own 2x anti-aliasing drawn as one sample (--any360_guest_msaa_one_sample), Any360 0.1.1160
    /// and later. Listed only for the games it was checked on (<see cref="MustBeListed"/>).
    /// </summary>
    public const string GuestMsaaOneSample = "guestMsaaOneSample";

    /// <summary>
    /// Any360's own frame rate limit (--any360_frame_rate), Any360 0.1.1529 and later. A game whose manifest maps "fpsLimit" to its own
    /// argument has a limit without it.
    /// </summary>
    public const string FrameRate = "frameRate";

    public static readonly IReadOnlyList<string> All = [FpsOverlay, Fsr, GameLanguage, Content, GuestMsaaOneSample, FrameRate];

    /// <summary>
    /// Features a game without a "features" list does not get: an older build ignores the argument, so the option
    /// would look on and do nothing.
    /// </summary>
    public static readonly IReadOnlyList<string> MustBeListed = [GuestMsaaOneSample, FrameRate];
}
