using System.Buffers;

namespace Stifinder.Core.Search;

/// <summary>What a word does in an English question.</summary>
internal enum EnglishRole
{
    /// <summary>The question is not English, so the word has no English role.</summary>
    None,

    /// <summary>Something the file is about. The file must have it.</summary>
    Subject,

    /// <summary>What is done with it, or what it is like. It counts in favour of a file.</summary>
    Helps,

    /// <summary>A word around the question, which says nothing about the file.</summary>
    Filler,
}

/// <summary>
/// Reads a whole English sentence: "when is my wisdom tooth coming out" is about a wisdom tooth, and "coming" and "out" are
/// nothing a file must have. The same word may be both, so its place decides: "when will it end" and "where is my will".
/// A Danish question is never read here, so English words cannot take anything away from it.
/// </summary>
internal static class EnglishQuestion
{
    // ---- Which language ----

    private static readonly HashSet<string> OnlyEnglish = Set("""
        the my your our his their its this that these those what where when who whose which why how is are was were am be been did does has had of from with about and or not
        he she they we you me us him them can could would should must if because without there here please any anything something get got need want don didn doesn isn wasn aren weren hasn haven hadn wouldn couldn shouldn
        dont didnt doesnt isnt wasnt cant wont im ive whats wheres whos hows thats theres
        """);

    private static readonly HashSet<string> OnlyDanish = Set("""
        jeg du vi mig dig os min mit dit dine vores sin sit den det de dem der som en et og eller paa fra om til med af ved hos mod uden ikke har skal kan vil maa er var blev bliver
        hvor hvad hvem hvornaar hvordan hvorfor hvilken hvilket hvilke noget nogle nogen denne dette disse hun han ham hende deres lige ogsaa naar efter
        """);

    /// <summary>True when more of the little words are English than Danish. "Cover letter" alone is neither.</summary>
    public static bool IsEnglish(IReadOnlyList<string> words)
    {
        int english = 0, danish = 0;
        for (var i = 0; i < words.Count; i++)
        {
            var next = i + 1 < words.Count ? words[i + 1] : "";
            english += OnlyEnglish.Contains(words[i]) || (words[i] == "i" && (Verbs.Contains(next) || Auxiliaries.Contains(next))) ? 1 : 0;
            danish += OnlyDanish.Contains(words[i]) ? 1 : 0;
        }

        return english > danish;
    }

    /// <summary>True when there are no Danish little words, as in "washing machine manual". Nor any English, or it would be English.</summary>
    public static bool MayBeEnglish(IReadOnlyList<string> words) => !words.Any(OnlyDanish.Contains);

    // ---- The little words ----

    private static readonly HashSet<string> Subjects = Set("i we they he she you it who");
    private static readonly HashSet<string> Determiners = Set("my your our his her their its the a an this these those of some any no every each");
    private static readonly HashSet<string> Be = Set("is are was were am be been being");
    private static readonly HashSet<string> Modals = Set("will would shall should can could may might must do does did cannot cant wont dont didnt doesnt couldnt wouldnt shouldnt");

    private static readonly HashSet<string> Auxiliaries = [.. Be, .. Modals, .. Set("have has had having isnt arent wasnt werent hasnt havent hadnt get gets getting got")];

    /// <summary>What is left of "didn't" when the end is cut off. Without an apostrophe "Don" is a man.</summary>
    private static readonly HashSet<string> CutModals = Set("won don didn doesn couldn wouldn shouldn mustn needn can");
    private static readonly HashSet<string> CutBe = Set("isn aren wasn weren hasn haven hadn ain");

    /// <summary>May stand between who does it and what is done: "we never really agreed".</summary>
    private static readonly HashSet<string> Between =
        [.. Auxiliaries, .. Set("not never ever already still really just also always often probably actually even only recently finally usually sometimes once then all both almost nearly definitely maybe perhaps to going gonna supposed")];

    /// <summary>Before "to" and a verb: "how to", "need to", "it takes to".</summary>
    private static readonly HashSet<string> BeforeInfinitive = Set("""
        how what where when who which have has had need needs needed want wants wanted got supposed able allowed ought used try tries tried trying forgot forget remember remembered like love
        planned decided agreed promised take takes took cost costs time ready sure me us him them
        """);

    /// <summary>After these "to" is followed by a place or a person: "we flew to Rome", "sent to Peter".</summary>
    private static readonly HashSet<string> ToSomebody = Set("""
        fly flying flew flown move moving moved travel travelling travelled traveling traveled drive driving drove driven sailed walked talk talking talked speak speaking spoke spoken write writing wrote written
        send sending sent reply replied lend lent sell sold pay paid belong belongs listen listened invite invited lead leads led deliver delivered return returned transferred add added married applied explained shown
        """);

