using System.ComponentModel;
using System.Diagnostics;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.App.Platform;

/// <summary>Opens web pages in the user's own browser.</summary>
internal static class Browser
{
    /// <summary>Only http and https: anything else could start a program.</summary>
    public static bool CanOpen(Uri address) => address.IsAbsoluteUri && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);

    public static void Open(Uri address)
    {
        if (!CanOpen(address))
        {
            throw new InvalidOperationException(Say("Stifinder åbner kun links til hjemmesider.", "Stifinder only opens links to websites."));
        }

        try
        {
            using var browser = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception e)
        {
            throw new IOException(Say("Browseren kunne ikke åbnes. Prøv igen om lidt.", "The browser could not be opened. Try again in a moment."), e);
        }
    }
}
