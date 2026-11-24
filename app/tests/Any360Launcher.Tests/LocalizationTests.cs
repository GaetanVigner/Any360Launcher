using System.Reflection;
using Any360Launcher.Core;

namespace Any360Launcher.Tests;

/// <summary>The launcher's language and every assembly's messages in every language.</summary>
public sealed class LocalizationTests
{
    [Fact]
    public void The_language_follows_the_option_then_the_system_then_english()
    {
        Assert.Equal("zh-TW", Localization.Match(["zh-Hant-HK"]));
        Assert.Equal("zh-TW", Localization.Match(["zh_TW.UTF-8"]));
        Assert.Equal("zh-CN", Localization.Match(["zh-Hans"]));
        Assert.Equal("zh-CN", Localization.Match(["zh-SG"]));
        Assert.Equal("pt", Localization.Match(["pt-BR"]));
        Assert.Equal("de", Localization.Match(["C", "de_DE.UTF-8"]));
        Assert.Null(Localization.Match(["it-IT", "nl"]));
        Assert.Equal("fr", Localization.System); // TestCulture

        try
        {
            Localization.Use(() => "ja");
            Assert.Equal("ja", Localization.Current);
            Localization.Use(() => "");
            Assert.Equal("fr", Localization.Current);
            Localization.Use(() => "xx");
            Assert.Equal("fr", Localization.Current);
        }
        finally
        {
            Localization.Use(() => null);
        }
    }

    public static TheoryData<string> Assemblies() =>
        ["Any360Launcher.Core", "Library", "Saves", "Screenshots", "Store"];

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Every_language_has_every_message_with_its_placeholders(string name)
    {
        var texts = new Texts(Assembly.Load(name));
        var english = texts.Catalog("en");
        Assert.NotEmpty(english);
        foreach (var language in Localization.Languages)
        {
            var catalog = texts.Catalog(language);
            foreach (var (key, text) in english)
            {
                Assert.True(catalog.TryGetValue(key, out var translated), $"{name} {language}: missing {key}");
                var placeholders = System.Text.RegularExpressions.Regex.Matches(text, @"\{\w+\}").Select(m => m.Value).Order();
                var theirs = System.Text.RegularExpressions.Regex.Matches(translated!, @"\{\w+\}").Select(m => m.Value).Order();
                Assert.Equal(placeholders, theirs);
            }
        }
    }

    [Fact]
    public void A_message_is_in_the_current_language_else_english_else_its_key()
    {
        Assert.Equal("Jeu inconnu : demo", CoreText.T.Format("unknownGame", ("id", "demo")));
        Assert.Equal("Unknown game: demo", CoreText.T.Get("unknownGame", "en").Replace("{id}", "demo"));
        Assert.Equal("nope", CoreText.T["nope"]);
    }
}
