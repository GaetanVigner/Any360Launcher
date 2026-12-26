using Any360Launcher.Core;

namespace Any360Launcher.Tests;

public sealed class OptionsStoreTests
{
    public OptionsStoreTests()
    {
        File.Delete(LauncherPaths.OptionsFile);
    }

    [Fact]
    public void Starts_from_defaults_when_no_file_exists()
    {
        var store = new OptionsStore();
        Assert.Equal("-1", store.Snapshot().Global["fpsLimit"]);
        Assert.Empty(store.Snapshot().Games);
    }

    [Fact]
    public void A_game_runs_with_global_values_and_its_overrides_on_top()
    {
        var store = new OptionsStore();
        store.Set(null, "fpsLimit", "120");
        store.Set("crackdown", "fpsLimit", "30");
        store.Set("crackdown", "launchArguments", "--x");

        var crackdown = store.Effective("crackdown");
        Assert.Equal("30", crackdown["fpsLimit"]);
        Assert.Equal("--x", crackdown["launchArguments"]);
        Assert.Equal("4", crackdown["msaa"]);
        Assert.Equal("120", store.Effective("other")["fpsLimit"]);
    }

    [Fact]
    public void A_null_value_goes_back_to_global_then_to_the_default()
    {
        var store = new OptionsStore();
        store.Set("crackdown", "fpsLimit", "30");
        store.Set("crackdown", "fpsLimit", null);
        Assert.Equal("-1", store.Effective("crackdown")["fpsLimit"]);

        store.Set(null, "vsync", "false");
        store.Set(null, "vsync", null);
        Assert.Equal("true", store.Effective("crackdown")["vsync"]);

        store.Set(null, "custom", "x");
        store.Set(null, "custom", null);
        Assert.False(store.Effective("crackdown").ContainsKey("custom"));
    }

    [Fact]
    public void Edition_defaults_sit_between_built_in_defaults_and_the_user()
    {
        var edition = new Dictionary<string, string> { ["fpsLimit"] = "120", ["savesSyncFolder"] = "/cloud" };
        var store = new OptionsStore(() => edition);
        Assert.Equal("120", store.Effective("g")["fpsLimit"]);
        Assert.Equal("/cloud", store.Snapshot().Global["savesSyncFolder"]);
        Assert.Equal("4", store.Effective("g")["msaa"]);

        store.Set(null, "fpsLimit", "30");
        Assert.Equal("30", store.Effective("g")["fpsLimit"]);
    }

    [Theory]
    [InlineData("Jupiter\n", null, true)] // LCD Deck, Desktop Mode
    [InlineData("Galileo\n", null, true)] // OLED Deck, Desktop Mode
    [InlineData(null, "1", true)] // Gaming Mode, mainboard unreadable
    [InlineData("ROG STRIX B650", null, false)]
    [InlineData("ROG STRIX B650", "0", false)]
    [InlineData(null, null, false)]
    public void A_steam_deck_renders_at_the_games_own_size_without_msaa(string? board, string? variable, bool deck)
    {
        var game = new OptionsStore(null, DeviceDefaults.For(board, variable)).Effective("g");
        Assert.Equal(deck ? "1" : "2", game["scale"]);
        Assert.Equal(deck ? "1" : "4", game["msaa"]);
        Assert.Equal("-1", game["fpsLimit"]);
    }

    [Fact]
    public void Device_defaults_give_way_to_the_edition_and_to_the_player_and_are_never_saved()
    {
        var edition = new Dictionary<string, string> { ["msaa"] = "2" };
        var store = new OptionsStore(() => edition, DeviceDefaults.SteamDeck);
        Assert.Equal("2", store.Effective("g")["msaa"]);

        store.Set(null, "scale", "2");
        store.Set("g", "scale", "3");
        Assert.Equal("2", store.Effective("other")["scale"]);
        Assert.Equal("3", store.Effective("g")["scale"]);
        Assert.DoesNotContain("msaa", File.ReadAllText(LauncherPaths.OptionsFile));

        store.Set("g", "scale", null);
        store.Set(null, "scale", null);
        Assert.Equal("1", store.Effective("g")["scale"]);
    }

    [Fact]
    public void Only_what_the_user_changed_is_saved()
    {
        new OptionsStore().Set(null, "scale", "3");
        var saved = File.ReadAllText(LauncherPaths.OptionsFile);
        Assert.Contains("scale", saved);
        Assert.DoesNotContain("fpsLimit", saved);
    }

    [Fact]
    public void A_hand_written_file_with_only_global_values_can_still_be_changed()
    {
        File.WriteAllText(LauncherPaths.OptionsFile, "\uFEFF{\"global\":{\"language\":\"ja\"}}");
        var store = new OptionsStore();
        Assert.Equal("ja", store.Snapshot().Global["language"]);
        Assert.Empty(store.Snapshot().Games);

        store.Set(null, "language", "zh-TW");
        store.Set("crackdown", "fpsLimit", "30");
        Assert.Equal("zh-TW", new OptionsStore().Snapshot().Global["language"]);
        Assert.Equal("30", new OptionsStore().Effective("crackdown")["fpsLimit"]);
    }

    [Fact]
    public void Failing_edition_defaults_fall_back_to_built_in_ones()
    {
        var store = new OptionsStore(() => throw new IOException("gone"));
        Assert.Equal("-1", store.Effective("g")["fpsLimit"]);
    }

    [Fact]
    public void Values_are_saved_and_read_back_by_a_new_store()
    {
        new OptionsStore().Set("tdu", "scale", "3");
        Assert.Equal("3", new OptionsStore().Effective("tdu")["scale"]);
    }

    [Fact]
    public void An_unreadable_file_falls_back_to_defaults()
    {
        File.WriteAllText(LauncherPaths.OptionsFile, "{ broken");
        Assert.Equal("-1", new OptionsStore().Snapshot().Global["fpsLimit"]);
    }

    [Fact]
    public void Snapshots_are_not_affected_by_later_changes()
    {
        var store = new OptionsStore();
        var before = store.Snapshot();
        store.Set(null, "fpsLimit", "144");
        Assert.Equal("-1", before.Global["fpsLimit"]);
    }
}
