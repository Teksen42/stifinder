using Stifinder.Preview.Files;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Content;

/// <summary>Where the session puts what it finds. Called on the thread that called <see cref="PreviewSession.ShowAsync"/>.</summary>
internal interface IPreviewScreen
{
    void ShowNothing();

    /// <summary>There is nothing to show about the file, and this is why.</summary>
    void ShowMessage(string message);

    /// <summary>The content takes long enough to notice, so the name and facts are shown meanwhile.</summary>
    void ShowWaiting(PreviewItem item);

    void Show(PreviewItem item, PreviewContent content);
}

/// <param name="Debounce">How long the selection has to rest before anything is read.</param>
/// <param name="Patience">How long the file before may stay on screen while the next is read.</param>
/// <param name="Longest">When to give up.</param>
internal sealed record PreviewSessionTiming(TimeSpan Debounce, TimeSpan Patience, TimeSpan Longest)
{
    public static PreviewSessionTiming Usual { get; } = new(TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(220), TimeSpan.FromSeconds(20));
}

/// <summary>
/// Shows one file at a time: waits until the selection rests, reads off the UI thread, and drops everything about a
/// file the moment another is chosen. Call it from one thread only.
/// </summary>
internal sealed class PreviewSession(
    IPreviewFiles files,
    Func<PreviewItem, CancellationToken, Task<PreviewContent>> load,
    IPreviewScreen screen,
    PreviewSessionTiming timing)
{
    private CancellationTokenSource? _current;

    /// <summary>Drops what is being read, and leaves the screen as it is.</summary>
    public void Stop() => Interlocked.Exchange(ref _current, null)?.Cancel();

    /// <summary>Completes when the file is on screen or another has taken its place. Never throws.</summary>
    public async Task ShowAsync(string? path)
    {
        var mine = new CancellationTokenSource();
        var token = mine.Token;
        Interlocked.Exchange(ref _current, mine)?.Cancel();
        if (string.IsNullOrEmpty(path))
        {
            screen.ShowNothing();
            return;
        }

        try
        {
            await Task.Delay(timing.Debounce, token);

            // Even asking for the size can take seconds on a network drive that is asleep.
            var looking = Task.Run(() => files.Look(path), token);
            if (await Task.WhenAny(looking, Task.Delay(timing.Patience, token)) != looking)
            {
                token.ThrowIfCancellationRequested();
                screen.ShowMessage(Say("Venter på drevet …", "Waiting for the drive …"));
            }

            var item = await looking.WaitAsync(timing.Longest, token);
            if (item is null)
            {
                screen.ShowMessage(PreviewLoader.MissingMessage);
                return;
            }

            // Not all reading can be cancelled. It is then left to finish by itself, and its answer is thrown away.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(timing.Longest);
            var loading = Task.Run(() => load(item, limit.Token), token);
            if (await Task.WhenAny(loading, Task.Delay(timing.Patience, token)) != loading)
            {
                token.ThrowIfCancellationRequested();
                screen.ShowWaiting(item);
            }

            PreviewContent content;
            try
            {
                content = await loading.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                content = new IconContent(Say("Det tager for lang tid at vise filen her.", "It takes too long to show the file here."));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                content = new IconContent(Say("Filen kan ikke vises her. Åbn den for at se den.", "The file cannot be shown here. Open it to see it."));
            }

            token.ThrowIfCancellationRequested();
            screen.Show(item, content);
        }
        catch (OperationCanceledException)
        {
            // Another file was chosen.
        }
        catch (TimeoutException)
        {
            if (!token.IsCancellationRequested)
            {
                screen.ShowMessage(Say("Drevet svarer ikke.", "The drive does not answer."));
            }
        }
    }
}
