using Any360Launcher.Core;
using NetVue.Host;

namespace Any360Launcher.App;

/// <summary>
/// The development host: Photino + Kestrel, modules loaded from ../plugins at
/// run time (whatever is built there), API reachable over HTTP for testing.
/// Releases are the NativeAOT editions under ../editions.
/// </summary>
internal class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        NetVueHost.Run(new NetVueHostOptions
        {
            Args = args,
            ConfigureServices = services => LauncherCore.AddServices(services, AppContext.BaseDirectory),
            ConfigureRoutes = LauncherCore.MapRoutes,
        });
    }
}
