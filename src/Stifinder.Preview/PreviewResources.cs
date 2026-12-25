namespace Stifinder.Preview;

/// <summary>
/// Brushes the pane needs beyond the Fluent theme. Each has a light and a dark default, and a brush with the same
/// name in the window's or the application's resources wins over it.
/// </summary>
public static class PreviewResources
{
    public const string Keyword = "Stifinder.Preview.Keyword";
    public const string CodeString = "Stifinder.Preview.String";
    public const string CodeNumber = "Stifinder.Preview.Number";
    public const string CodeName = "Stifinder.Preview.Name";
    public const string Comment = "Stifinder.Preview.Comment";

    /// <summary>The darker squares behind a transparent picture.</summary>
    public const string Checker = "Stifinder.Preview.Checker";

    /// <summary>The small panels that float over a picture, a page or a video.</summary>
    public const string Glass = "Stifinder.Preview.Glass";
    public const string GlassEdge = "Stifinder.Preview.GlassEdge";

    /// <summary>The page behind a PDF file. White in both themes, as the file was made.</summary>
    public const string Paper = "Stifinder.Preview.Paper";
}
