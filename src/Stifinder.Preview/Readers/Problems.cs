using System.IO;

namespace Stifinder.Preview.Readers;

/// <summary>Something the user should be told in place of the preview. The message is in Danish and is shown as it is.</summary>
internal sealed class PreviewProblemException : Exception
{
    public PreviewProblemException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>A part of a file unpacks to more than we are willing to read.</summary>
internal sealed class LimitReachedException : IOException
{
    public LimitReachedException()
        : base("Grænsen er nået.")
    {
    }
}
