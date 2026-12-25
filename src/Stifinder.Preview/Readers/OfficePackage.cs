using System.Globalization;
using System.IO;
using System.Xml;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <summary>The text of a Word document or a slide show. <see cref="Pages"/> is null when the file does not say.</summary>
internal sealed record OfficeText(IReadOnlyList<DocBlock> Blocks, int? Pages, bool IsCut);

/// <summary>A Word, Excel or PowerPoint file: a zip file with XML inside. Macros and pictures are never touched.</summary>
internal sealed class OfficePackage
{
    /// <summary>What one part may unpack to. A normal document is far below this.</summary>
    private const long MostPerPart = 48 * 1024 * 1024;
    private const int MostParts = 20_000;

    /// <summary>Real documents stay below thirty, also with text boxes inside tables inside text boxes.</summary>
    private const int DeepestXml = 256;

    private readonly ZipPackage _zip;
    private readonly CancellationToken _cancellationToken;

    private OfficePackage(ZipPackage zip, CancellationToken cancellationToken)
    {
        _zip = zip;
        _cancellationToken = cancellationToken;
    }

    /// <summary>
    /// Opens the file and runs the reader. Everything a broken file can throw comes out as
    /// <see cref="InvalidDataException"/> or <see cref="PreviewProblemException"/>.
    /// </summary>
    public static T Read<T>(Stream stream, Func<OfficePackage, T> read, CancellationToken cancellationToken)
    {
        ThrowIfOldFormat(stream);
        try
        {
            return read(new OfficePackage(ZipPackage.Open(stream, MostParts, cancellationToken), cancellationToken));
        }
        catch (Exception e) when (e is XmlException or FormatException or OverflowException or ArgumentException or InvalidOperationException or LimitReachedException)
        {
            throw new InvalidDataException(Say("Dokumentet er ødelagt.", "The document is damaged."), e);
        }
    }

    public string MainPart()
    {
        var main = Relations("").Values.FirstOrDefault(relation => relation.Type.EndsWith("/officeDocument", StringComparison.Ordinal));
        return main?.Target ?? throw new InvalidDataException(Say("Dokumentet mangler sit indhold.", "The document has no contents."));
    }

    /// <summary>What a part points to, by id. Targets inside the file are full names; links are the address as written.</summary>
    public Dictionary<string, Relation> Relations(string part)
    {
        var folder = part.LastIndexOf('/') is >= 0 and var slash ? part[..(slash + 1)] : "";
        var relations = new Dictionary<string, Relation>(StringComparer.Ordinal);
        using var reader = OpenPart($"{folder}_rels/{part[folder.Length..]}.rels");
        while (reader is not null && relations.Count < MostParts && Next(reader))
        {
            if (reader is { NodeType: XmlNodeType.Element, LocalName: "Relationship" }
                && reader.GetAttribute("Id") is { } id && reader.GetAttribute("Target") is { } target)
            {
                var type = reader.GetAttribute("Type") ?? "";
                var isLink = type.EndsWith("/hyperlink", StringComparison.Ordinal);
                relations[id] = new Relation(type, isLink ? target : Resolve(folder, target));
            }
        }

        return relations;
    }

    /// <summary>Null when the file has no such part.</summary>
    public XmlReader? OpenPart(string name)
    {
        var item = _zip.Find(name);
        if (item is null)
        {
            return null;
        }

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MostPerPart,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        };
        return new ShallowXmlReader(XmlReader.Create(_zip.OpenItem(item, MostPerPart), settings), DeepestXml);
    }

    /// <summary><see cref="XmlReader.Read"/> that can be stopped.</summary>
    public bool Next(XmlReader reader)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        return reader.Read();
    }

    /// <summary>The page count Word wrote when the file was saved.</summary>
    public int? SavedPageCount()
    {
        try
        {
            using var reader = OpenPart("docProps/app.xml");
            while (reader is not null && Next(reader))
            {
                if (reader is { NodeType: XmlNodeType.Element, LocalName: "Pages" })
                {
                    return int.TryParse(reader.ReadElementContentAsString(), NumberStyles.None, CultureInfo.InvariantCulture, out var pages) && pages > 0 ? pages : null;
                }
            }
        }
        catch (Exception e) when (e is XmlException or InvalidDataException or IOException)
        {
            // The text matters more than the count.
        }

        return null;
    }

    private static string Resolve(string folder, string target)
    {
        if (target.StartsWith('/'))
        {
            return target[1..];
        }

        var parts = new List<string>(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (var step in target.Split('/'))
        {
            if (step == ".." && parts.Count > 0)
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else if (step is not (".." or "." or ""))
            {
                parts.Add(step);
            }
        }

        return string.Join('/', parts);
    }

    private static void ThrowIfOldFormat(Stream stream)
    {
        // Office packs a file with a password in the same shell as the old formats.
        ReadOnlySpan<byte> oldShell = [0xD0, 0xCF, 0x11, 0xE0];
        Span<byte> start = stackalloc byte[4];
        stream.Position = 0;
        var isOld = stream.ReadAtLeast(start, 4, throwOnEndOfStream: false) == 4 && start.SequenceEqual(oldShell);
        stream.Position = 0;
        if (isOld)
        {
            throw new PreviewProblemException(Say(
                "Filen er beskyttet med adgangskode eller gemt i et ældre format. Åbn filen for at se den.",
                "The file is protected with a password or saved in an older format. Open the file to see it."));
        }
    }
}

internal sealed record Relation(string Type, string Target);
