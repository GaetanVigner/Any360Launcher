using Any360Launcher.Core;
using NetVue.Engine;
using NetVue.Host.Tauri;

namespace Any360Launcher.Standalone;

/// <summary>
/// The edition's entry point (a NativeAOT library has no Main): the launcher
/// core's services and routes. Which modules exist is decided by the
/// NetVuePlugin items in the project, not here.
/// </summary>
internal static class TauriApp
{
    [NetVueTauriApp]
    internal static NetVueEngineOptions Configure() => new()
    {
        // The folder the shell passed to netvue_start (games/ for a standalone edition).
        ConfigureServices = services =>
        {
            // Games install next to the launcher by default (GameFolders), as Steam's steamapps.
            GameFolders.UseAppFolder(() => NetVueTauriHost.Engine?.Options.ContentRoot ?? AppContext.BaseDirectory);
            LauncherCore.AddServices(services, () => NetVueTauriHost.Engine?.Options.ContentRoot ?? AppContext.BaseDirectory);
        },
        ConfigureRoutes = LauncherCore.MapRoutes,
    };
}
