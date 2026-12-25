namespace Stifinder.Core.Model;

public static class FileKinds
{
    private static readonly Dictionary<string, FileKind> ByExtension = Build();

    /// <param name="extension">With or without the dot, any casing.</param>
    public static FileKind FromExtension(string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        return ByExtension.GetValueOrDefault(extension.TrimStart('.').ToLowerInvariant(), FileKind.Other);
    }

    public static string DanishName(FileKind kind) => kind switch
    {
        FileKind.Folder => "Mappe",
        FileKind.Pdf => "PDF",
        FileKind.Document => "Dokument",
        FileKind.Spreadsheet => "Regneark",
        FileKind.Presentation => "Præsentation",
        FileKind.Text => "Tekst",
        FileKind.Code => "Kode",
        FileKind.Image => "Billede",
        FileKind.Video => "Video",
        FileKind.Audio => "Lyd",
        FileKind.Archive => "Zip-fil",
        FileKind.Installer => "Program",
        _ => "Fil",
    };

    private static Dictionary<string, FileKind> Build()
    {
        var map = new Dictionary<string, FileKind>(StringComparer.Ordinal);
        Add(FileKind.Pdf, "pdf");
        Add(FileKind.Document, "doc docx docm dotx odt rtf pages tex epub");
        Add(FileKind.Spreadsheet, "xls xlsx xlsm xltx ods csv tsv numbers");
        Add(FileKind.Presentation, "ppt pptx pptm potx odp key");
        Add(FileKind.Text, "txt md markdown log eml msg ics");
        Add(FileKind.Code, "cs java kt kts js jsx ts tsx mjs cjs py c h cpp hpp rs go rb php swift dart sql html htm css scss json xml yml yaml toml ini gradle sh ps1 bat cmd ipynb csproj sln slnx xaml r m vue svelte bicep tf");
        Add(FileKind.Image, "png jpg jpeg gif webp bmp tif tiff heic svg ico psd avif drawio");
        Add(FileKind.Video, "mp4 mov mkv avi webm wmv m4v");
        Add(FileKind.Audio, "mp3 wav m4a flac ogg aac wma");
        Add(FileKind.Archive, "zip rar 7z tar gz tgz bz2 xz jar iso");
        Add(FileKind.Installer, "exe msi msix msixbundle appx dmg pkg apk");
        return map;

        void Add(FileKind kind, string extensions)
        {
            foreach (var extension in extensions.Split(' '))
            {
                map.Add(extension, kind);
            }
        }
    }
}
