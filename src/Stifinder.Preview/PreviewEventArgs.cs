using System.Windows;

namespace Stifinder.Preview;

/// <summary>The user wants to open the file that is shown. The pane never opens anything itself.</summary>
public sealed class OpenRequestedEventArgs(RoutedEvent routedEvent, string path) : RoutedEventArgs(routedEvent)
{
    public string Path { get; } = path;
}

/// <summary>
/// The user clicked a web address in a document. When nobody sets <see cref="RoutedEventArgs.Handled"/>, the pane
/// opens it in the user's browser.
/// </summary>
public sealed class LinkRequestedEventArgs(RoutedEvent routedEvent, Uri address) : RoutedEventArgs(routedEvent)
{
    /// <summary>Always http or https.</summary>
    public Uri Address { get; } = address;
}
