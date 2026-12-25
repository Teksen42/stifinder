using CommunityToolkit.Mvvm.ComponentModel;
using Stifinder.App.Files;
using Stifinder.App.Text;

namespace Stifinder.App.ViewModels;

internal sealed partial class FolderItemViewModel(FolderItem item, bool isCut) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DateText), nameof(DateInFull), nameof(SizeText), nameof(SpokenName), nameof(IsFaded))]
    public partial FolderItem Item { get; private set; } = item;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFaded))]
    public partial bool IsCut { get; set; } = isCut;

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string NewName { get; set; } = "";

    /// <summary>True while files are dragged over the folder.</summary>
    [ObservableProperty]
    public partial bool IsDropTarget { get; set; }

    public string Path => Item.Path;

    public string Name => Item.Name;

    public bool IsFolder => Item.IsFolder;

    public bool IsCloudOnly => Item.IsCloudOnly;

    public bool IsFaded => IsCut || Item.IsHidden;

    public string DateText => Danish.When(Item.ModifiedUtc);

    public string DateInFull => Danish.WhenInFull(Item.ModifiedUtc);

    public string TypeText => Item.TypeText;

    public string SizeText => Item.IsFolder ? "" : Danish.Size(Item.Size);

    public string SpokenName => (Item.IsFolder ? $"{Name}, mappe" : $"{Name}, {TypeText}, {SizeText}, ændret {DateText}") + (IsCloudOnly ? ", ligger kun i skyen" : "");

    public void Update(FolderItem newer)
    {
        if (Item != newer)
        {
            Item = newer;
        }
    }
}
