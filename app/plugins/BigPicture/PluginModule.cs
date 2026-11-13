using Microsoft.Extensions.DependencyInjection;

namespace BigPicture;

/// <summary>
/// The controller / TV mode. Everything is in its client bundle (a full-screen
/// route and the "Big Picture" button in the title bar); the module exists so
/// an edition includes or leaves out Big Picture like any other feature.
/// </summary>
public sealed class PluginModule : IAppModule
{
    public string Name => "BigPicture";

    public string ClientEntryScript => "index.js";

    public IReadOnlyList<ModuleRoute> GetRoutes() => [new ModuleRoute("/bigpicture", "BigPictureView", "bigpicture")];

    public void ConfigureServices(IServiceCollection services) { }
}
