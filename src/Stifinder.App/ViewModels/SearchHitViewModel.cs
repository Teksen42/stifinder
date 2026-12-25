using CommunityToolkit.Mvvm.ComponentModel;
using Stifinder.App.Text;
using Stifinder.Core.Model;

namespace Stifinder.App.ViewModels;

internal sealed partial class SearchHitViewModel : ObservableObject
{
    public SearchHitViewModel(SearchHit hit, string folderText)
    {
        Hit = hit;
        FolderText = folderText;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DateText), nameof(DateInFull), nameof(HasSnippet), nameof(SpokenName))]
    public partial SearchHit Hit { get; private set; }

    /// <summary>True for the hit the arrows stand on. The keyboard focus stays in the search field.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    public long Id => Hit.Entry.Id;

    public string Path => Hit.Entry.Path;

    public string Name => Hit.Entry.Name;

    public bool IsFolder => Hit.Entry.IsFolder;

    public string FolderText { get; }

    public string DateText => Danish.When(Hit.Entry.ModifiedUtc);

    public string DateInFull => Danish.WhenInFull(Hit.Entry.ModifiedUtc);

    public bool HasSnippet => !string.IsNullOrWhiteSpace(Hit.Snippet);

    /// <summary>What a screen reader says about the row.</summary>
    public string SpokenName => $"{Name}, i {FolderText}, {DateText}. {Hit.Reason}";

    public void Update(SearchHit hit)
    {
        if (!Hit.Equals(hit))
        {
            Hit = hit;
        }
    }
}
