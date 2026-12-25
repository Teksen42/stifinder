using System.ComponentModel;
using System.Diagnostics;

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
            throw new InvalidOperationException("Stifinder åbner kun links til hjemmesider.");
        }

        try
        {
            using var browser = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Win32Exception e)
        {
            throw new IOException("Browseren kunne ikke åbnes. Prøv igen om lidt.", e);
        }
    }
}
