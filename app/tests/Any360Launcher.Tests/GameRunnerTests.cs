using System.Collections.Concurrent;
using Any360Launcher.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Any360Launcher.Tests;

public sealed class GameRunnerTests
{
    private sealed class ListSource(params GameManifest[] games) : IGameSource
    {
        public IEnumerable<GameManifest> Load() => games;
    }

    private sealed class FailingSource : IGameSource
    {
        public IEnumerable<GameManifest> Load() => throw new IOException("drive gone");
    }

    private sealed class Recorder : ISessionObserver
    {
        public readonly ConcurrentQueue<string> Events = new();
        public readonly TaskCompletionSource<TimeSpan> Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Started(GameManifest game) => Events.Enqueue("start:" + game.Id);

        public void Ended(GameManifest game, TimeSpan duration)
        {
            Events.Enqueue("end:" + game.Id);
            Finished.TrySetResult(duration);
        }
    }

    private sealed class Details : IGameDetails
    {
        public void Describe(GameManifest game, IDictionary<string, object?> view) => view["extra"] = game.Id.Length;
    }

    private sealed class ThrowingDetails : IGameDetails
    {
        public void Describe(GameManifest game, IDictionary<string, object?> view) => throw new InvalidOperationException("boom");
    }

    private static (GameRunner Runner, OptionsStore Options) Create(Action<ServiceCollection> configure)
    {
        File.Delete(LauncherPaths.OptionsFile);
        var services = new ServiceCollection();
        configure(services);
        var options = new OptionsStore();
        return (new GameRunner(services.BuildServiceProvider(), options), options);
    }

    private static GameManifest QuickGame(string id = "quick", ManifestOption[]? options = null)
    {
        var (exe, args) = TestEnvironment.QuickExit;
        return TestEnvironment.Manifest(id, "Quick", exe, args, options);
    }

    [Fact]
    public void Games_merge_every_source_by_title_and_the_first_source_wins_an_id()
    {
        var (runner, _) = Create(s =>
        {
            s.AddSingleton<IGameSource>(new ListSource(TestEnvironment.Manifest("b", "Bravo"), TestEnvironment.Manifest("a", "Alpha")));
            s.AddSingleton<IGameSource>(new FailingSource());
            s.AddSingleton<IGameSource>(new ListSource(TestEnvironment.Manifest("a", "Alpha (copie)"), TestEnvironment.Manifest("c", "Charlie")));
        });

        var games = runner.Games();
        Assert.Equal(["Alpha", "Bravo", "Charlie"], games.Select(g => g.Title));
        Assert.Equal(games[0], runner.Find("A"));
        Assert.Null(runner.Find("zzz"));
    }

    [Fact]
    public void A_view_has_the_core_fields_then_what_modules_add_and_survives_a_failing_module()
    {
        var installed = QuickGame("ok");
        var missing = TestEnvironment.Manifest("gone", "Gone", Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".exe"));
        var (runner, _) = Create(s =>
        {
            s.AddSingleton<IGameSource>(new ListSource(installed, missing));
            s.AddSingleton<IGameDetails>(new ThrowingDetails());
            s.AddSingleton<IGameDetails>(new Details());
        });

