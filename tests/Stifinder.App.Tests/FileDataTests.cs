using System.Windows;
using Stifinder.App.Platform;

namespace Stifinder.App.Tests;

/// <summary>The form Windows' own Explorer uses for files that are copied, cut and dragged.</summary>
public sealed class FileDataTests
{
    private static readonly string[] Paths = [@"C:\Æbler og pærer\ø.txt", @"C:\Kode"];

    [Fact]
    public void Copied_files_are_a_drop_list_with_the_effect_copy() => UiThread.Run(() =>
    {
        var data = FileData.Create(Paths, cut: false);

        Assert.Equal(Paths, (string[])data.GetData(DataFormats.FileDrop)!);
        Assert.Equal((int)(DragDropEffects.Copy | DragDropEffects.Link), Effect(data));
        Assert.False(FileData.IsCut(data));
        return Task.CompletedTask;
    });

    [Fact]
    public void Cut_files_are_marked_as_a_move() => UiThread.Run(() =>
    {
        var data = FileData.Create(Paths, cut: true);

        Assert.Equal((int)DragDropEffects.Move, Effect(data));
        Assert.True(FileData.IsCut(data));
        Assert.Equal(Paths, FileData.Paths(data));
        return Task.CompletedTask;
    });

    [Fact]
    public void Something_that_is_not_files_is_nothing() => UiThread.Run(() =>
    {
        Assert.Empty(FileData.Paths(new DataObject("bare tekst")));
        return Task.CompletedTask;
    });

    private static int Effect(IDataObject data)
    {
        var stream = (MemoryStream)data.GetData("Preferred DropEffect")!;
        return BitConverter.ToInt32(stream.ToArray());
    }
}
