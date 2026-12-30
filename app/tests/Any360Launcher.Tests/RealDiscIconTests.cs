using Any360Launcher.Core;
using Store;

namespace Any360Launcher.Tests;

/// <summary>The title icon read from each disc image of this machine, the way an activation reads it: default.xex out of the image, its SPA's title image into icons/title.png.</summary>
public sealed class RealDiscIconTests
{
    private const string IsoFolder = "M:/ISO";

    public static TheoryData<string> Images()
    {
        var data = new TheoryData<string>();
        if (Directory.Exists(IsoFolder))
        {
            foreach (var path in Directory.EnumerateFiles(IsoFolder, "*.iso").Order())
            {
                data.Add(Path.GetFileName(path));
            }
        }
        else
        {
            data.Add("");
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Images))]
    public void Every_disc_gives_its_title_icon(string name)
    {
        if (name.Length == 0)
        {
            return; // not this machine
        }

        var folder = TestEnvironment.NewFolder("disc-icon");
        var xex = Path.Combine(folder, "default.xex");
        using (var image = XdvdfsImage.Open(Path.Combine(IsoFolder, name)))
        {
            var entry = image.Find("default.xex") ?? image.Files.First(f => string.Equals(f.Path, "default.xex", StringComparison.OrdinalIgnoreCase));
            using var file = File.Create(xex);
            image.CopyTo(entry, file);
        }

        var (title, _) = SpaExtractor.Extract(xex, Path.Combine(folder, "meta"));

        Assert.Equal(GameManifest.TitleIconPath, title.Icon);
        var png = File.ReadAllBytes(Path.Combine(folder, "meta", "icons", "title.png"));
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
    }
}
