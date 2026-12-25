using Stifinder.Core.Model;
using Stifinder.Fixtures;
using Stifinder.Safety.Tests.Subjects;
using Stifinder.Safety.Tests.Support;

namespace Stifinder.Safety.Tests.Tidy;

/// <summary>
/// The other tests use moves that are known to be right. These use the program's own, in the sandbox. The real
/// Recycle Bin is never used.
/// </summary>
public sealed class RealMovesTests : TidyTest
{
    [Theory]
    [InlineData("rapport.pdf")]
    [InlineData("RAPPORT.PDF")]
    public void A_move_to_a_taken_name_is_an_error(string taken)
    {
        var from = Box.Write("rapport.pdf", "ny");
        Box.Write($"{Target}\\{taken}", "gammel");

        Assert.ThrowsAny<IOException>(() => Subject.Current.Move(from, Box.In($"{Target}\\rapport.pdf")));
    }

    [Fact]
    public void A_move_to_a_taken_name_changes_nothing()
    {
        var from = Box.Write("rapport.pdf", "ny");
        Box.Write($"{Target}\\rapport.pdf", "gammel");
        var before = Tree.Of(Box.Root);

        Record.Exception(() => Subject.Current.Move(from, Box.In($"{Target}\\rapport.pdf")));

        Assert.Equal(before, Tree.Of(Box.Root));
    }

    [Fact]
    public void A_move_to_the_name_of_a_folder_changes_nothing()
    {
        var from = Box.Write("bilag", "en fil");
        Box.Write($"{Target}\\bilag\\inde.txt", "i mappen");
        var before = Tree.Of(Box.Root);

        Record.Exception(() => Subject.Current.Move(from, Box.In($"{Target}\\bilag")));

        Assert.Equal(before, Tree.Of(Box.Root));
    }

    [Fact]
    public void A_file_another_program_has_open_stays_when_it_is_moved()
    {
        var from = Box.Write("rapport.pdf", "ny");
        Directory.CreateDirectory(Box.In(Target));
        using (new FileStream(from, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Record.Exception(() => Subject.Current.Move(from, Box.In($"{Target}\\rapport.pdf")));
        }

        Assert.Equal(["rapport.pdf"], Tree.Of(Box.Root).Keys);
    }

    [Theory]
    [InlineData(41)]
    [InlineData(42)]
    public async Task A_tidy_up_with_the_programs_own_moves_can_be_undone(int seed)
    {
        RandomTree.Fill(Box.Root, seed, 30);
        var before = Tree.Of(Box.Root);
        var service = Subject.Current.Tidy(Box.Data, new RealMoves(), new RecordingAssistant { IsReady = false }, Box.UserProfile);

        var outcome = await service.ExecuteAsync(Box.Root, [.. RandomItems(seed).Where(item => item.Action == TidyAction.Move)], cancellationToken: Token);
        var tidied = Tree.Contents(Box.Root);
        await service.UndoAsync(outcome.JournalId, Token);

        Assert.True(outcome.Moved > 0);
        Assert.Equal(before.Values.Order(StringComparer.Ordinal), tidied);
        Assert.Equal(before, Tree.Of(Box.Root));
    }

    private sealed class RealMoves : IFileOperations
    {
        public void Move(string source, string destination) => Subject.Current.Move(source, destination);

        public void Recycle(string path) => throw new NotSupportedException("The tests never use the real Recycle Bin.");
    }
}
