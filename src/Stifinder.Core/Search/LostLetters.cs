using System.Buffers;
using System.Text.RegularExpressions;

namespace Stifinder.Core.Search;

/// <summary>
/// Knows a word with æ, ø or å again in a name where a download or an old program has dropped those letters or turned them
/// into something else: "Medarbejderhndbog", "Medarbejderh_ndbog", "MedarbejderhÃ¥ndbog".
/// </summary>
internal sealed partial class LostLetters
{
    /// <summary>What a name is worth when only those letters are wrong. It loses to a name that has them.</summary>
    public const double Quality = 0.97;

    // The other letters a word must have. "Lftet" may be anything, but "rsopgrelse" can only be one word.
    private const int LettersInOneWord = 6; // the letters are dropped or changed to others: Lonseddel
    private const int LettersInTwo = 5; // a sign has taken their place and splits the word: L_nseddel
    private const int LongEnoughToLookUp = 3;

    // What UTF-8 looks like when it is read as Windows-1252, a web address, or the letters of the old DOS alphabets.
    private const string Broken = "a[¥¦¸…†˜]|\uFFFD{1,3}|%c3%(?:a5|a6|b8|85|86|98)|%(?:e5|e6|f8|c5|c6|d8)|a%cc%8a|├[^\\s]|[†‘›]";
    private const string Changed = Broken + "|aa|ae|oe|[aeo]|[^a-z0-9]{1,2}|";

    private static readonly SearchValues<char> BrokenSigns = SearchValues.Create("Ã\uFFFD%├†‘›");

    private readonly string _word;
    private readonly string[] _pieces;
    private readonly int _longest;
    private readonly int _letters;
    private readonly Regex _changed;
    private readonly Regex _broken;

    private LostLetters(string word, string[] pieces)
    {
        _word = word;
        _pieces = pieces;
        _longest = Array.IndexOf(pieces, pieces.MaxBy(piece => piece.Length));
        _letters = pieces.Sum(piece => piece.Length);
        _changed = Pattern(Changed);
        _broken = Pattern(Broken);

        Regex Pattern(string between) =>
            new(string.Join($"(?:{between})", pieces.Select(Regex.Escape)), RegexOptions.CultureInvariant);
    }

    /// <param name="word">A normalized word, where å is written aa. Null when it has none of the three letters.</param>
    public static LostLetters? For(string word)
    {
        if (word.Contains(' ', StringComparison.Ordinal) || word.StartsWith('.'))
        {
            return null;
        }

        var pieces = Danish().Split(word);
        return pieces.Length > 1 && pieces.Sum(piece => piece.Length) >= 2 ? new LostLetters(word, pieces) : null;
    }

    /// <summary>True for a name that has been read in the wrong alphabet somewhere. There are few, so they can all be looked through.</summary>
    public static bool LooksBroken(string name) => name.AsSpan().ContainsAny(BrokenSigns);

    /// <summary>Looks through the words of all names.</summary>
    /// <param name="names">Where to look.</param>
    /// <param name="same">Called with a word that is this one but for the lost letters, and how well it fits.</param>
    /// <param name="cut">Called with a word that may be a piece of it, so the whole name must be looked at with <see cref="In"/>.</param>
    public void Find(NameIndex names, Action<int, double> same, Action<int> cut)
    {
        var piece = _pieces[_longest];
        if (piece.Length < LongEnoughToLookUp || _letters < LettersInTwo)
        {
            return;
        }

        names.FindContaining(piece, (id, at) =>
        {
            var word = names.Word(id);
            var end = word.Length - at - piece.Length;
            if (_letters >= LettersInOneWord && InWord(word) is > 0 and var quality)
            {
                same(id, quality);
            }
            else if ((_longest > 0 && at == 0) || (_longest < _pieces.Length - 1 && end <= 1))
            {
                cut(id);
            }
        });
    }

    /// <summary>How well the word fits a word that may have lost letters. 0 when it is not in it, or is there with its letters.</summary>
    private double InWord(ReadOnlySpan<char> word)
    {
        if (word.Contains(_word, StringComparison.Ordinal))
        {
            return 0;
        }

        foreach (var match in _changed.EnumerateMatches(word))
        {
            return Worth(word, match);
        }

        return 0;
    }

    /// <summary>How well the word fits a whole name, normalized, where a sign may stand for a letter.</summary>
    /// <param name="name">The name.</param>
    /// <param name="found">The letters it has of the word, with a space where the signs are, so they can be shown.</param>
    public double In(string name, out string found)
    {
        foreach (var match in (_letters >= LettersInTwo ? _changed : _broken).EnumerateMatches(name))
        {
            found = string.Join(' ', Signs().Replace(name.Substring(match.Index, match.Length), " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return Worth(name, match);
        }

        found = "";
        return 0;
    }

    /// <summary>Puts the word back where it was found, and then it counts like any other word that is there.</summary>
    private double Worth(ReadOnlySpan<char> text, ValueMatch match)
    {
        var from = match.Index;
        while (from > 0 && char.IsAsciiLetter(text[from - 1]))
        {
            from--;
        }

        var to = match.Index + match.Length;
        while (to < text.Length && char.IsAsciiLetter(text[to]))
        {
            to++;
        }

        var repaired = string.Concat(text[from..match.Index], _word, text[(match.Index + match.Length)..to]);
        var quality = WordMatch.Quality(_word, repaired, match.Index - from, wholeOnly: _letters < LettersInOneWord);
        return quality * Quality;
    }

    [GeneratedRegex("aa|ae|oe", RegexOptions.CultureInvariant)]
    private static partial Regex Danish();

    [GeneratedRegex("%[0-9a-f]{2}|[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Signs();
}
