using PoolScoreboard.Controller.ViewModels;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.Tests;

/// <summary>
/// The rule behind Choose Icon..., now that it is out of the open-file dialog: an image file of at most 1.5 MB becomes
/// the data URI state carries, with its mime type read from the extension.
/// <para>
/// Two failures this catches that clicking cannot. A mime that does not match the artwork is drawn as a broken image
/// on the overlay and stored under the wrong extension, and a uri that does not parse back is an icon the next launch
/// silently forgets — so every accepted file is read back through <see cref="EndCapIconData.TryParse"/> rather than only
/// compared as a string.
/// </para>
/// </summary>
public sealed class EndCapIconFileTests
{
    private static readonly byte[] Image = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    [Theory]
    [InlineData("logo.png", "image/png")]
    [InlineData("LOGO.PNG", "image/png")]
    [InlineData("team.jpg", "image/jpeg")]
    [InlineData("team.jpeg", "image/jpeg")]
    [InlineData("Country-flag.GIF", "image/gif")]
    [InlineData("badge.bmp", "image/bmp")]
    public void TheTypeComesFromTheExtensionsThePickerOffersInEitherCase(string fileName, string expectedMime)
    {
        var dataUri = EndCapIconFile.TryCreate(fileName, Image, out var refusal);

        Assert.Null(refusal);
        Assert.Equal($"data:{expectedMime};base64,{Convert.ToBase64String(Image)}", dataUri);

        // The same route the profile and the roster read icons back through: an icon that cannot parse is an icon
        // the next launch drops.
        Assert.True(EndCapIconData.TryParse(dataUri, out var mime, out var bytes), "the icon has to read back");
        Assert.Equal(expectedMime, mime);
        Assert.Equal(Image, bytes);
    }

    [Fact]
    public void AFileAtTheLimitIsUsedAndOneByteMoreIsRefused()
    {
        var atTheLimit = new byte[EndCapIconFile.MaxBytes];

        var accepted = EndCapIconFile.TryCreate("logo.png", atTheLimit, out var noRefusal);
        var refused = EndCapIconFile.TryCreate("logo.png", new byte[EndCapIconFile.MaxBytes + 1], out var refusal);

        Assert.NotNull(accepted);
        Assert.Null(noRefusal);

        Assert.Null(refused);
        Assert.Equal("Please choose an image smaller than 1.5 MB.", refusal);
    }

    [Fact]
    public void ATypeNoneOfThemNamesIsRefusedRatherThanStoredWhereItCannotBeReadBack()
    {
        // The profile keeps only image/* data URIs, so a file carried as application/octet-stream would draw all
        // evening and be gone after the next launch. Refusing says so at the moment of the pick instead.
        var dataUri = EndCapIconFile.TryCreate("capture.webp", Image, out var refusal);

        Assert.Null(dataUri);
        Assert.Equal("That file cannot be used: choose a PNG, JPEG, GIF or BMP image.", refusal);
    }
}
