using System.IO;
using System.Text;
using System.Windows.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Stifinder.Preview.Readers;

/// <param name="Still">A frame from the video or the cover of the album.</param>
internal sealed record MediaFacts(TimeSpan? Duration, int Width, int Height, string? Title, string? Artist, BitmapSource? Still);

/// <summary>Length, size and a still picture, from the same place Windows' own Explorer has them. Nothing is played.</summary>
internal static class MediaReader
{
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(4);

    /// <summary>The file must be on this computer: Windows opens it to answer.</summary>
    public static async Task<MediaFacts> ReadAsync(string path, bool isVideo, CancellationToken cancellationToken)
    {
        TimeSpan? duration = null;
        int width = 0, height = 0;
        string? title = null, artist = null;
        BitmapSource? still = null;
        try
        {
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            patience.CancelAfter(Longest);
            var file = await StorageFile.GetFileFromPathAsync(path).AsTask(patience.Token).ConfigureAwait(false);
            if (isVideo)
            {
                var video = await file.Properties.GetVideoPropertiesAsync().AsTask(patience.Token).ConfigureAwait(false);
                duration = video.Duration;
                var isTurned = video.Orientation is VideoOrientation.Rotate90 or VideoOrientation.Rotate270;
                (width, height) = isTurned ? ((int)video.Height, (int)video.Width) : ((int)video.Width, (int)video.Height);
            }
            else
            {
                var music = await file.Properties.GetMusicPropertiesAsync().AsTask(patience.Token).ConfigureAwait(false);
                duration = music.Duration;
                (title, artist) = (Cleaned(music.Title), Cleaned(music.Artist));
            }

            still = await StillAsync(file, isVideo, patience.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Windows was too slow. The file can still be played.
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The answers come from codecs that throw all kinds of things for a broken file.
        }

        return new MediaFacts(duration > TimeSpan.Zero ? duration : null, width, height, title, artist, still);
    }

    /// <summary>
    /// Playlists are text with addresses in, and the player follows them even when the file is called .mp3.
    /// Real sound and video is never text.
    /// </summary>
    public static bool IsPlayable(ReadOnlySpan<byte> start) => !start.IsEmpty && TextDecoder.Decode(start) is null or "";

    private static async Task<BitmapSource?> StillAsync(StorageFile file, bool isVideo, CancellationToken cancellationToken)
    {
        using var thumbnail = await file.GetThumbnailAsync(isVideo ? ThumbnailMode.SingleItem : ThumbnailMode.MusicView, 800).AsTask(cancellationToken).ConfigureAwait(false);
        if (thumbnail is not { Type: ThumbnailType.Image, Size: > 0 })
        {
            return null;
        }

        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.StreamSource = thumbnail.AsStreamForRead();
        picture.EndInit();
        picture.Freeze();
        return picture;
    }

    private static string? Cleaned(string? text)
    {
        var clean = new StringBuilder();
        foreach (var letter in text ?? "")
        {
            clean.Append(char.IsControl(letter) ? ' ' : letter);
        }

        return clean.ToString().Trim() is { Length: > 0 } result ? result[..Math.Min(result.Length, 200)] : null;
    }
}
