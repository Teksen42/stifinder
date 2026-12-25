using CommunityToolkit.Mvvm.ComponentModel;
using Stifinder.App.Text;
using Stifinder.Core.Model;
using static Stifinder.Core.Text.Speech;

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
        Name = targetFolder ?? Say("Papirkurv", "Recycle Bin");
        Items = [.. items.Select(item => new TidyItemViewModel(item, OnItemChanged))];
    }

    public string Name { get; }

    public bool IsRecycle { get; }

    public IReadOnlyList<TidyItemViewModel> Items { get; }

    public string CountText => OnScreen.Files(Items.Count);

    [ObservableProperty]
    public partial bool IsOpen { get; set; } = true;

    public string SpokenName => IsRecycle ? Say($"Papirkurv, {CountText}", $"Recycle Bin, {CountText}") : Say($"Mappen {Name}, {CountText}", $"The folder {Name}, {CountText}");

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
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUndone), nameof(WhatText))]
    private partial TidyHistoryItem Item { get; set; } = item;

    public string JournalId => Item.JournalId;

    public string Root => Item.Root;

    public string FolderText => folderText;

    public string WhenText => OnScreen.When(Item.TimeUtc);

    public string WhatText =>
        Say($"{OnScreen.Files(Item.Moved)} flyttet", $"{OnScreen.Files(Item.Moved)} moved")
        + (Item.Recycled > 0 ? Say($", {OnScreen.Number(Item.Recycled)} i papirkurven", $", {OnScreen.Number(Item.Recycled)} in the Recycle Bin") : "")
        + (Item is { Undone: false, Uncertain: > 0 } ? Say(
            $", {OnScreen.Number(Item.Uncertain)} er måske ikke flyttet",
            $", {OnScreen.Number(Item.Uncertain)} may not have been moved") : "");

    public bool IsUndone => Item.Undone;

    public void Update(TidyHistoryItem newer) => Item = newer;

    /// <summary>What a screen reader says about the row.</summary>
    public override string ToString() => $"{FolderText}, {WhenText}, {WhatText}";
}

/// <summary>The line about a tidy-up that was stopped in the middle, for example by a power cut.</summary>
internal sealed record InterruptedTidyViewModel(string JournalId, string Root, string Text)
{
    /// <summary>What a screen reader says about the line.</summary>
    public override string ToString() => Text;
}
