using System.Diagnostics;

namespace Stifinder.Cli;

/// <summary>One line that is written over on screen. In a file it becomes a new line now and then instead.</summary>
internal sealed class ProgressLine(CliIo io) : IDisposable
{
    private static readonly TimeSpan BetweenLines = TimeSpan.FromSeconds(10);

    private readonly Stopwatch _sinceLine = Stopwatch.StartNew();
    private int _width;

    public void Show(string text)
    {
        if (io.ErrorIsScreen)
        {
            io.Error.Write("\r" + text.PadRight(_width));
            _width = text.Length;
        }
        else if (_sinceLine.Elapsed >= BetweenLines)
        {
            io.Error.WriteLine(text);
            _sinceLine.Restart();
        }
    }

    public void Dispose()
    {
        if (_width > 0)
        {
            io.Error.Write("\r" + new string(' ', _width) + "\r");
        }
    }
}
