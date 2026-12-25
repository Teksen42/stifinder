using Stifinder.Core.Text;

namespace Stifinder.Core.Tests;

/// <summary>The tests that speak English. They run by themselves, because the language is the same for the whole program.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class InEnglish : ICollectionFixture<InEnglish.Language>
{
    public const string Name = "In English";

    public sealed class Language : IDisposable
    {
        public Language() => Speech.Use(Speech.English);

        public void Dispose() => Speech.Use(Speech.Danish);
    }
}
