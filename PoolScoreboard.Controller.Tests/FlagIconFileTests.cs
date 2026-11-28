using System.IO;
using System.IO.Packaging;
using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The route behind Choose Flag..., now that it is out of the picker: the bundle's SVG at the picked flag's own
/// <c>pack://</c> URI becomes the data URI state carries, always as <c>image/svg+xml</c>.
/// <para>
/// The loader is passed in, which is the whole point of the extraction — the app hands it
/// <c>Application.GetResourceStream</c> and a test hands it a dictionary, so what is read, and what happens when the
/// resource is not there at all, can be checked without a window.
/// </para>
/// </summary>
public sealed class FlagIconFileTests
{
    private static readonly byte[] Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"8\" height=\"8\"/></svg>"u8.ToArray();

    [Fact]
    public void ThePickedFlagsSvgBecomesAnSvgDataUri()
    {
        var packUri = PackUri("ie.svg");
        Uri? asked = null;

        var dataUri = FlagIconFile.FromBundle(packUri, uri =>
        {
            asked = uri;
            return new MemoryStream(Svg);
        });

        // The flag that was picked is the resource that was read.
        Assert.Equal(packUri, asked);
        Assert.Equal($"data:image/svg+xml;base64,{Convert.ToBase64String(Svg)}", dataUri);

        // What the profile reads back: an icon that does not parse is one the next launch drops.
        Assert.True(EndCapIconData.TryParse(dataUri, out var mime, out var bytes), "the flag has to read back");
        Assert.Equal("image/svg+xml", mime);
        Assert.Equal(Svg, bytes);
    }

    [Fact]
    public void AMissingResourceIsSaidOutLoudRatherThanLeavingTheEndCapBare()
    {
        var packUri = PackUri("zz.svg");

        var thrown = Assert.Throws<InvalidOperationException>(() => FlagIconFile.FromBundle(packUri, _ => null));

        Assert.Contains("zz.svg", thrown.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A bundled flag's own URI. Reading the scheme's name is what registers WPF's <c>pack:</c> parser — in the app
    /// that happens when WPF starts, and in a test process <c>new Uri("pack://…")</c> otherwise throws "Invalid URI:
    /// Invalid port specified" before the code under test is reached.
    /// </summary>
    private static Uri PackUri(string fileName)
    {
        _ = PackUriHelper.UriSchemePack;
        return new Uri($"pack://application:,,,/Assets/Flags/{fileName}");
    }
}
