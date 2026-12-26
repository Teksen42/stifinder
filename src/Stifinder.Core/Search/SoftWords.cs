using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>
/// Words that help to choose between files but are not what the user is looking for: what one does with the thing
/// ("betale", "forny"), which edition of it ("endelig") and what form it has ("noter", "brev"). They weigh less than
/// <see cref="Demand"/>, so a file without them is still a full answer, and a rare one cannot drown the subject.
/// </summary>
internal static class SoftWords
{
    /// <summary>From this weight a file must have the word. Below it, the word only counts in favour.</summary>
    public const double Demand = 0.7;

    private const double Action = 0.45;
    private const double Edition = 0.5;
    private const double Form = 0.65;

    /// <summary>Verbs in the form that ends in "e". The other forms are made from it.</summary>
    private const string DanishVerbs = """
        acceptere afbestille afhente aflevere aflyse afmelde afslutte afvise anbefale anmelde anskaffe ansætte ansøge anvende arrangere bede begynde behandle beholde bekræfte beregne
        beskrive bestille bestå besvare besøge betale betyde blande bortkomme booke bygge dele deltage diskutere downloade dumpe dække eje ændre edite erstatte flytte foreslå forberede forhandle
        forklare forlænge forny forstå fortryde fortsætte fortælle frakende fylde følge gennemføre gentage glemme godkende gælde hedde holde huske håndtere håbe høre
        hæfte hænge hæve ide indbetale indgive indgå indhente indkalde indlevere indmelde indrykke indsende indskrive indsætte informere installere invitere justere kaste kende kigge klare klippe
        koble komplettere kontrollere kopiere kræve kvittere købe levere lede ligne logge låne læse løse medbringe mene miste modtage nulstille nægte nævne oplyse opdatere opdage opkræve oprette opsige opstille
        ordne overføre overtage overveje parkere passe passere placere planlægge printe prøve påbegynde pakke reparere refundere reklamere reservere reagere redigere registrere rense returnere rette ringe rydde samle
        sammenligne sammensætte scanne sidde skaffe skifte slette slutte snakke sove spare spise spørge starte stave stille stoppe støtte svare sælge sætte tabe tale tegne tilbagebetale tilføje tilmelde tjekke
        træffe træne trække tælle tænde tænke tilkalde udbetale uddele udfylde udføre udløbe udlevere udregne udskifte udskrive udskyde udstede underskrive undersøge undgå uploade vaske vedligeholde veje vente vælge
        vide vinde virke vise vurdere være ønske åbne
        """;

    /// <summary>Forms that do not follow the rule, and English verbs.</summary>
    private const string OtherVerbs = """
        købte købt solgte solgt vidste vidst ved spurgte spurgt bedt hjælpe hjælper hjalp hjulpet vandt vundet valgte valgt satte sat gjaldt trak trukket drak drikke drikker sov sad fandt lærte lært læste læst holdt
        bestod bestået foreslog forstod forstået indgik indgået indgår består forstår traf truffet talte talt tænkte tænkt solgt underskriver indskrev udskrev fulgte fulgt løste løst tabte tabt mødtes mødes nåede nået når
        pay pays paid paying buy buys bought buying sell sells sold selling send sending sends sign signing renew renewing fill submit submitting submitted print printing printed read reading apply applying applied cancel
        cancelled canceled cancelling edit edited editing change changed opened know knows knew remember forget forgot learn check checked checking move moved moving help call called ask asked choose chose use used using talk tell told say said keep kept put start
        started finish finished bring bringing take took taking hand upload download downloading order ordered return returned repair fix fixed book booked hold deal deliver covers cover covering
        """;

    private const string EditionWords = """
        endelig endelige final færdig færdige gammel gamle old kladde kladden udkast udkastet draft underskrevet underskrevne signed original originale kopi kopien copy scan scannet scanning
        version versionen versioner udgave udgaven edition ny nye nyt new vigtig vigtige vigtigt important
        """;

    private const string FormWords = """
        note noter noterne notes notat notater notatet brev brevet breve brevene letter letters besked beskeden beskeder message skema skemaet blanket blanketten formular formularen form skrivelse skrivelsen
        oversigt oversigten liste listen lister list overview oplysning oplysninger oplysningerne information info papir papiret paper papers udskrift udskriften materiale materialer materialet materialerne
        """;

