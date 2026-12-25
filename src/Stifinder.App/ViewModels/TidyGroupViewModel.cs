using CommunityToolkit.Mvvm.ComponentModel;
using Stifinder.App.Text;
using Stifinder.Core.Model;

namespace Stifinder.App.ViewModels;

/// <summary>The files that go to the same folder, with one check box for all of them.</summary>
internal sealed partial class TidyGroupViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Action _folded;
    private bool _isSettingAll;

    public TidyGroupViewModel(string? targetFolder, IEnumerable<TidyItem> items, Action changed, Action folded)
    {
        _changed = changed;
        _folded = folded;
        IsRecycle = targetFolder is null;
        Name = targetFolder ?? "Papirkurv";
        Items = [.. items.Select(item => new TidyItemViewModel(item, OnItemChanged))];
    }

    public string Name { get; }

    public bool IsRecycle { get; }

    public IReadOnlyList<TidyItemViewModel> Items { get; }

    public string CountText => Danish.Files(Items.Count);

    [ObservableProperty]
    public partial bool IsOpen { get; set; } = true;

    public string SpokenName => IsRecycle ? $"Papirkurv, {CountText}" : $"Mappen {Name}, {CountText}";

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => SpokenName;

    /// <summary>Null when some, but not all, are chosen. A click then chooses all.</summary>
    public bool? IsSelected
    {
        get
        {
            var chosen = Items.Count(item => item.IsSelected);
            return chosen == 0 ? false : chosen == Items.Count ? true : null;
        }

        set
        {
            _isSettingAll = true;
            foreach (var item in Items)
            {
                item.IsSelected = value ?? true;
            }

            _isSettingAll = false;
            OnItemChanged();
        }
    }

    partial void OnIsOpenChanged(bool value) => _folded();

    private void OnItemChanged()
    {
        if (!_isSettingAll)
        {
            OnPropertyChanged(nameof(IsSelected));
            _changed();
        }
    }
}

internal sealed partial class TidyItemViewModel(TidyItem item, Action changed) : ObservableObject
{
    public TidyItem Item => item;

    public string Path => item.SourcePath;

    public string Name => System.IO.Path.GetFileName(item.SourcePath);

    public string Reason => item.Reason;

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => $"{Name}, {Reason}";

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = item.SelectedByDefault;

    partial void OnIsSelectedChanged(bool value) => changed();
}

internal sealed partial class TidyHistoryViewModel(TidyHistoryItem item, string folderText) : ObservableObject
{
    public string JournalId => item.JournalId;

    public string Root => item.Root;

    public string FolderText => folderText;

    public string WhenText => Danish.When(item.TimeUtc);

    public string WhatText => item.Recycled > 0
        ? $"{Danish.Files(item.Moved)} flyttet, {Danish.Number(item.Recycled)} i papirkurven"
        : $"{Danish.Files(item.Moved)} flyttet";

    [ObservableProperty]
    public partial bool IsUndone { get; private set; } = item.Undone;

    public void Update(TidyHistoryItem newer) => IsUndone = newer.Undone;

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => $"{FolderText}, {WhenText}, {WhatText}";
}