    private static readonly HashSet<string> Filler =
    [
        .. Subjects, .. Determiners, .. Auxiliaries, .. Between,
        .. Set("""
            me mine myself yours yourself him himself hers herself itself us ours ourselves them theirs themselves
            that whom whose which what when where why how whatever whichever wherever whenever
            and or but nor so if then than because as while until although though unless whether
            at by for with about against into through during before after above below from up down in out on off over under again further
            here there now too very quite rather yet soon later anyway
            none nothing nobody wanna gonna gotta remind somebody someone anybody anyone everybody everyone everything anything something somewhere anywhere everywhere thing things stuff one ones
            each few more most other others such same another either neither enough several much many lot lots little less least
            please thanks thank hi hello hey ok okay else instead together along around across away near next far behind beside besides beyond inside outside onto until except without within towards toward since ago per
            say says said saying tell tells told telling know knows knew known knowing think thinks thought thinking mean means meant go goes went gone come comes coming came
            give gives gave given giving put puts putting make makes making made keep keeps kept see sees seeing saw seen seem seems want wants wanted wanting need needs needed
            let lets try tries tried trying happen happens happened wonder wondering call called named titled look looks looked looking show shows showed shown find finds finding found
            like likes sure supposed possible able believe guess hope maybe wish back will
            im ive youre youve theyre theyve weve whats wheres whos whens hows thats theres heres hes shes id
            """),
    ];

    /// <summary>Fillers that are things after "my" or "the": "my will", "the it department", "exercises for my back".</summary>
    private static readonly HashSet<string> AlsoThings = Set("will back it can well show may might id hope");

    /// <summary>Fillers in Danish that are things in English.</summary>
    private static readonly HashSet<string> NotDanish = Set("ham led den hans");

    // ---- Words that only help ----

    /// <summary>Verbs that are seldom anything else. The other forms are made from them. "Report", "plan" and "repair" are things too, so there the place decides.</summary>
    private const string RegularVerbs = """
        accept add advise afford agree allow announce apply appear approve argue arrange arrive ask assume attend avoid bake become begin believe belong borrow bring calculate cancel carry charge
        choose clean clear collect come complain complete confirm connect contain continue correct cost count cover create decide decline define delay deliver deny depend describe destroy die disagree discover discuss divide
        earn eat enjoy ensure enter exist expect expire explain extend fail feed feel fetch fill finish fit fix follow forget freeze get give grow happen hate hear help hire hold improve include increase
        inform install invite join keep know last lead learn leave lend lie live lose maintain manage marry matter measure meet mend mention miss move need obtain occur offer open operate organise organize owe own
        pay perform pick pour prepare prevent produce promise pronounce protect prove provide pull push qualify reach realise realize receive recommend reduce refuse reject remain remember remove renew replace require
        rise run satisfy save seem sell send serve settle sew shake share shout shut sing sit sleep solve speak spell spend spread stand start stay steal stick stop suggest supply suppose survive swap switch
        take talk teach tear tell think throw translate try turn understand unlock update use visit wait wake want warn wash waste wear win wish worry write
        """;

    private const string OtherForms = """
        ate eaten became begun began bitten bled blew blown bought broke broken brought built burnt caught chose chosen cut dealt did done drank drunk drew drawn drove driven fed fell fallen felt fought flew flown forgot forgotten froze frozen
        grew grown heard held hid hidden hit hurt kept knew known laid led left lent let lost made meant met paid put quit ran read rang rung risen rose said sat seen sent set sewn shook shaken shot shown shrunk shut slept sold spent spoke spoken
        spilt stole stolen stood stuck struck swam swept swore sworn taken taught threw thrown told tore torn understood woke woken won wore worn worked working wrote written dying lying tying
        """;

    /// <summary>What something is like, and things that say next to nothing: "the name of the place", "a full page".</summary>
    private static readonly HashSet<string> Loose = Set("""
        name names place places way ways kind kinds sort sorts type types part parts bit day days date dates amount number numbers money reason answer people person guy woman lady time times moment while case point end start beginning middle side
        due extra right wrong whole full free last final good bad best better worse worst nice important current recent previous upcoming early earlier late long longer short high higher low lower big bigger small smaller large different exact actual
        total real true main certain special general own available open closed strong weak hard easy difficult quick quickly slow heavy cheap expensive nearest closest allowed
        half two three four five six seven eight nine ten twelve today tomorrow tonight morning afternoon evening week weeks month months year years hour hours minute minutes
        """);