    /// <summary>Forms of Danish verbs, which may be anything in English: a "printer" is not somebody who prints.</summary>
    private static readonly HashSet<string> OnlyDanish = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, double> Weights = Build();

    /// <summary>1 for an ordinary word, and less for one that only helps.</summary>
    public static double Weight(string word) => Weights.GetValueOrDefault(word, 1);

    public static double WeightInEnglish(string word) => OnlyDanish.Contains(word) ? 1 : Weight(word);

    private static Dictionary<string, double> Build()
    {
        var weights = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var verb in TextNormalizer.Words(DanishVerbs))
        {
            Add(verb, Action);
            var stem = verb.EndsWith('e') ? verb[..^1] : verb;
            var isDouble = stem.Length > 2 && stem[^1] == stem[^2];
            foreach (var root in isDouble ? new[] { stem, stem[..^1] } : [stem]) // glemmer, but glemte
            {
                foreach (var ending in (string[])["", "e", "er", "es", "te", "t", "et", "ede", "ende"])
                {
                    Add(root + ending, Action);
                }
            }
        }

        OnlyDanish.UnionWith(weights.Keys);
        foreach (var verb in TextNormalizer.Words(OtherVerbs))
        {
            Add(verb, Action);
            OnlyDanish.Remove(verb);
        }

        foreach (var word in TextNormalizer.Words(EditionWords))
        {
            weights[word] = Edition;
        }

        foreach (var word in TextNormalizer.Words(FormWords))
        {
            weights[word] = Form;
        }

        OnlyDanish.ExceptWith(TextNormalizer.Words(EditionWords + FormWords));
        return weights;

        void Add(string word, double weight)
        {
            // "svar", "rejse" and "arbejde" are things as well, and then the thing wins.
            if (word.Length > 2 && !DanishWords.IsKnown(word))
            {
                weights[word] = weight;
            }
        }
    }

    /// <summary>
    /// A verb is known by its place too: "hvor skal jeg vulkanisere", "for at galvanisere". Before it stand "skal", "kan"
    /// or "at" and maybe who does it.
    /// </summary>
    /// <param name="before">The words before it, the nearest last.</param>
    public static bool IsActionByPlace(string word, IReadOnlyList<string> before)
    {
        if (word.Length < 4 || !word.EndsWith('e') || DanishWords.KnownBase(word) is not null)
        {
            return false;
        }

        for (var i = before.Count - 1; i >= 0; i--)
        {
            if (Modals.Contains(before[i]))
            {
                return true;
            }

            if (!BetweenModalAndVerb.Contains(before[i]))
            {
                return false;
            }
        }

        return false;
    }

    public const double ActionWeight = Action;

    /// <summary>True for a word that only says what was done: "ændret", "redigerede".</summary>
    public static bool IsAction(string word) => Weights.TryGetValue(word, out var weight) && weight == Action;

    /// <summary>True for a word that only says what a folder has in it, when more is said: "mappen med papirer om huset".</summary>
    public static bool IsContent(string word) => ContentWords.Contains(word);

    private static readonly HashSet<string> ContentWords = new(
        "papir papirer papirerne papers paperwork ting tingene sager stuff billede billeder billederne foto fotos photo photos picture pictures image images noter noterne notes materiale materialer material".Split(' '),
        StringComparer.Ordinal);

    /// <summary>True for a word that says there are several of the same.</summary>
    public static bool IsVersion(string word) => word is "version" or "versionen" or "udgave" or "udgaven" or "edition";

    /// <summary>True for a word that asks for an old one, where otherwise a new one is more likely.</summary>
    public static bool AsksForOld(string word) => word is "gammel" or "gamle" or "gammelt" or "old" or "tidligere" or "forrige" or "previous";

    private static readonly HashSet<string> Modals = new("skal skulle kan kunne vil ville maa maatte boer burde at".Split(' '), StringComparer.Ordinal);

    private static readonly HashSet<string> BetweenModalAndVerb =
        new("jeg du vi man han hun de ikke lige gerne ogsaa selv kunne skulle have faa mig dig os den det dem".Split(' '), StringComparer.Ordinal);
}
