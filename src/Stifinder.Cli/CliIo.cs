using System.Text;

namespace Stifinder.Cli;

/// <summary>Where the program reads and writes. Answers go to <paramref name="Out"/>; progress, questions and errors to <paramref name="Error"/>.</summary>
/// <param name="InputIsTyped">False when another program or a file feeds the input. A yes only counts when it is typed.</param>
/// <param name="ErrorIsScreen">False when progress ends up in a file, where a line cannot be written over.</param>
internal sealed record CliIo(TextReader In, TextWriter Out, TextWriter Error, bool InputIsTyped, bool ErrorIsScreen);

/// <summary>The real console in UTF-8, both on screen and in a file. The console gets its old code page back afterwards.</summary>
internal sealed class ConsoleScope : IDisposable
{
    private readonly Encoding _previous = Console.OutputEncoding;

    public ConsoleScope()
    {
        // Without the byte order mark, so a file or a pipe starts with the text itself.
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.OutputEncoding = utf8;
        Io = new CliIo(
            Console.In,
            new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true },
            new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true },
            !Console.IsInputRedirected,
            !Console.IsErrorRedirected);
    }

    public CliIo Io { get; }

    public void Dispose()
    {
        Io.Out.Flush();
        Io.Error.Flush();
        Console.OutputEncoding = _previous;
    }
}
