using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Stifinder.App.ViewModels;

namespace Stifinder.App.Views;

internal sealed partial class TidyView : UserControl
{
    public TidyView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is TidyViewModel old)
            {
                old.PropertyChanged -= OnChanged;
            }

            if (e.NewValue is TidyViewModel tidy)
            {
                tidy.PropertyChanged += OnChanged;
            }
        };
    }

    /// <summary>
    /// The button that was pressed goes away when the work is done, and the window itself is left with the keyboard. Whoever
    /// uses Tab gets to what came instead, such as Fortryd, and does not have to start from the title bar.
    /// </summary>
    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TidyViewModel.IsPlanning) or nameof(TidyViewModel.OutcomeText))
        {
            Dispatcher.InvokeAsync(
                () =>
                {
                    if (IsVisible && Keyboard.FocusedElement is null or Window)
                    {
                        MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                    }
                },
                DispatcherPriority.Input);
        }
    }
}
