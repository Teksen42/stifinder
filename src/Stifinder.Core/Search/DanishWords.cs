using System.Buffers;
using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>
/// How Danish (and a little English) words bend and are put together. All words are normalized: å is aa, æ is ae, ø is oe.
/// These are rules of thumb, so a word on the list of known words always wins over a rule.
/// </summary>
internal static class DanishWords
{
    /// <summary>Common nouns that compounds are made of. The words in <see cref="Synonyms"/> are known too.</summary>
    private const string Nouns = """
        adresse aften analyse arkiv artikel attest barn bekræftelse beskrivelse besked bevis bibliotek bil billede blad blanket bog bolig bord
        brev bror bruger butik by børn café computer cykel dag dagbog dagsorden data database design dokument døgn el emne energi erklæring familie far
        fest film firma fly foredrag foregår forening forløb foto frokost gave gebyr gruppe gymnasium have hjem hold hus håndbog indkaldelse indkøb
        info institut kaffe kamera kantine kasse kategori klinik klub kode konference konto kontor kort krav kreds kunst kurv kvartal køkken leje leverandør liste
        lokale lyd læge lærer læser løb løn mad maskine materiale medicin medlem menu menukort middag mobil model mor morgen museum musik måned møde navn
        netværk note nummer nyhed nytår nøgle opgave oplysning opskrift opsummering oversigt papir penge person plads plan pleje post problem produkt
        profil program projekt protokol pung påske rapport regel regnskab rejse restaurant rum ruter sag samling samtale semester server service side sikkerhed
        skat skema skole skriv skærm sommer spil sport sprog status sted student studerende studie studio stue svar system søster tale taske
        tavle tekst telefon tid tilmelding ting tjek togt træning tur uddannelse udgift udstyr uge undervisning undersøgelse universitet vand varme vask vej vejr
        ven vinter vurdering værelse værksted web weekend år årsag øl økonomi ønske
        """;

    /// <summary>Kinds of papers, and a few other words that need another to say anything. As the last half of a compound they leave the subject to the first half.</summary>
    private const string Papers = """
        aftale analyse anmeldelse ansøgning ark arkiv artikel attest bekræftelse beregning beskrivelse besked bevilling bevis bilag blad blanket bog brev certifikat data diagram dokument erklæring fil
        formular forslag guide håndbog indkaldelse info instruks invitation journal kalender klage kontrakt kort kursus kurset kurser kvittering licens liste manual materiale meddelelse møde nota note noter notat nummer opgave opgørelse oplysning
        oversigt papir plan politik program protokol rapport referat regel regler reglement regning regnskab seddel skema skrivelse svar tabel tekst tilbud tilladelse udkast udskrift udtog vejledning vurdering
        """;

    /// <summary>
    /// The papers that can be called almost anything. A "pensionsaftale" may well be the file "Pensionsordning", but a
    /// "pilotlicens" is a licens, and a file that only has to do with a pilot is not it.
    /// </summary>
    private const string LoosePapers = """
        aftale ark arkiv besked beskrivelse bilag brev data dokument fil forslag info kursus kurset kurser liste materiale meddelelse møde nota note noter notat oplysning
        oversigt papir plan program rapport sag skema skrivelse tabel tekst ting udkast vejledning
        """;

    /// <summary>Words of two letters that begin compounds: "elregning", "tvlicens".</summary>
    private static readonly HashSet<string> Shortest = ["el", "su", "tv", "it", "cv", "eu"];

    private static readonly SearchValues<char> Vowels = SearchValues.Create("aeiouy");

    /// <summary>Little words that begin a verb or noun without making it a compound: for-sikring, ud-talelse.</summary>
    private static readonly HashSet<string> Prefixes = [.. "afs and bag fej for fra gen ind kon med mis ned non par per pro sam sub til uds und ude van ved over under efter frem inden".Split(' ')];

    // Longest first, so "kontrakternes" loses all of its ending at once.
    private static readonly string[] Endings =
        [.. "erede ernes eres erer eret erne enes ede ere ene ens ets ers en et er es e s".Split(' ')];

