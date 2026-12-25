using System.Windows;

namespace Stifinder.Preview;

/// <summary>
/// The user clicked a web address in a document. When nobody sets <see cref="RoutedEventArgs.Handled"/>, the pane
/// opens it in the user's browser.
/// </summary>
public sealed class LinkRequestedEventArgs(RoutedEvent routedEvent, Uri address) : RoutedEventArgs(routedEvent)
{
    /// <summary>Always http or https.</summary>
    public Uri Address { get; } = address;
}
