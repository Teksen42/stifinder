using Stifinder.Core.Model;
using Stifinder.Preview.Files;

namespace Stifinder.Preview.Content;

internal enum PreviewChoice
{
    /// <summary>No preview: the icon and the facts.</summary>
    Icon,
    Picture,
    Pdf,
    Word,
    Excel,
    PowerPoint,
    Csv,
    Markdown,
    Text,
    Zip,
    Media,
    Folder,

    /// <summary>A name we do not know. Shown as text when it turns out to be text.</summary>
    Unknown,
}

internal static class PreviewChoices
{
    public static PreviewChoice For(PreviewItem item) => item.Extension switch
    {
        _ when item.IsFolder => PreviewChoice.Folder,
        "docx" or "docm" or "dotx" => PreviewChoice.Word,
        "xlsx" or "xlsm" or "xltx" => PreviewChoice.Excel,
        "pptx" or "pptm" or "potx" => PreviewChoice.PowerPoint,
        "csv" or "tsv" => PreviewChoice.Csv,
        "md" or "markdown" => PreviewChoice.Markdown,
        "zip" or "jar" => PreviewChoice.Zip,
        "svg" or "drawio" or "tex" or "bib" => PreviewChoice.Text,

        // Shortcuts and programs have nothing to read, and Outlook's own format is not text.
        "lnk" or "dll" or "sys" or "msg" => PreviewChoice.Icon,
        _ => item.Kind switch
        {
            FileKind.Pdf => PreviewChoice.Pdf,
            FileKind.Image => PreviewChoice.Picture,
            FileKind.Text or FileKind.Code => PreviewChoice.Text,
            FileKind.Audio or FileKind.Video => PreviewChoice.Media,
            FileKind.Other => PreviewChoice.Unknown,
            _ => PreviewChoice.Icon,
        },
    };
}
