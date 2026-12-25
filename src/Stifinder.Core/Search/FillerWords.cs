using Stifinder.Core.Text;

namespace Stifinder.Core.Search;

/// <summary>Words people wrap a question in, which say nothing about the file.</summary>
internal static class FillerWords
{
    private const string List = """
        find finde finder vis vise viser åbn åbne hent hente søg søge søger søgte led lede leder efter hvor hvad hvem hvilke hvilken hvilket hvornår hvordan hvorfor
        er var ligger ligge lå står stod har havde have haft får fik få fået kan kunne skal skulle vil ville må måtte bør
        jeg du vi man mig dig os min mit mine din dit dine vores sin sit sine hans hendes deres han hun hende ham
        den det de dem der som en et én og eller men i på fra om til med af for ved hos under over ind ud op ned uden at mod per pr ad
        denne dette disse her lige bare kun gerne venligst tak også igen endnu nu så da når hvis nok måske vist
        blev bliver blive blevet være været gør gøre gjorde gjort lave lavede lavet laver skrev skrevet skriver skrive skrives bruge bruger brugte brugt
        arbejdede arbejdet sagde sagt siger sige sendte sendt sender sende hentet hentede downloadet downloadede gemte gemt gemmer lagde lagt lægge modtog modtaget modtager kom kommer komme
        gav givet giver give tog taget tager tage gik går gå set ser se så mangler mangle tror ved hedder hed kaldt kaldte kaldes handler handlede indeholder stå
        ting noget nogle nogen andre alt alle al hele helt meget mange lidt mere mest flere langt længe cirka ca fil filer filen filerne sammen mellem samt siden før inden inde indeni ikke ej næste kommende aldrig altid ofte allerede stadig fordi mens
        find show me my the a an all every where is are was were i you please can could would of for from to in on at with about by and or that this those these
        which what who when how did do does have has had got get open search look looking some any anything something everything our your we need want made wrote written worked saved sent
        received downloaded file files am be been not next upcoming never always already still because
        """;

    private static readonly HashSet<string> Words = new(TextNormalizer.Words(List), StringComparer.Ordinal);

    public static bool Contains(string word) => Words.Contains(word);
}
