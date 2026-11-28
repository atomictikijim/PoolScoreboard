using System.Diagnostics.CodeAnalysis;
using System.IO;
using PoolScoreboard.Core.Persistence;

namespace PoolScoreboard.Controller.ViewModels;

/// <summary>
/// What <c>Choose Icon...</c> does with the file the operator picked, kept out of the open-file dialog so the rule can
/// be tested rather than clicked: an image of at most 1.5 MB becomes the data URI the side, the profile and the
/// overlay's icon route all carry, with the mime type taken from the file's own extension.
/// </summary>
public static class EndCapIconFile
{
    /// <summary>
    /// The largest file that becomes an icon. The artwork travels in state snapshot copies and is written beside the
    /// profile for every player who has one, so a photograph is a cost paid on every save rather than once.
    /// </summary>
    public const int MaxBytes = 1_500_000;

    /// <summary>
    /// The data URI for <paramref name="bytes"/>, its type read from <paramref name="fileName"/> — or null with what to
    /// tell the operator in <paramref name="refusal"/>: too big to carry, or a type this app cannot name.
    /// </summary>
    public static string? TryCreate(string fileName, byte[] bytes, [NotNullWhen(false)] out string? refusal)
    {
        if (bytes.Length > MaxBytes)
        {
            refusal = "Please choose an image smaller than 1.5 MB.";
            return null;
        }

        // A type this app cannot name is refused rather than carried as generic bytes: the data URI is parsed back by
        // EndCapIconData when the profile is read, and it keeps only `image/*` — so an `application/octet-stream` icon
        // would draw all evening and be gone after the next launch. Better to say so now.
        if (MimeFor(fileName) is not { } mime)
        {
            refusal = "That file cannot be used: choose a PNG, JPEG, GIF or BMP image.";
            return null;
        }

        refusal = null;
        return EndCapIconData.ToDataUri(mime, bytes);
    }

    /// <summary>
    /// The types the picker's filter offers, by extension. Case is ignored because a Windows filename carries whatever
    /// the camera or the browser wrote; anything else answers null, because this app never decodes the image — it can
    /// only carry it under a type it knows, and one it guesses wrong is artwork the overlay cannot use.
    /// </summary>
    private static string? MimeFor(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            _ => null
        };
}
