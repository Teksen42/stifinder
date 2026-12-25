using System.Text;

namespace Stifinder.Core.Indexing;

/// <summary>Collects text up to a limit, so a reader can stop early on a huge file.</summary>
internal sealed class TextBuffer(int maxCharacters, CancellationToken cancellationToken)
{
    // Masking makes a text shorter, and the end of a cut text is dropped. See MaskedText.
    private const int Slack = 512;

    private readonly StringBuilder _text = new();
    private readonly int _capacity = maxCharacters + Slack;
    private int _calls;

    public bool IsFull { get; private set; }

    public int Length => _text.Length;

    public void Append(ReadOnlySpan<char> text)
    {
        Check();
        var room = _capacity - _text.Length;
        if (text.Length > room)
        {
            text = text[..room];
            IsFull = true;
        }

        _text.Append(text);
    }

    public void Append(char c) => Append(new ReadOnlySpan<char>(in c));

    /// <summary>The next cell in a table goes on the same line, although each cell holds a paragraph of its own.</summary>
    public void EndCell()
    {
        if (_text.Length > 0 && _text[^1] == '\n')
        {
            _text.Length--;
        }

        Append('\t');
    }

    public void EndLine()
    {
        if (_text.Length > 0 && _text[^1] != '\n')
        {
            Append('\n');
        }
    }

    /// <summary>Also a chance to stop, for readers that go through a lot without finding text.</summary>
    public void Check()
    {
        if ((++_calls & 63) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public MaskedText ToMasked() => MaskedText.From(_text.ToString(), maxCharacters, IsFull);

    public override string ToString() => _text.ToString();
}
