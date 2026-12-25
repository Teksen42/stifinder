using System.IO;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Files;

/// <summary>Thrown instead of opening a file that is only in the cloud.</summary>
internal sealed class CloudOnlyException : IOException
{
    public CloudOnlyException()
        : base(Say("Filen ligger kun i OneDrive.", "The file is only in OneDrive."))
    {
    }
}
