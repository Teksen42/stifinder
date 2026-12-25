using System.Windows.Media;
using Stifinder.App.Platform;

namespace Stifinder.App.Tests;

public sealed class FileIconsTests
{
    private static readonly IconRequest Program = new(@"C:\findes-ikke\editor.exe", IconSubject.Program, 16);
    private readonly DrawingImage _picture = Frozen();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_icon_that_is_not_there_at_first_is_asked_for_again()
    {
        var attempts = 0;
        using var icons = new FileIcons(false, _ => ++attempts < 3 ? null : _picture);

        Assert.Same(_picture, await FindAsync(icons));

        Assert.Equal(3, attempts);
        Assert.Same(_picture, icons.TryGet(Program));
    }

    [Fact]
    public async Task It_gives_up_when_there_is_no_icon_to_have()
    {
        var attempts = 0;
        using var icons = new FileIcons(false, _ => { Interlocked.Increment(ref attempts); return null; });

        icons.Find(Program, () => true, _ => Assert.Fail("Der er intet ikon"));
        await Task.Delay(2500, Token);

        Assert.Equal(4, attempts);
        Assert.True(icons.IsIdle);
    }

    [Fact]
    public async Task One_that_fails_does_not_stop_the_others()
    {
        using var icons = new FileIcons(false, request => request.Path.Contains("editor", StringComparison.Ordinal) ? throw new IOException("i brug") : _picture);
        icons.Find(Program, () => true, _ => { });

        Assert.Same(_picture, await FindAsync(icons, new(@"C:\a.txt", IconSubject.File, 24)));
    }

    // At a lower priority the icons stayed away for up to 12 seconds while something else used all the cores.
    [Fact]
    public async Task Icons_do_not_wait_for_the_computer_to_have_nothing_else_to_do()
    {
        var priority = ThreadPriority.Lowest;
        using var icons = new FileIcons(false, _ => { priority = Thread.CurrentThread.Priority; return _picture; });

        await FindAsync(icons);

        Assert.Equal(ThreadPriority.Normal, priority);
    }

    private static Task<ImageSource> FindAsync(FileIcons icons, IconRequest? request = null)
    {
        var found = new TaskCompletionSource<ImageSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        icons.Find(request ?? Program, () => true, found.SetResult);
        return found.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
    }

    private static DrawingImage Frozen()
    {
        var picture = new DrawingImage();
        picture.Freeze();
        return picture;
    }
}