        var view = runner.View(installed);
        Assert.Equal("installed", view["state"]);
        Assert.Equal(2, view["extra"]);
        Assert.Equal("not-installed", runner.View(missing)["state"]);
        Assert.Equal(missing.ResolveExecutable() ?? "", runner.View(missing)["missingExecutable"]);
    }

    [Theory]
    [InlineData("alpha", "alpha")]
    [InlineData("beta", "beta")]
    [InlineData("release", "release")]
    [InlineData("gold", null)]
    [InlineData(null, null)]
    public void A_view_has_the_release_state_of_a_catalog_port_only_when_it_is_a_known_one(string? state, string? shown)
    {
        var game = QuickGame("rel") with { ReleaseState = state };
        var (runner, _) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game)));
        var view = runner.View(game);
        Assert.Equal(shown, view.GetValueOrDefault("releaseState"));
        Assert.Equal(shown is not null, view.ContainsKey("releaseState"));
    }

    [Fact]
    public void Command_line_is_manifest_arguments_then_mapped_options_then_free_arguments()
    {
        var game = TestEnvironment.Manifest("g", "G", "g.exe", ["--base"], [new ManifestOption("fpsLimit", "--fps={value}")]);
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game)));
        options.Set("g", "launchArguments", "--a  --b=1 ");

        Assert.Equal(["--base", "--fps=60", "--a", "--b=1"], runner.ArgumentsFor(game));
    }

    [Fact]
    public void The_frame_counter_is_passed_to_every_game_only_when_on()
    {
        var game = TestEnvironment.Manifest("g", "G", "g.exe", ["--base"], [new ManifestOption("fpsLimit", "--fps={value}")]);
        var mapped = TestEnvironment.Manifest("m", "M", "m.exe", [], [new ManifestOption("fpsOverlay", "--own_counter={value}")]);
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game, mapped)));

        Assert.Equal(["--base", "--fps=60"], runner.ArgumentsFor(game));  // off by default: nothing passed
        options.Set(null, "fpsOverlay", "true");
        Assert.Equal(["--base", "--fps=60", "--any360_fps_overlay=true"], runner.ArgumentsFor(game));
        Assert.Equal(["--own_counter=true"], runner.ArgumentsFor(mapped));  // a manifest's own mapping wins
        options.Set("g", "fpsOverlay", "false");
        Assert.Equal(["--base", "--fps=60"], runner.ArgumentsFor(game));  // a game's override off
    }

    [Fact]
    public void The_games_language_is_English_by_default_and_passed_only_when_another()
    {
        var game = TestEnvironment.Manifest("g", "G", "g.exe", ["--base"], []);
        var other = TestEnvironment.Manifest("o", "O", "o.exe", [], []);
        var mapped = TestEnvironment.Manifest("m", "M", "m.exe", [], [new ManifestOption("gameLanguage", "--lang={value}")]);
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game, other, mapped)));

        Assert.Equal("1", options.Effective("g")["gameLanguage"]);
        Assert.Equal(["--base"], runner.ArgumentsFor(game));  // English: Any360's default, nothing passed

        options.Set(null, "gameLanguage", "4");
        Assert.Equal(["--base", "--any360_language=4"], runner.ArgumentsFor(game));
        Assert.Equal(["--lang=4"], runner.ArgumentsFor(mapped));  // a manifest's own mapping wins
        options.Set("o", "gameLanguage", "2");  // one game in Japanese
        Assert.Equal(["--any360_language=2"], runner.ArgumentsFor(other));
        options.Set("g", "gameLanguage", "1");  // one game back in English
        Assert.Equal(["--base"], runner.ArgumentsFor(game));
        options.Set("g", "gameLanguage", "99");  // not a console language: nothing
        Assert.Equal(["--base"], runner.ArgumentsFor(game));

        options.Set(null, "gameLanguage", null);
        options.Set("g", "gameLanguage", null);
        options.Set("o", "gameLanguage", null);
        Assert.Empty(runner.ArgumentsFor(other));
    }

    [Fact]
    public void Any360_options_reach_only_the_games_whose_build_supports_them()
    {
        // The catalog says what each release supports: FSR here, not the language nor the frame counter.
        var listed = TestEnvironment.Manifest("l", "L", "l.exe", [], []) with { Features = ["fsr", "someFutureFeature"] };
        var unlisted = TestEnvironment.Manifest("u", "U", "u.exe", [], []);  // added by hand: every feature
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(listed, unlisted)));
        options.Set(null, "fsr", "true");
        options.Set(null, "fpsOverlay", "true");
        options.Set(null, "gameLanguage", "4");
        try
        {
            Assert.Equal(["--any360_upscale=fsr1"], runner.ArgumentsFor(listed));
            Assert.Equal(["--any360_language=4", "--any360_fps_overlay=true", "--any360_upscale=fsr1"], runner.ArgumentsFor(unlisted));
            Assert.True(listed.Supports("FSR") && !listed.Supports(GameFeatures.GameLanguage) && unlisted.Supports(GameFeatures.Content));
        }
        finally
        {
            options.Set(null, "fsr", null);
            options.Set(null, "fpsOverlay", null);
            options.Set(null, "gameLanguage", null);
        }
    }

    [Fact]
    public void Reduced_game_anti_aliasing_is_off_by_default_and_reaches_only_games_that_list_it()
    {
        var listed = TestEnvironment.Manifest("l", "L", "l.exe", ["--base"], []) with { Features = ["guestMsaaOneSample"] };
        var older = TestEnvironment.Manifest("o", "O", "o.exe", [], []) with { Features = ["fsr"] };
        var unlisted = TestEnvironment.Manifest("u", "U", "u.exe", [], []);  // no list: may be a build that ignores it
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(listed, older, unlisted)));
        try
        {
            Assert.Equal("false", options.Effective("l")["guestMsaaOneSample"]);
            Assert.Equal(["--base"], runner.ArgumentsFor(listed));  // off: the title's own choice stays

            options.Set(null, "guestMsaaOneSample", "true");
            Assert.Equal(["--base", "--any360_guest_msaa_one_sample=on"], runner.ArgumentsFor(listed));
            Assert.Empty(runner.ArgumentsFor(older));
            Assert.Empty(runner.ArgumentsFor(unlisted));
            Assert.False(unlisted.Supports("GUESTMSAAONESAMPLE"));
        }
        finally
        {
            options.Set(null, "guestMsaaOneSample", null);
        }
    }

    [Fact]
    public void Frame_rate_is_the_games_own_by_default_and_passed_only_when_chosen()
    {
        var shared = TestEnvironment.Manifest("s", "S", "s.exe", [], []) with { Features = ["frameRate"] };
        var older = TestEnvironment.Manifest("o", "O", "o.exe", [], []) with { Features = ["fsr"] };
        var unlisted = TestEnvironment.Manifest("u", "U", "u.exe", [], []);
        var mapped = TestEnvironment.Manifest("m", "M", "m.exe", [], [new ManifestOption("fpsLimit", "--fps={value}")]) with { Features = ["frameRate"] };
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(shared, older, unlisted, mapped)));
        try
        {
            Assert.Empty(runner.ArgumentsFor(shared));  // a 30 FPS game stays at 30
            Assert.Equal(["--fps=60"], runner.ArgumentsFor(mapped));  // a port's own argument: 60, as before

            foreach (var rate in new[] { "30", "0" })
            {
                options.Set(null, "fpsLimit", rate);
                Assert.Equal(["--any360_frame_rate=" + rate], runner.ArgumentsFor(shared));
                Assert.Equal(["--fps=" + rate], runner.ArgumentsFor(mapped));  // its own mapping wins
                Assert.Empty(runner.ArgumentsFor(older));
                Assert.Empty(runner.ArgumentsFor(unlisted));
            }

            options.Set("s", "fpsLimit", "-1");  // one game back to its own rate
            Assert.Empty(runner.ArgumentsFor(shared));
            options.Set("s", "fpsLimit", "fast");
            Assert.Empty(runner.ArgumentsFor(shared));

            Assert.True(Any360Options.LimitsFrameRate(shared) && Any360Options.LimitsFrameRate(mapped));
            Assert.False(Any360Options.LimitsFrameRate(older) || Any360Options.LimitsFrameRate(unlisted));
        }
        finally
        {
            options.Set(null, "fpsLimit", null);
            options.Set("s", "fpsLimit", null);
        }
    }

    [Fact]
    public void Fsr_upscaling_is_off_by_default_and_passed_only_when_on()
    {
        var game = TestEnvironment.Manifest("g", "G", "g.exe", ["--base"], []);
        var other = TestEnvironment.Manifest("o", "O", "o.exe", [], []);
        var (runner, options) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game, other)));

        Assert.Equal("false", options.Effective("g")["fsr"]);
        Assert.Equal(["--base"], runner.ArgumentsFor(game));  // off: nothing passed, Any360's linear default
        options.Set(null, "fsrSharpness", "0.5");
        Assert.Equal(["--base"], runner.ArgumentsFor(game));  // sharpness alone: still nothing

        options.Set(null, "fsr", "true");
        Assert.Equal(["--base", "--any360_upscale=fsr1", "--any360_fsr_sharpness=0.5"], runner.ArgumentsFor(game));
        options.Set(null, "fsrSharpness", null);
        Assert.Equal(["--base", "--any360_upscale=fsr1"], runner.ArgumentsFor(game));  // unset: Any360's 0.2

        options.Set("g", "fsr", "false");  // one game's override
        Assert.Equal(["--base"], runner.ArgumentsFor(game));
        Assert.Equal(["--any360_upscale=fsr1"], runner.ArgumentsFor(other));
        options.Set(null, "fsr", null);
        options.Set("o", "fsr", "true");
        Assert.Equal(["--any360_upscale=fsr1"], runner.ArgumentsFor(other));
        options.Set("o", "fsr", null);  // back to the global value
        Assert.Empty(runner.ArgumentsFor(other));
    }

    [Fact]
    public void Launch_refuses_unknown_games_and_missing_executables()
    {
        var missing = TestEnvironment.Manifest("gone", "Gone", Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".exe"));
        var (runner, _) = Create(s => s.AddSingleton<IGameSource>(new ListSource(missing)));

        Assert.StartsWith("Jeu inconnu", runner.Launch("nope"));
        Assert.StartsWith("Exécutable introuvable", runner.Launch("gone"));
    }

    [Fact]
    public async Task Launch_starts_the_process_and_observers_hear_start_and_end()
    {
        var recorder = new Recorder();
        var game = QuickGame();
        var (runner, _) = Create(s =>
        {
            s.AddSingleton<IGameSource>(new ListSource(game));
            s.AddSingleton<ISessionObserver>(recorder);
        });

        Assert.Null(runner.Launch(game.Id));
        var duration = await recorder.Finished.Task.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.True(duration >= TimeSpan.Zero);
        Assert.Equal(["start:quick", "end:quick"], recorder.Events);
        Assert.False(runner.IsRunning(game.Id));
    }

    [Fact]
    public void A_running_game_cannot_be_launched_twice()
    {
        // A shell that waits a few seconds, so the second launch finds it running.
        var (exe, _) = TestEnvironment.QuickExit;
        string[] wait = OperatingSystem.IsWindows() ? ["/c", "ping -n 4 127.0.0.1 >nul"] : ["-c", "sleep 3"];
        var game = TestEnvironment.Manifest("slow", "Slow", exe, wait);
        var (runner, _) = Create(s => s.AddSingleton<IGameSource>(new ListSource(game)));

        Assert.Null(runner.Launch("slow"));
        Assert.True(runner.IsRunning("slow"));
        Assert.Equal("running", runner.View(game)["state"]);
        Assert.Equal("Le jeu est déjà lancé.", runner.Launch("slow"));
    }
}
