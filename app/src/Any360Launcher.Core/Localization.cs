using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Any360Launcher.Core;

/// <summary>
/// The launcher's language, decided here for the whole launcher: the global option "language" (one of
/// <see cref="Languages"/>), else the system's (its UI culture), else English. The client asks for it
/// (/api/launcher/environment) and renders in it; messages the core and modules send back (errors, job states) are
/// written in it by <see cref="Texts"/>. Same rules as the client's matchLocale (design-system/src/i18n.ts).
/// </summary>
public static class Localization
{
    /// <summary>English, French, Spanish, German, Portuguese, Chinese (Simplified, Traditional), Japanese, Korean, Russian.</summary>
    public static readonly IReadOnlyList<string> Languages = ["en", "fr", "es", "de", "pt", "zh-CN", "zh-TW", "ja", "ko", "ru"];

    public const string Default = "en";

    /// <summary>The option that picks the language ("" or absent: the system's).</summary>
    public const string OptionKey = "language";

    private static Func<string?> _option = () => null;

    /// <summary>Where the chosen language is read (the core plugs its options in at start).</summary>
    public static void Use(Func<string?> option) => _option = option;

    /// <summary>The language now: the option when it names one, else the system's.</summary>
    public static string Current => _option() is { Length: > 0 } option && Match([option]) is { } chosen ? chosen : System;

    /// <summary>The system's language (its UI culture and parents).</summary>
    public static string System
    {
        get
        {
            var names = new List<string?>();
            for (var culture = CultureInfo.CurrentUICulture; !string.IsNullOrEmpty(culture.Name); culture = culture.Parent)
            {
                names.Add(culture.Name);
            }

            // Linux without a culture set: the variables every desktop sets.
            names.Add(Environment.GetEnvironmentVariable("LANGUAGE")?.Split(':')[0]);
            names.Add(Environment.GetEnvironmentVariable("LC_ALL"));
            names.Add(Environment.GetEnvironmentVariable("LANG"));
            return Match(names) ?? Default;
        }
    }

    /// <summary>
    /// The supported language for language tags, in order: Chinese by script or region (Traditional for Taiwan, Hong
    /// Kong and Macau), any Portuguese, then the base language; null when none matches.
    /// </summary>
    public static string? Match(IEnumerable<string?> tags)
    {
        foreach (var raw in tags)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw is "C" or "POSIX")
            {
                continue;
            }

            var tag = raw.Split('.')[0].Replace('_', '-').ToLowerInvariant();
            if (tag.StartsWith("zh", StringComparison.Ordinal))
            {
                return tag.Contains("hant") || tag.Contains("-tw") || tag.Contains("-hk") || tag.Contains("-mo") ? "zh-TW" : "zh-CN";
            }

            var exact = Languages.FirstOrDefault(l => string.Equals(l, tag, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
            {
                return exact;
            }

            var language = tag.Split('-')[0];
            if (Languages.Contains(language))
            {
                return language;
            }
        }

        return null;
    }
}

/// <summary>The core's own messages (Locales/*.json of Any360Launcher.Core).</summary>
public static class CoreText
{
    public static readonly Texts T = new(typeof(CoreText).Assembly);
}

/// <summary>
/// An assembly's messages in every language: its embedded <c>Locales/&lt;language&gt;.json</c> files (flat or nested
/// keys, <c>{name}</c> placeholders, as the client's catalogs). <c>texts["unknownGame"]</c> is the message in the
/// current language, else English, else the key; <c>texts.Format("key", ("name", value))</c> fills placeholders.
/// </summary>
public sealed class Texts(Assembly assembly)
{
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _catalogs = new();

    public static Texts For<T>() => new(typeof(T).Assembly);

    public string this[string key] => Get(key, Localization.Current);

    public string Format(string key, params (string Name, object? Value)[] values)
    {
        var text = this[key];
        foreach (var (name, value) in values)
        {
            text = text.Replace("{" + name + "}", Convert.ToString(value, CultureInfo.GetCultureInfo(Localization.Current)), StringComparison.Ordinal);
        }

        return text;
    }

    /// <summary>The message in `language` (else English, else the key).</summary>
    public string Get(string key, string language) =>
        Catalog(language).TryGetValue(key, out var text) ? text
        : Catalog(Localization.Default).TryGetValue(key, out var english) ? english
        : key;

    /// <summary>Every key of a language's catalog (tests: each language has English's).</summary>
    public IReadOnlyDictionary<string, string> Catalog(string language) => _catalogs.GetOrAdd(language, Load);

    private IReadOnlyDictionary<string, string> Load(string language)
    {
        var suffix = $".Locales.{language}.json";
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        var flat = new Dictionary<string, string>(StringComparer.Ordinal);
        if (name is null)
        {
            return flat;
        }

        using var stream = assembly.GetManifestResourceStream(name)!;
        using var document = JsonDocument.Parse(stream);
        Flatten(document.RootElement, "", flat);
        return flat;
    }

    private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> into)
    {
        foreach (var property in element.EnumerateObject())
        {
            var key = prefix.Length == 0 ? property.Name : prefix + "." + property.Name;
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                Flatten(property.Value, key, into);
            }
            else if (property.Value.ValueKind == JsonValueKind.String)
            {
                into[key] = property.Value.GetString()!;
            }
        }
    }
}
