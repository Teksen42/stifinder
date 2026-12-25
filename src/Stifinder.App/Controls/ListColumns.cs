using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Stifinder.App.Controls;

/// <summary>The widths of the columns in the folder view, shared by the header and every row. The least useful ones go first when it gets narrow.</summary>
internal sealed partial class ListColumns : ObservableObject
{
    [ObservableProperty]
    public partial GridLength Modified { get; private set; } = new(150);

    [ObservableProperty]
    public partial GridLength Type { get; private set; } = new(130);

    [ObservableProperty]
    public partial GridLength Size { get; private set; } = new(96);

    public void Fit(double width)
    {
        Type = new GridLength(width >= 700 ? 130 : 0);
        Size = new GridLength(width >= 540 ? 96 : 0);
        Modified = new GridLength(width >= 420 ? 150 : 0);
    }
}
