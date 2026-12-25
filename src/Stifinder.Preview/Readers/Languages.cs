namespace Stifinder.Preview.Readers;

internal enum LanguageShape
{
    /// <summary>Words, strings and comments.</summary>
    Code,

    /// <summary>Tags and attributes.</summary>
    Markup,

    /// <summary>"name: value" or "name = value" on each line.</summary>
    Settings,
    Json,
}

/// <summary>A string or comment: how it begins and ends, and whether it may go on over several lines.</summary>
internal sealed record Enclosure(string Open, string Close, bool IsComment = false, bool ManyLines = false, bool Escapes = true);

internal sealed record Language(
    LanguageShape Shape,
    IReadOnlyList<string> LineComments,
    IReadOnlyList<Enclosure> Enclosures,
    IReadOnlySet<string> Keywords)
{
    public static Language Plain { get; } = new(LanguageShape.Code, [], [], new HashSet<string>());
}

/// <summary>Just enough of each language to colour it lightly. Not a parser, and it does not have to be right about everything.</summary>
internal static class Languages
{
    private static readonly Enclosure Quote = new("\"", "\"");
    private static readonly Enclosure Apostrophe = new("'", "'");
    private static readonly Enclosure Backtick = new("`", "`", ManyLines: true);
    private static readonly Enclosure SlashComment = new("/*", "*/", IsComment: true, ManyLines: true);
    private static readonly Enclosure TagComment = new("<!--", "-->", IsComment: true, ManyLines: true);
    private static readonly Enclosure TripleQuote = new("\"\"\"", "\"\"\"", ManyLines: true);
    private static readonly Enclosure TripleApostrophe = new("'''", "'''", ManyLines: true);

    private static readonly Dictionary<string, Language> ByExtension = Build();

    public static Language ForExtension(string extension) => ByExtension.GetValueOrDefault(extension, Language.Plain);

    public static bool IsCode(string extension) => ByExtension.ContainsKey(extension);

