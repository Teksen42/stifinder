using Stifinder.Core.Windows;

namespace Stifinder.Core.Tests.Windows;

/// <summary>
/// The real conversation with Windows, on files in the temp folder and without windows. Nothing here asks for the
/// Recycle Bin: the delete tests run without the recycle flags, which is the very case that has to be refused.
/// </summary>
public sealed class ShellFileOperationTests : IDisposable
{
    private const int SharingViolation = unchecked((int)0x80070020);
    private readonly TempFolder _temp = new();
    private readonly ShellFileOperation _shell = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Copies_files_and_folders()
    {
        var file = _temp.Write("en, to; æøå.txt", "abc");
        _temp.Write(@"mappe\dyb\b.txt", "b");
        var target = Directory.CreateDirectory(_temp.Combine("mål")).FullName;

        var result = _shell.Run(new(FileOperation.Copy, [file, _temp.Combine("mappe")], target, Silent: true));

        Assert.False(result.Cancelled);
        Assert.Equal("abc", File.ReadAllText(_temp.Combine(@"mål\en, to; æøå.txt")));
        Assert.Equal("b", File.ReadAllText(_temp.Combine(@"mål\mappe\dyb\b.txt")));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void A_copy_in_the_same_folder_gets_a_name_of_its_own()
    {
        var file = _temp.Write("a.txt", "abc");

        _shell.Run(new(FileOperation.Copy, [file], _temp.Path, Silent: true, KeepBoth: true));

        var copies = Directory.GetFiles(_temp.Path);
        Assert.Equal(2, copies.Length);
        Assert.All(copies, copy => Assert.Equal("abc", File.ReadAllText(copy)));
        Assert.All(copies, copy => Assert.EndsWith(".txt", copy, StringComparison.Ordinal));
    }

    [Fact]
    public void Moves_files()
    {
        var file = _temp.Write("a.txt", "abc");
        var target = Directory.CreateDirectory(_temp.Combine("mål")).FullName;

        _shell.Run(new(FileOperation.Move, [file], target, Silent: true));

        Assert.False(File.Exists(file));
        Assert.Equal("abc", File.ReadAllText(_temp.Combine(@"mål\a.txt")));
    }

    [Fact]
    public async Task Works_from_a_background_thread()
    {
        var file = _temp.Write("a.txt", "abc");
        var target = Directory.CreateDirectory(_temp.Combine("mål")).FullName;

        await Task.Run(() => _shell.Run(new(FileOperation.Copy, [file], target, Silent: true)), TestContext.Current.CancellationToken);

        Assert.True(File.Exists(_temp.Combine(@"mål\a.txt")));
    }

    /// <summary>
    /// The most important test here. Windows is told to delete for good, which is what it also does on its own for a
    /// drive without a bin. Our listener must see it coming and stop it before the file is touched.
    /// </summary>
    [Fact]
    public void A_permanent_delete_is_stopped_before_it_happens()
    {
        var file = _temp.Write("a.txt", "uerstattelig");
        _temp.Write(@"mappe\b.txt", "også");

        var result = ShellFileOperation.Run(new(FileOperation.Recycle, [file, _temp.Combine("mappe")], Silent: true), ShellFileOperation.DeleteForGoodInTests);

        Assert.Empty(result.Recycled);
        Assert.Equal("uerstattelig", File.ReadAllText(file));
        Assert.Equal("også", File.ReadAllText(_temp.Combine(@"mappe\b.txt")));
    }

    [Fact]
    public void Recycling_always_asks_for_the_bin_and_for_a_warning()
    {
        foreach (var silent in new[] { true, false })
        {
            var flags = ShellFileOperation.Flags(new(FileOperation.Recycle, ["x"], Silent: silent));

            Assert.True(flags.HasFlag(OperationFlags.RecycleOnDelete | OperationFlags.AllowUndo | OperationFlags.WantNukeWarning));
            Assert.True(flags.HasFlag(OperationFlags.NoConnectedElements));
            Assert.Equal(silent, flags.HasFlag(OperationFlags.Silent | OperationFlags.NoErrorUi | OperationFlags.EarlyFailure));
        }
    }

    [Fact]
    public void By_hand_windows_may_show_progress_errors_and_name_clashes()
    {
        var flags = ShellFileOperation.Flags(new(FileOperation.Copy, ["x"], "y"));

        Assert.Equal(OperationFlags.AddUndoRecord | OperationFlags.NoConfirmMakeFolder | OperationFlags.NoConnectedElements, flags);
    }

    [Fact]
    public void Long_paths_can_be_copied()
    {
        var deep = _temp.Path;
        while (deep.Length < 320)
        {
            deep = Path.Combine(deep, new string('m', 60));
        }

        Directory.CreateDirectory(deep);
        var file = Path.Combine(deep, "a.txt");
        File.WriteAllText(file, "langt nede");
        var target = Directory.CreateDirectory(_temp.Combine("mål")).FullName;

        _shell.Run(new(FileOperation.Copy, [file], target, Silent: true));
        _shell.Run(new(FileOperation.Copy, [_temp.Write("b.txt", "op")], deep, Silent: true));

        Assert.Equal("langt nede", File.ReadAllText(_temp.Combine(@"mål\a.txt")));
        Assert.Equal("op", File.ReadAllText(Path.Combine(deep, "b.txt")));
    }

    /// <summary>
    /// Windows' copying has its own numbers for its errors, so this must be the real one. The number goes along in the
    /// error, because others, such as the tidying, choose their own words from it.
    /// </summary>
    [Theory]
    [InlineData(nameof(FileOperation.Copy), false)]
    [InlineData(nameof(FileOperation.Move), false)]
    [InlineData(nameof(FileOperation.Copy), true)]
    [InlineData(nameof(FileOperation.Move), true)]
    public void A_file_open_in_another_program_is_said_to_be_open(string operation, bool inFolder)
    {
        var file = _temp.Write(@"mappe\åben.txt", "x");
        var target = Directory.CreateDirectory(_temp.Combine("mål")).FullName;
        var item = inFolder ? _temp.Combine("mappe") : file;
        using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

        var error = Assert.ThrowsAny<IOException>(() => _shell.Run(new(Enum.Parse<FileOperation>(operation), [item], target, Silent: true)));

        Assert.Equal(SharingViolation, error.HResult);
        Assert.Equal(inFolder ? "Noget i \"mappe\" er åbent i et andet program. Luk det, og prøv igen." : "\"åben.txt\" er åben i et andet program. Luk den, og prøv igen.", error.Message);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void An_item_that_is_gone_is_an_error_and_not_a_crash()
    {
        Assert.ThrowsAny<IOException>(() => _shell.Run(new(FileOperation.Copy, [_temp.Combine("væk.txt")], _temp.Path, Silent: true)));
    }
}
