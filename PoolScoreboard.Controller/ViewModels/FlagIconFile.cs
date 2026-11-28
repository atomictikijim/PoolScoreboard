using System.IO;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.ViewModels;

/// <summary>
/// What <c>Choose Flag...</c> does with the bundled flag the operator picked, kept out of the picker dialog so the route
/// can be tested rather than clicked: the SVG behind that flag becomes the same kind of data URI an icon file does, with
/// its type fixed at <c>image/svg+xml</c> because the flags ship as SVG and nothing else.
/// </summary>
public static class FlagIconFile
{
    /// <summary>What the bundled flags are; there is no per-file mapping to get wrong here.</summary>
    public const string Mime = "image/svg+xml";

    /// <summary>
    /// The data URI for the SVG at <paramref name="packUri"/>, read through <paramref name="open"/> — the app hands it
    /// <c>Application.GetResourceStream</c>, a test a dictionary of streams. A missing resource throws: it is a
    /// packaging bug, not something the operator can fix by choosing another flag, and silently leaving the end cap
    /// bare would look like the pick had worked.
    /// </summary>
    public static string FromBundle(Uri packUri, Func<Uri, Stream?> open)
    {
        using var stream = open(packUri)
            ?? throw new InvalidOperationException($"Bundled flag resource not found: {packUri}");

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return EndCapIconData.ToDataUri(Mime, memory.ToArray());
    }
}
