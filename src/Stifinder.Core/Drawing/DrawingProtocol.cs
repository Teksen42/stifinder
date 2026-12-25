using System.Runtime.InteropServices;
using Stifinder.Core.Indexing;

namespace Stifinder.Core.Drawing;

/// <summary>What a drawing process can be asked for. The numbers follow after the ones of <see cref="ReadingProtocol"/>.</summary>
internal enum DrawingKind : byte
{
    PdfOpen = 10,
    PdfPage = 11,
    Picture = 12,
    Sound = 13,
    Video = 14,
}

internal enum DrawingStatus : byte
{
    Done,
    CloudOnly,

    /// <summary>Gone, or locked by another program.</summary>
    Passing,
    Password,
    Empty,
    Broken,

    /// <summary>A picture of a kind Windows has no codec for.</summary>
    Unknown,

    /// <summary>A picture that would take minutes to read, however small it is to be shown.</summary>
    TooLarge,
}

/// <param name="Path">The file, as a full path. The process opens it itself, by the same rules as the program.</param>
internal sealed record DrawingRequest(DrawingKind Kind, string Path)
{
    public int Page { get; init; }

    /// <summary>The widest picture that may come back, in pixels.</summary>
    public int Width { get; init; }

    public int Height { get; init; }

    /// <summary>The largest file that is kept in memory between two pages. A larger one is opened again for each.</summary>
    public long KeepInMemory { get; init; }
}

/// <param name="Pixels">Rows from the top, four bytes each: blue, green, red and how solid. Can be longer than the picture.</param>
internal sealed record DrawnPixels(int Width, int Height, bool IsTransparent, byte[] Pixels)
{
    public int Length => Width * Height * 4;
}

internal sealed record DrawingReply(DrawingStatus Status)
{
    public double[] Numbers { get; init; } = [];

    public string[] Texts { get; init; } = [];

    public DrawnPixels? Picture { get; init; }
}

/// <summary>
/// What goes between the window and the process that draws for it. The process works on files made by strangers, so the
/// window believes nothing it says: a picture is raw pixels and not a file to be decoded once more, and its size is
/// checked against what was asked for before any memory is set aside.
/// </summary>
internal static class DrawingProtocol
{
    /// <summary>The pages that are measured, and one for how many there are.</summary>
    public const int MostNumbers = 401;
    private const int MostTexts = 4;

    public static bool IsRequest(int first) => first is >= (int)DrawingKind.PdfOpen and <= byte.MaxValue;

    public static void Write(Stream stream, DrawingRequest request)
    {
        var buffer = new MemoryStream();
        buffer.WriteByte((byte)request.Kind);
        ReadingProtocol.WriteInt(buffer, request.Page);
        ReadingProtocol.WriteInt(buffer, request.Width);
        ReadingProtocol.WriteInt(buffer, request.Height);
        ReadingProtocol.WriteLong(buffer, request.KeepInMemory);
        ReadingProtocol.WriteText(buffer, request.Path);
        ReadingProtocol.Send(stream, buffer);
    }

    public static DrawingRequest ReadRequest(int first, Stream stream)
    {
        var page = ReadingProtocol.ReadInt(stream);
        var width = ReadingProtocol.ReadInt(stream);
        var height = ReadingProtocol.ReadInt(stream);
        var keep = ReadingProtocol.ReadLong(stream);
        var path = ReadingProtocol.ReadText(stream, ReadingProtocol.LongestPath);
        return Enum.IsDefined((DrawingKind)first) && page >= 0 && width > 0 && height > 0 && (long)width * height <= DrawingLimits.MostPixels
            ? new DrawingRequest((DrawingKind)first, path) { Page = page, Width = width, Height = height, KeepInMemory = keep }
            : throw new InvalidDataException("Not a request.");
    }

    public static void Write(Stream stream, DrawingReply reply)
    {
        var buffer = new MemoryStream();
        buffer.WriteByte((byte)reply.Status);
        ReadingProtocol.WriteInt(buffer, reply.Numbers.Length);
        buffer.Write(MemoryMarshal.AsBytes(reply.Numbers.AsSpan()));
        ReadingProtocol.WriteInt(buffer, reply.Texts.Length);
        foreach (var text in reply.Texts)
        {
            ReadingProtocol.WriteText(buffer, text.Length > ReadingProtocol.LongestError ? text[..ReadingProtocol.LongestError] : text);
        }

        if (reply.Picture is not { } picture)
        {
            buffer.WriteByte(0);
            ReadingProtocol.Send(stream, buffer);
            return;
        }

        buffer.WriteByte(picture.IsTransparent ? (byte)2 : (byte)1);
        ReadingProtocol.WriteInt(buffer, picture.Width);
        ReadingProtocol.WriteInt(buffer, picture.Height);
        ReadingProtocol.WriteInt(buffer, picture.Length);
        ReadingProtocol.Send(stream, buffer);
        stream.Write(picture.Pixels, 0, picture.Length);
        stream.Flush();
    }

    /// <param name="rent">Gives the memory for the pixels, once their number has been checked.</param>
    /// <exception cref="InvalidDataException">It is not an answer to what was asked.</exception>
    public static DrawingReply ReadReply(Stream stream, DrawingRequest request, Func<int, byte[]>? rent = null)
    {
        var status = stream.ReadByte();
        if (status < 0)
        {
            throw new EndOfStreamException();
        }

        var numbers = new double[Count(MostNumbers)];
        stream.ReadExactly(MemoryMarshal.AsBytes(numbers.AsSpan()));
        var texts = new string[Count(MostTexts)];
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = ReadingProtocol.ReadText(stream, ReadingProtocol.LongestError);
        }

        if (!Enum.IsDefined((DrawingStatus)status))
        {
            throw new InvalidDataException("Not a reply.");
        }

        return new DrawingReply((DrawingStatus)status) { Numbers = numbers, Texts = texts, Picture = Picture() };

        int Count(int most) => ReadingProtocol.ReadInt(stream) is var count && count >= 0 && count <= most ? count : throw new InvalidDataException("More than what was asked for.");

        DrawnPixels? Picture()
        {
            var kind = stream.ReadByte();
            if (kind == 0)
            {
                return null;
            }

            var width = ReadingProtocol.ReadInt(stream);
            var height = ReadingProtocol.ReadInt(stream);
            var length = ReadingProtocol.ReadInt(stream);
            if (kind is not (1 or 2) || width <= 0 || height <= 0 || width > request.Width || height > request.Height || length != (long)width * height * 4)
            {
                throw new InvalidDataException("Not the picture that was asked for.");
            }

            var pixels = rent?.Invoke(length) ?? new byte[length];
            stream.ReadExactly(pixels, 0, length);
            return new DrawnPixels(width, height, kind == 2, pixels);
        }
    }
}
