using System.IO;

namespace Stifinder.Preview.Files;

/// <summary>Thrown instead of opening a file that is only in the cloud.</summary>
internal sealed class CloudOnlyException : IOException
{
    public CloudOnlyException()
        : base("Filen ligger kun i OneDrive.")
    {
    }
}