    /// <summary>Verbs right after what they are about, and else things: "when the ferry leaves" and "the leaves".</summary>
    private static readonly HashSet<string> EitherWay = Set("work works leaves starts runs opens closes ends fits changes costs lands stops returns");

    private static readonly HashSet<string> Verbs = BuildVerbs();

    /// <summary>The role of each word, in the order they come.</summary>
    /// <param name="ends">What came after an apostrophe in each word, "t" in "didn't" and "s" in "Hattie's", or nothing.</param>
    /// <param name="startsPart">True for a word with a comma or the like before it.</param>
    public static EnglishRole[] Read(IReadOnlyList<string> words, IReadOnlyList<string> ends, IReadOnlyList<bool> startsPart)
    {
        var roles = new EnglishRole[words.Count];
        for (var i = 0; i < words.Count; i++)
        {
            roles[i] = RoleOf(i);
        }

        return roles;

        string At(int i) => i >= 0 && i < words.Count ? words[i] : "";

        bool IsCutModal(int i) => At(i).Length > 0 && ends[i] == "t" && CutModals.Contains(words[i]);

        bool IsCutBe(int i) => At(i).Length > 0 && ends[i] == "t" && CutBe.Contains(words[i]);

        // "I'm", "we're" and "it's", but not "I've" or "we'll".
        bool IsBe(int i) => Be.Contains(At(i)) || IsCutBe(i) || (Subjects.Contains(At(i)) && ends[i] is "m" or "re" or "s");

        bool IsOwned(int i) => i > 0 && (Determiners.Contains(words[i - 1]) || (ends[i - 1] == "s" && !Filler.Contains(words[i - 1])));

        EnglishRole RoleOf(int i)
        {
            var word = words[i];
            if (IsToDo(i) || IsToDo(i - 1) || NotDanish.Contains(word))
            {
                return EnglishRole.Subject;
            }

            if (AlsoThings.Contains(word) && IsThing(i))
            {
                return EnglishRole.Subject;
            }

            if (word == "may" && !Subjects.Contains(At(i - 1)) && !Subjects.Contains(At(i + 1)))
            {
                return EnglishRole.Subject; // the month
            }

            if (IsNegated(i) || (word == "earth" && At(i - 1) == "on" && (At(i - 2) is "what" or "where" or "how" or "why" or "who")))
            {
                return EnglishRole.Filler;
            }

            if (Filler.Contains(word) || FillerWords.Contains(word) || IsCutModal(i) || IsCutBe(i))
            {
                return EnglishRole.Filler;
            }

            if (Loose.Contains(word) || IsPast(word))
            {
                return EnglishRole.Helps;
            }

            return !IsOwned(i) && (Verbs.Contains(word) || IsVerbByPlace(i)) ? EnglishRole.Helps : EnglishRole.Subject;
        }

        // "The new one, not the old one from Leeds". Until the next comma it is all about what is not wanted.
        bool IsNegated(int i)
        {
            var at = i;
            while (at > 0 && !startsPart[at] && !(words[at] == "not" && words[at - 1] == "but"))
            {
                at--;
            }

            return at > 0 && words[at] == "not" && (Determiners.Contains(At(at + 1)) || At(at + 1) is "one" or "from");
        }

        // "My to do list" and "to do before Christmas", but not "what am I supposed to do".
        bool IsToDo(int i) => i >= 0 && At(i) == "to" && At(i + 1) == "do" && (i == 0 || IsOwned(i) || At(i + 2) == "list");

        bool IsThing(int i) =>
            IsOwned(i) ||
            (words[i] == "back" && (i == 0 || At(i - 1) is "about" or "for" or "with" or "bad" or "sore" or "lower" or "upper")) ||
            (words[i] == "will" && i == 0 && At(1) is "" or "of" or "and" or "for" or "from");

        bool IsVerbByPlace(int i)
        {
            var before = At(i - 1);
            if (before == "to")
            {
                return BeforeInfinitive.Contains(At(i - 2)) || (i > 1 && roles[i - 2] == EnglishRole.Helps && !Loose.Contains(At(i - 2)) && !ToSomebody.Contains(At(i - 2)));
            }

            // "The printer won't start". In "what does insurance pay" the thing comes after.
            if ((Modals.Contains(before) || IsCutModal(i - 1)) && i > 1 && roles[i - 2] == EnglishRole.Subject)
            {
                return true;
            }

            // "Did grandpa reply about it", "why does the gutter leak"
            if (i > 1 && roles[i - 1] == EnglishRole.Subject && Modals.Contains(At(Determiners.Contains(At(i - 2)) ? i - 3 : i - 2)) && At(i + 1) is var after && (after.Length == 0 || Filler.Contains(after)))
            {
                return true;
            }

            var isDoing = words[i].Length > 5 && words[i].EndsWith("ing", StringComparison.Ordinal) && !DanishWords.IsKnown(words[i]);
            var at = i - 1;
            var isState = false;
            while (at >= 0 && (Between.Contains(words[at]) || IsCutModal(at) || IsCutBe(at)))
            {
                isState |= IsBe(at);
                at--;
            }

            if (at >= 0 && Subjects.Contains(words[at]) && roles[at] == EnglishRole.Filler)
            {
                if (isState || IsBe(at) || IsBe(at - 1))
                {
                    return words[i].EndsWith("ing", StringComparison.Ordinal); // "are we moving", but "I am pregnant" and "are they vegetarians"
                }

                // "Did it cost", but "send it by post", and "thank you card".
                return words[at] is not ("it" or "you") || at < i - 1 || (At(at - 1) != "thank" && (at == 0 || roles[at - 1] == EnglishRole.Filler));
            }

            if (i == 0 || roles[i - 1] == EnglishRole.Filler)
            {
                return isDoing && IsBe(i - 1);
            }

            // "When the ferry leaves", "does the pump work", "why is the fridge beeping", "it starts leaking"
            return (EitherWay.Contains(words[i]) && roles[i - 1] == EnglishRole.Subject) ||
                (isDoing && (roles[i - 1] == EnglishRole.Helps ? Verbs.Contains(before) : words[0] != "where" && Enumerable.Range(0, i).Any(IsBe)));
        }
    }

