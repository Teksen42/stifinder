namespace Stifinder.Preview.Readers;

internal static class WebAddress
{
    /// <summary>
    /// The address when it is http or https, else null. A file can hold links to programs, network drives and
    /// scripts, and those are shown as plain text.
    /// </summary>
    public static string? Of(string? text) =>
        text is { Length: > 0 and < 2000 }
        && Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.Host.Length > 0
            ? uri.AbsoluteUri
            : null;
}
