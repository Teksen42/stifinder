namespace Stifinder.Preview.Content;

internal enum TokenKind
{
    Keyword,

    /// <summary>A string in the code.</summary>
    Text,
    Comment,
    Number,

    /// <summary>A key in JSON or YAML, or an attribute in markup.</summary>
    Name,
}

internal readonly record struct Token(int Start, int Length, TokenKind Kind);

/// <summary>One line on screen. <see cref="Number"/> is 0 when it goes on from the line above.</summary>
internal sealed record CodeLine(string Text, IReadOnlyList<Token> Tokens, int Number);
