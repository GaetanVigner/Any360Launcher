using Any360Launcher.Core;
using Controls;
using Microsoft.Extensions.DependencyInjection;

namespace Any360Launcher.Tests;

/// <summary>Controls: the layouts saved by the remap page reach the game as Any360's bindings file.</summary>
public sealed class ControlsTests
{
    private const string Swap = """{"version":1,"profiles":{"gamepad":{"xbox:a":["east"],"xbox:b":["south"]},"player2":{"base":"gamepad","xbox:x":["south"],"xbox:b":["west"]}}}""";

    private static Dictionary<string, string> Options(string? bindings) =>
        bindings is null ? [] : new() { [ControlsArguments.OptionKey] = bindings };

    [Fact]
    public void A_layout_is_written_for_the_game_and_passed_to_any360()
    {
        var folder = TestEnvironment.NewFolder("bindings");
        var controls = new ControlsArguments(() => folder);
        var game = TestEnvironment.Manifest("simpsons", "The Simpsons Game", folder: TestEnvironment.NewFolder());

        var arguments = controls.ArgumentsFor(game, Options(Swap)).ToList();
        var path = Path.Combine(folder, "simpsons.json");
        Assert.Equal(["--any360_input_bindings=" + path], arguments);
        Assert.Equal(Swap, File.ReadAllText(path));

        // Asked again (the options window shows the command line): the same file, untouched.
        var written = File.GetLastWriteTimeUtc(path);
        Assert.Equal(arguments, controls.ArgumentsFor(game, Options(Swap)));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Nothing_is_passed_without_a_layout_that_moves_something()
    {
        var controls = new ControlsArguments(() => TestEnvironment.NewFolder("bindings"));
        var game = TestEnvironment.Manifest(folder: TestEnvironment.NewFolder());
        Assert.Empty(controls.ArgumentsFor(game, Options(null)));
        Assert.Empty(controls.ArgumentsFor(game, Options("")));
        Assert.Empty(controls.ArgumentsFor(game, Options("""{"version":1,"profiles":{}}"""))); // a game back to the default
        Assert.Empty(controls.ArgumentsFor(game, Options("""{"version":2,"profiles":{"gamepad":{}}}""")));
        Assert.Empty(controls.ArgumentsFor(game, Options("{oops")));

        // A manifest mapping the option itself wins.
        var mapped = game with { Options = [new ManifestOption(ControlsArguments.OptionKey, "--own={value}")] };
        Assert.Empty(controls.ArgumentsFor(mapped, Options(Swap)));
    }

    [Fact]
    public void The_keyboard_and_mouse_player_is_passed_when_set()
    {
        var controls = new ControlsArguments(() => TestEnvironment.NewFolder("bindings"));
        var game = TestEnvironment.Manifest(folder: TestEnvironment.NewFolder());
        Assert.Equal(["--any360_keyboard_player=2"], controls.ArgumentsFor(game, new Dictionary<string, string> { ["keyboardPlayer"] = "2" }));
        Assert.Equal(["--any360_keyboard_player=0"], controls.ArgumentsFor(game, new Dictionary<string, string> { ["keyboardPlayer"] = "0" }));
        Assert.Empty(controls.ArgumentsFor(game, new Dictionary<string, string> { ["keyboardPlayer"] = "7" }));
        Assert.Empty(controls.ArgumentsFor(game, new Dictionary<string, string>()));

        var both = controls.ArgumentsFor(game, new Dictionary<string, string> { ["keyboardPlayer"] = "1", ["inputBindings"] = Swap }).ToList();
        Assert.Equal(2, both.Count);
        Assert.StartsWith("--any360_input_bindings=", both[0]);
        Assert.Equal("--any360_keyboard_player=1", both[1]);
    }

    [Fact]
    public void The_core_asks_modules_for_their_arguments_after_any360_s_switches()
    {
        File.Delete(LauncherPaths.OptionsFile);
        var options = new OptionsStore();
        var game = TestEnvironment.Manifest("demo", "Demo", folder: TestEnvironment.NewFolder());
        options.Set(null, ControlsArguments.OptionKey, Swap);
        options.Set(null, "fpsOverlay", "true");
        options.Set("demo", "launchArguments", "--extra");
        var services = new ServiceCollection()
            .AddSingleton<ILaunchArguments>(new ControlsArguments(() => TestEnvironment.NewFolder("bindings")))
            .BuildServiceProvider();

        var arguments = new GameRunner(services, options).ArgumentsFor(game);
        var bindings = arguments.ToList().FindIndex(a => a.StartsWith("--any360_input_bindings=", StringComparison.Ordinal));
        Assert.True(bindings > arguments.ToList().IndexOf("--any360_fps_overlay=true"));
        Assert.Equal("--extra", arguments[^1]);
    }
}
