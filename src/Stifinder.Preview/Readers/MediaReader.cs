using System.Text;
using System.Windows.Media.Imaging;
using Stifinder.Core.Drawing;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Readers;

/// <param name="Still">A frame from the video or the cover of the album.</param>
internal sealed record MediaFacts(TimeSpan? Duration, int Width, int Height, string? Title, string? Artist, BitmapSource? Still)
{
    public static MediaFacts None { get; } = new(null, 0, 0, null, null, null);
}

/// <summary>Length, size and a still picture, read in a process of its own (see <see cref="DrawingHost"/>). Nothing is played.</summary>
internal static class MediaReader
{
    /// <returns>
    /// Null when the file stopped the process that read it, or kept it busy. Playing happens in the window's own process,
    /// so such a file is not to be played.
    /// </returns>
    /// <exception cref="CloudOnlyException">OneDrive freed up the space in the meantime.</exception>
    public static async Task<MediaFacts?> ReadAsync(DrawingHost drawing, string path, bool isVideo, CancellationToken cancellationToken)
    {
        try
        {
            return await drawing.ReadMediaAsync(
                path,
                isVideo,
                media => new MediaFacts(media.Duration, media.Width, media.Height, Cleaned(media.Title), Cleaned(media.Artist), media.Still is { } still ? PictureReader.ToImage(still) : null),
                cancellationToken).ConfigureAwait(false);
        }
        catch (DrawingException e)
        {
            return e.Problem switch
            {
                DrawingProblem.CloudOnly => throw new CloudOnlyException(),
                DrawingProblem.TookTooLong or DrawingProblem.Broken => null,
                _ => MediaFacts.None,
            };
        }
    }

    /// <summary>
    /// Playlists are text with addresses in, and the player follows them even when the file is called .mp3.
    /// Real sound and video is never text.
    /// </summary>
    public static bool IsPlayable(ReadOnlySpan<byte> start) => !start.IsEmpty && TextDecoder.Decode(start) is null or "";

    private static string? Cleaned(string? text)
    {
        var clean = new StringBuilder();
        foreach (var letter in text ?? "")
        {
            clean.Append(char.IsControl(letter) ? ' ' : letter);
        }

        return clean.ToString().Trim() is { Length: > 0 } result ? ForScreen.Name(result) : null;
    }
}
