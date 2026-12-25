using CommunityToolkit.Mvvm.ComponentModel;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.ViewModels;

internal sealed partial class SearchHitViewModel : ObservableObject
{
    public SearchHitViewModel(SearchHit hit, string folderText)
    {
        Hit = hit;
        FolderText = folderText;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Path), nameof(Name), nameof(ShownName), nameof(IsDisguised), nameof(NameHighlights))]
    [NotifyPropertyChangedFor(nameof(DateText), nameof(DateInFull), nameof(HasSnippet), nameof(SpokenName))]
    public partial SearchHit Hit { get; private set; }

    /// <summary>True for the hit the arrows stand on. The keyboard focus stays in the search field.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    public long Id => Hit.Entry.Id;

    public string Path => Hit.Entry.Path;

    public string Name => Hit.Entry.Name;

    /// <summary>A program with a name that looks like a document. It is told in the row, before anybody opens it.</summary>
    public bool IsDisguised => !IsFolder && DisguisedProgram.Is(Name);

    /// <summary>The name without characters and long rows of spaces that hide how it ends.</summary>
    public string ShownName => IsDisguised ? DisguisedProgram.PlainName(Name) : Name;

    public IReadOnlyList<TextSpan> NameHighlights => ShownName == Name ? Hit.NameHighlights : [];

    public bool IsFolder => Hit.Entry.IsFolder;

    public string FolderText { get; }

    public string DateText => OnScreen.When(Hit.Entry.ModifiedUtc);

    public string DateInFull => OnScreen.WhenInFull(Hit.Entry.ModifiedUtc);

    public bool HasSnippet => !string.IsNullOrWhiteSpace(Hit.Snippet);

    /// <summary>What a screen reader says about the row.</summary>
    public string SpokenName => Say(
        $"{ShownName}, {(IsDisguised ? "er et program og ikke et dokument, " : "")}i {FolderText}, {DateText}. {Hit.Reason}",
        $"{ShownName}, {(IsDisguised ? "is a program and not a document, " : "")}in {FolderText}, {DateText}. {Hit.Reason}");

    public void Update(SearchHit hit)
    {
        if (!Hit.Equals(hit))
        {
            Hit = hit;
        }
    }
}
