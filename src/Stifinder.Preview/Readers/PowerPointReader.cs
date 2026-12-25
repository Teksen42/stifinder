using System.Globalization;
using System.IO;
using System.Xml;
using Stifinder.Preview.Content;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <summary>The text of each slide, in the order of the show.</summary>
internal static class PowerPointReader
{
    private const int MostSlides = 200;
    private const int MostLetters = 200_000;

    public static OfficeText Read(Stream stream, CancellationToken cancellationToken) =>
        OfficePackage.Read(stream, Read, cancellationToken);

    private static OfficeText Read(OfficePackage package)
    {
        var main = package.MainPart();
        var relations = package.Relations(main);
        var slides = new List<string>();
        using (var reader = package.OpenPart(main) ?? throw new InvalidDataException(Say("Præsentationen mangler sit indhold.", "The presentation has no contents.")))
        {
            while (package.Next(reader) && slides.Count < 10_000)
            {
                if (reader is not { NodeType: XmlNodeType.Element, LocalName: "sldId" })
                {
                    continue;
                }

                while (reader.MoveToNextAttribute())
                {
                    // Both "id" and "r:id" are here, and only the second one has a prefix.
                    if (reader.LocalName == "id" && reader.Prefix.Length > 0 && relations.TryGetValue(reader.Value, out var relation))
                    {
                        slides.Add(relation.Target);
                    }
                }
            }
        }

        var blocks = new List<DocBlock>();
        var letters = 0;
        var shown = 0;
        foreach (var slide in slides.Take(MostSlides).TakeWhile(_ => letters < MostLetters))
        {
            shown++;
            blocks.Add(new DocBlock(BlockKind.Label, [new DocSpan("Slide " + shown.ToString(CultureInfo.InvariantCulture))], shown - 1));
            var before = blocks.Count;
            try
            {
                letters += ReadSlide(package, slide, blocks);
            }
            catch (Exception e) when (e is XmlException or LimitReachedException or InvalidDataException)
            {
                blocks.Add(new DocBlock(BlockKind.Paragraph, [new DocSpan(Say("Sliden kan ikke læses.", "The slide cannot be read."), SpanStyle.Italic)]));
            }

            if (blocks.Count == before)
            {
                blocks.Add(new DocBlock(BlockKind.Paragraph, [new DocSpan(Say("Ingen tekst", "No text"), SpanStyle.Italic)]));
            }
        }

        return new OfficeText(blocks, slides.Count, shown < slides.Count);
    }

    private static int ReadSlide(OfficePackage package, string part, List<DocBlock> blocks)
    {
        using var reader = package.OpenPart(part);
        if (reader is null)
        {
            return 0;
        }

        var titleAt = blocks.Count;
        var placeholder = "";
        var level = 0;
        var letters = 0;
        var spans = new List<DocSpan>();
        package.Next(reader);
        while (!reader.EOF && letters < MostLetters)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.LocalName)
                {
                    case "Fallback":
                        reader.Skip();
                        continue;
                    case "sp" or "graphicFrame":
                        placeholder = "";
                        break;
                    case "ph":
                        placeholder = reader.GetAttribute("type") ?? "body";
                        break;
                    case "p" when reader.NamespaceURI.EndsWith("/main", StringComparison.Ordinal):
                        spans = [];
                        level = 0;
                        break;
                    case "pPr":
                        level = int.TryParse(reader.GetAttribute("lvl"), NumberStyles.None, CultureInfo.InvariantCulture, out var given) ? Math.Min(given, 6) : 0;
                        break;
                    case "br":
                        spans.Add(new DocSpan("\n"));
                        break;
                    case "t":
                        var text = reader.ReadElementContentAsString();
                        letters += text.Length;
                        spans.Add(new DocSpan(text));
                        continue;
                }
            }
            else if (reader is { NodeType: XmlNodeType.EndElement, LocalName: "p" } && spans.Any(span => !string.IsNullOrWhiteSpace(span.Text)))
            {
                if (placeholder is "title" or "ctrTitle")
                {
                    blocks.Insert(titleAt++, new DocBlock(BlockKind.Heading, spans, 2));
                }
                else if (placeholder is not ("sldNum" or "dt" or "ftr"))
                {
                    blocks.Add(placeholder == "body"
                        ? new DocBlock(BlockKind.ListItem, spans, level, "•")
                        : new DocBlock(BlockKind.Paragraph, spans));
                }

                spans = [];
            }

            package.Next(reader);
        }

        return letters;
    }
}