    /// <summary>"Charged" and "repaired" say what was done. A "bed" and a "seed" are things.</summary>
    private static bool IsPast(string word) =>
        word.Length > 4 && word.EndsWith("ed", StringComparison.Ordinal) && !word.EndsWith("eed", StringComparison.Ordinal) && word is not ("hundred" or "sacred") && !DanishWords.IsKnown(word);

    // ---- Endings ----

    private static readonly SearchValues<char> Vowels = SearchValues.Create("aeiouy");

    /// <summary>The word without an English ending: "swimming" is swim, "policies" is policy. Danish endings are taken off elsewhere.</summary>
    public static IEnumerable<string> Bases(string word)
    {
        if (word.EndsWith("ies", StringComparison.Ordinal) && word.Length > 5)
        {
            return [word[..^3] + "y"];
        }

        if (!word.EndsWith("ing", StringComparison.Ordinal) || word.Length < 6 || !word.AsSpan(0, word.Length - 3).ContainsAny(Vowels))
        {
            return [];
        }

        var stem = word[..^3];
        return stem[^1] == stem[^2] && stem[^1] is not ('l' or 's') ? [stem[..^1]] : [stem, stem + "e"];
    }

    /// <summary>What the word may be one of, or when: "boxes", "babies", "gifts" and "leaks".</summary>
    public static IEnumerable<string> Singulars(string word) =>
        !word.EndsWith('s') || word.Length < 4 ? []
        : word.EndsWith("ies", StringComparison.Ordinal) ? [word[..^3] + "y", word[..^1]]
        : word.EndsWith("es", StringComparison.Ordinal) ? [word[..^1], word[..^2]]
        : word.EndsWith("ss", StringComparison.Ordinal) ? [] : [word[..^1]];

    private static HashSet<string> BuildVerbs()
    {
        var verbs = Set(OtherForms);
        foreach (var verb in Set(RegularVerbs))
        {
            var isShort = verb.Length is 3 or 4 && !"aeiouyw".Contains(verb[^1], StringComparison.Ordinal) && "aeiou".Contains(verb[^2], StringComparison.Ordinal) && !"aeiou".Contains(verb[^3], StringComparison.Ordinal);
            var stem = verb.EndsWith('e') ? verb[..^1] : isShort ? verb + verb[^1] : verb;
            verbs.UnionWith([verb, stem + "ing", stem + "ed", verb + "ing"]);
            verbs.Add(verb.EndsWith('y') && !"aeiou".Contains(verb[^2], StringComparison.Ordinal) ? verb[..^1] + "ies"
                : verb[^1] is 's' or 'x' or 'h' ? verb + "es" : verb + "s");
        }

        // Things as well: "housing", "clothing" and "savings" are not made here, but these would be.
        verbs.ExceptWith(Set("saving savings meeting meetings opening openings covering living earnings helping works uses fits covers orders runs starts leaves clearing sharing"));
        return verbs;
    }

    private static HashSet<string> Set(string words) => new(words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
}
