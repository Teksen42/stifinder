using System.Windows.Markup;
using Stifinder.Core.Text;

namespace Stifinder.Preview.Text;

/// <summary>A text in the window in both languages: <c>{s:Say 'Vis i mappe', 'Show in folder'}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class SayExtension(string danish, string english) : MarkupExtension
{
    [ConstructorArgument("danish")]
    public string Danish { get; set; } = danish;

    [ConstructorArgument("english")]
    public string English { get; set; } = english;

    public override object ProvideValue(IServiceProvider serviceProvider) => Speech.Say(Danish, English);
}