    private static Dictionary<string, Language> Build()
    {
        var map = new Dictionary<string, Language>(StringComparer.Ordinal);

        Add("cs", CLike("abstract as async await base bool break byte case catch char class const continue decimal default delegate do double else enum event explicit extern false file finally fixed float for foreach get global goto if implicit in init int interface internal is lock long namespace new not null object operator or out override params partial private protected public readonly record ref required return sbyte sealed set short sizeof static string struct switch this throw true try typeof uint ulong using var virtual void volatile when where while with yield", TripleQuote, new Enclosure("@\"", "\"", ManyLines: true, Escapes: false)));
        Add("java kt kts scala gradle", CLike("abstract as assert boolean break byte by case catch char class companion const constructor continue data def default do double else enum extends false final finally float for fun if implements import in init instanceof int interface internal is it lateinit long new null object open override package private protected public record return sealed short static super suspend switch synchronized this throw throws trait transient true try typealias val var void volatile when while yield", TripleQuote));
        Add("js jsx ts tsx mjs cjs vue svelte", CLike("abstract any as async await boolean break case catch class const continue debugger declare default delete do else enum export extends false finally for from function get if implements import in instanceof interface keyof let module namespace never new null number of private protected public readonly return satisfies set static string super switch this throw true try type typeof undefined unknown var void while yield", Backtick));
        Add("c h cpp hpp cc ino", CLike("alignas alignof auto bool break case catch char class const consteval constexpr continue decltype default delete do double else enum explicit export extern false float for friend goto if inline int long mutable namespace new noexcept nullptr operator private protected public register return short signed sizeof static static_cast struct switch template this throw true try typedef typename union unsigned using virtual void volatile while define elif endif error ifdef ifndef include pragma undef"));
        Add("go", CLike("any bool break byte case chan const continue default defer else error fallthrough false float32 float64 for func go goto if import int int32 int64 interface iota len make map nil package range return rune select string struct switch true type uint var", Backtick));
        Add("rs", CLike("as async await bool break const continue crate dyn else enum extern f32 f64 false fn for i32 i64 if impl in let loop match mod move mut pub ref return self Self static str String struct super trait true type u32 u64 u8 unsafe use usize where while") with
        {
            // An apostrophe is also a lifetime in Rust, so only the double quote is a string.
            Enclosures = [SlashComment, Quote],
        });
        Add("swift dart", CLike("as assert associatedtype async await break case catch class const continue default defer deinit do dynamic else enum export extends extension factory false fileprivate final finally for func get guard if implements import in init inout internal is late let mixin new nil null open operator override part private protocol public required rethrows return self Self set some static struct super switch this throw throws true try typealias var void when where while with yield", TripleQuote));
        Add("php", CLike("abstract and array as break case catch class clone const continue declare default do echo else elseif extends false final finally fn for foreach function global if implements include instanceof interface match namespace new null or private protected public readonly require require_once return static switch this throw trait true try use var while yield") with { LineComments = ["//", "#"] });
        Add("bicep tf", CLike("bool data else existing false for func if import in int locals module null object output param provider resource string targetScope true type var variable") with { LineComments = ["//", "#"] });
        Add("css scss", new Language(LanguageShape.Settings, ["//"], [SlashComment, Quote, Apostrophe], Words("important inherit initial none auto unset")));

        Add("py", new Language(LanguageShape.Code, ["#"], [TripleQuote, TripleApostrophe, Quote, Apostrophe], Words("and as assert async await break case class continue def del elif else except False finally for from global if import in is lambda match None nonlocal not or pass raise return self True try while with yield")));
        Add("rb r m", new Language(LanguageShape.Code, ["#", "%"], [Quote, Apostrophe], Words("alias and begin break case class def do else elsif end ensure false FALSE for function if in library module next nil not NULL or redo repeat require rescue retry return self super then true TRUE undef unless until when while yield")));
        Add("sh", new Language(LanguageShape.Code, ["#"], [Quote, Apostrophe with { Escapes = false, ManyLines = true }], Words("case cd do done echo elif else esac exit export fi for function if in local read return set shift source then trap unset until while")));
        Add("ps1", new Language(LanguageShape.Code, ["#"], [new Enclosure("<#", "#>", IsComment: true, ManyLines: true), Quote with { Escapes = false }, Apostrophe with { Escapes = false }], Words("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach from function if in param process return switch throw trap try until using while")));
        Add("bat cmd", new Language(LanguageShape.Code, ["::", "rem ", "REM "], [Quote with { Escapes = false }], Words("call cd copy del do echo else endlocal exist exit for goto if in move not off on pause set setlocal shift start")));
        Add("sql", new Language(LanguageShape.Code, ["--"], [SlashComment, Apostrophe with { Escapes = false, ManyLines = true }, Quote], new HashSet<string>("add all alter and as asc begin between bigint boolean by cascade case char check column commit constraint create cross date default delete desc distinct drop else end exists false foreign from full group having if in index inner insert int integer into is join key left like limit not null numeric offset on or order outer primary references returning right rollback select serial set table text then timestamp true truncate union unique update values varchar view when where with".Split(' '), StringComparer.OrdinalIgnoreCase)));

        Add("html htm xml xaml csproj props targets slnx svg drawio config resx vcxproj plist", new Language(LanguageShape.Markup, [], [TagComment, Quote with { ManyLines = true, Escapes = false }, Apostrophe with { ManyLines = true, Escapes = false }], new HashSet<string>()));
        Add("json ipynb jsonc webmanifest", new Language(LanguageShape.Json, ["//"], [SlashComment, Quote], Words("true false null")));
        Add("yaml yml toml ini conf cfg editorconfig gitconfig properties env sln", new Language(LanguageShape.Settings, ["#", ";"], [TripleQuote, Quote, Apostrophe with { Escapes = false }], Words("true false null yes no on off")));
        return map;

        void Add(string extensions, Language language)
        {
            foreach (var extension in extensions.Split(' '))
            {
                map.Add(extension, language);
            }
        }
    }

    private static Language CLike(string keywords, params Enclosure[] first) =>
        new(LanguageShape.Code, ["//"], [SlashComment, .. first, Quote, Apostrophe], Words(keywords));

    private static HashSet<string> Words(string words) => new(words.Split(' '), StringComparer.Ordinal);
}
