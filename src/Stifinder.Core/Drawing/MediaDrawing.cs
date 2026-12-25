using Stifinder.Core.Indexing;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Stifinder.Core.Drawing;

/// <summary>Length, size and a still picture, from the same place Windows' own Explorer has them. Nothing is played.</summary>
internal static class MediaDrawing
{
    public const int StillSide = 800;

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(4);

    public static DrawingReply Read(DrawingRequest request)
    {
        // Windows opens the file by its path to answer, so first it is certain that it is on this computer.
        using var file = SafeOpen.Read(request.Path);
        return ReadAsync(request).GetAwaiter().GetResult();
    }

    private static async Task<DrawingReply> ReadAsync(DrawingRequest request)
    {
        double[] numbers = [0, 0, 0];
        string[] texts = ["", ""];
        DrawnPixels? still = null;
        try
        {
            using var patience = new CancellationTokenSource(Longest);
            var file = await StorageFile.GetFileFromPathAsync(request.Path).AsTask(patience.Token).ConfigureAwait(false);
            if (request.Kind == DrawingKind.Video)
            {
                var video = await file.Properties.GetVideoPropertiesAsync().AsTask(patience.Token).ConfigureAwait(false);
                var isTurned = video.Orientation is VideoOrientation.Rotate90 or VideoOrientation.Rotate270;
                numbers = [video.Duration.TotalSeconds, isTurned ? video.Height : video.Width, isTurned ? video.Width : video.Height];
            }
            else
            {
                var music = await file.Properties.GetMusicPropertiesAsync().AsTask(patience.Token).ConfigureAwait(false);
                numbers[0] = music.Duration.TotalSeconds;
                texts = [music.Title ?? "", music.Artist ?? ""];
            }

            var mode = request.Kind == DrawingKind.Video ? ThumbnailMode.SingleItem : ThumbnailMode.MusicView;
            using var thumbnail = await file.GetThumbnailAsync(mode, StillSide).AsTask(patience.Token).ConfigureAwait(false);
            if (thumbnail is { Type: ThumbnailType.Image, Size: > 0 })
            {
                still = (await PictureDrawing.DrawAsync(thumbnail, request.Width, request.Height).ConfigureAwait(false)).Picture;
            }
        }
        catch (OperationCanceledException)
        {
            // Windows was too slow. What it did find out is still worth showing.
        }
#pragma warning disable CA1031 // The answers come from codecs that throw all kinds of things for a broken file.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        return new DrawingReply(DrawingStatus.Done) { Numbers = numbers, Texts = texts, Picture = still };
    }
}