    private static readonly HashSet<string> Inflections =
        [.. "e en et er ens ets ers erne ernes ene enes es s n ns ne r rs rne rnes t ts ere eren erens erer eres eret erede ede ed".Split(' ')];

    private static readonly HashSet<string> Known = BuildKnown();
    private static readonly HashSet<string> LoosePaperWords = new(TextNormalizer.Words(LoosePapers), StringComparer.Ordinal);
    private static readonly HashSet<string> PaperWords = new(TextNormalizer.Words(Papers), StringComparer.Ordinal);

    public static bool IsKnown(string word) => Known.Contains(word);

    public static IReadOnlyCollection<string> AllKnown => Known;

    /// <summary>True for the last half of a compound when the first half alone can be the answer.</summary>
    public static bool IsLoosePaper(string word) => LoosePaperWords.Contains(word);

    /// <summary>True for a word such as "aftale" or "rapport", which says what kind of paper it is and not what it is about.</summary>
    public static bool SaysOnlyWhatPaper(string word) => PaperWords.Contains(word);

    /// <summary>
    /// The word without its ending, or nothing when there is none to take. A known word is left alone,
    /// because "billet" is not a form of "bill".
    /// </summary>
    public static IReadOnlyList<string> Stems(string word)
    {
        if (word.Length < 4 || Known.Contains(word) || word.AsSpan().ContainsAnyInRange('0', '9'))
        {
            return [];
        }

        string? shortest = null;
        foreach (var ending in Endings)
        {
            if (!word.EndsWith(ending, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var candidate in Candidates(word[..^ending.Length]))
            {
                if (Known.Contains(candidate))
                {
                    return [candidate];
                }
            }

            if (shortest is null && word.Length - ending.Length >= (ending.Length == 1 ? 4 : 3) && HasVowel(word.AsSpan(0, word.Length - ending.Length)))
            {
                shortest = Repair(word[..^ending.Length]);
            }
        }

        return shortest is null ? [] : [shortest];
    }

    /// <summary>The known word this is a form of, or null.</summary>
    public static string? KnownBase(string word)
    {
        if (Known.Contains(word))
        {
            return word;
        }

        var stems = Stems(word);
        return stems.Count > 0 && Known.Contains(stems[0]) ? stems[0] : null;
    }

    /// <summary>"cykel" becomes "cykl" before an ending, and "seddel" becomes "sedl": cyklen, sedler. Null for words that keep their e.</summary>
    public static string? Contracted(string word) =>
        word.Length < 5 || word[^1] is not ('l' or 'r') || word[^2] != 'e' || IsVowel(word[^3]) ? null
            : word[..(word[^3] == word[^4] ? ^3 : ^2)] + word[^1];

    /// <summary>True when <paramref name="rest"/> is only an ending on <paramref name="stem"/>, so both are the same word.</summary>
    public static bool IsInflection(ReadOnlySpan<char> stem, ReadOnlySpan<char> rest)
    {
        if (rest.IsEmpty)
        {
            return true;
        }

        if (rest.Length > 5 || stem.IsEmpty)
        {
            return false;
        }

        var last = stem[^1];
        if (rest.Length > 1 && rest[0] == last && !IsVowel(last) && rest[1] == 'e')
        {
            rest = rest[1..]; // tilbud, tilbuddet
        }

        if (rest[0] is 'n' or 'r' or 't' && !IsVowel(last))
        {
            return false;
        }

        return Inflections.GetAlternateLookup<ReadOnlySpan<char>>().Contains(rest);
    }

    /// <summary>
    /// The two words a compound is made of, without endings: "medarbejderhaandbogen" is medarbejder and haandbog.
    /// The last word says what the thing is, so it must be known. Null when the word is not a compound.
    /// </summary>
    public static (string Modifier, string Head)? SplitCompound(string word)
    {
        if (word.Length >= 6 && Shortest.Contains(word[..2]) && KnownBase(word[2..]) is { Length: >= 4 } rest)
        {
            return (word[..2], rest);
        }

        for (var at = 3; at <= word.Length - 3; at++)
        {
            var left = word[..at];
            if (Prefixes.Contains(left) || KnownBase(word[at..]) is not { } head)
            {
                continue;
            }

            var modifier = Modifier(left);
            if (modifier is not null)
            {
                return (modifier, head);
            }

            // Before "ting" the first word must be known, for "marketing" and "accounting" are no things.
            if (at >= 4 && head.Length >= 4 && head != "ting" && HasVowel(left))
            {
                return (left.EndsWith('s') ? left[..^1] : left, head);
            }
        }

        return null;
    }

    /// <summary>
    /// Typing mistakes between two words: a letter missing, added, wrong, or two swapped.
    /// Returns <paramref name="limit"/> + 1 as soon as there are more than <paramref name="limit"/>.
    /// </summary>
    public static int Distance(ReadOnlySpan<char> left, ReadOnlySpan<char> right, int limit)
    {
        if (Math.Abs(left.Length - right.Length) > limit)
        {
            return limit + 1;
        }

        var width = right.Length + 1;
        var rented = ArrayPool<int>.Shared.Rent(width * 3);
        try
        {
            var before = rented.AsSpan(0, width);
            var previous = rented.AsSpan(width, width);
            var current = rented.AsSpan(width * 2, width);
            for (var j = 0; j < width; j++)
            {
                previous[j] = j;
            }

            for (var i = 1; i <= left.Length; i++)
            {
                current[0] = i;
                var best = i;
                for (var j = 1; j < width; j++)
                {
                    var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                    var value = Math.Min(Math.Min(current[j - 1], previous[j]) + 1, previous[j - 1] + cost);
                    if (i > 1 && j > 1 && left[i - 1] == right[j - 2] && left[i - 2] == right[j - 1])
                    {
                        value = Math.Min(value, before[j - 2] + 1);
                    }

                    current[j] = value;
                    best = Math.Min(best, value);
                }

                if (best > limit)
                {
                    return limit + 1;
                }

                var oldest = before;
                before = previous;
                previous = current;
                current = oldest;
            }

            return Math.Min(previous[right.Length], limit + 1);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    /// <summary>The first word of a compound in its own form: "eksamens" is eksamen, "skatte" is skat.</summary>
    public static string? Modifier(string left)
    {
        if (Known.Contains(left))
        {
            return left;
        }

        foreach (var link in (string[])["s", "e", "er", "n"])
        {
            if (left.Length - link.Length < 3 || !left.EndsWith(link, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var candidate in Candidates(left[..^link.Length]))
            {
                if (Known.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static IEnumerable<string> Candidates(string stem)
    {
        if (stem.Length < 2)
        {
            yield break;
        }

        yield return stem;
        yield return stem + "e";
        var repaired = Repair(stem);
        if (repaired != stem)
        {
            yield return repaired;
            if (repaired.Length > stem.Length && repaired.Length > 3)
            {
                yield return repaired[..^2] + repaired[^3] + repaired[^2..]; // sedler, but seddel
            }
        }
    }

    /// <summary>Undoes what the ending did to the stem: "tilbudd" is tilbud and "cykl" is cykel.</summary>
    private static string Repair(string stem)
    {
        if (stem.Length < 4 || IsVowel(stem[^1]))
        {
            return stem;
        }

        var last = stem[^1];
        var before = stem[^2];
        if (last == before)
        {
            return stem[..^1];
        }

        return (last == 'l' && !IsVowel(before) && before != 'r') || (last == 'r' && !IsVowel(before))
            ? stem[..^1] + "e" + last
            : stem;
    }

    private static bool HasVowel(ReadOnlySpan<char> text) => text.ContainsAny(Vowels);

    private static bool IsVowel(char c) => Vowels.Contains(c);

    private static HashSet<string> BuildKnown()
    {
        var words = new HashSet<string>(TextNormalizer.Words(Nouns), StringComparer.Ordinal);
        words.UnionWith(TextNormalizer.Words(Papers));
        words.UnionWith(Synonyms.All.Where(word => !word.Contains(' ', StringComparison.Ordinal)));
        return words;
    }
}
