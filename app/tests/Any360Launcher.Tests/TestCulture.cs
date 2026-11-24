using System.Globalization;
using System.Runtime.CompilerServices;

namespace Any360Launcher.Tests;

/// <summary>
/// The tests read the launcher's messages in French (their expectations were written in it): the system language
/// Localization falls back to is French for every test, whatever the machine's.
/// </summary>
internal static class TestCulture
{
    [ModuleInitializer]
    internal static void French()
    {
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-FR");
    }
}
