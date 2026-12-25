using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Stifinder.Core.Indexing;

/// <summary>How a reading in the reading process came out.</summary>
internal enum ReadingStatus : byte
{
    Read,
    CloudOnly,

    /// <summary>Locked by another program, or gone. Says nothing about the file.</summary>
    Passing,

    /// <summary>A PDF with a password. Not broken, and not something text recognition can help with.</summary>
    Encrypted,
    Broken,
}

/// <summary>What the program asks the reading process for.</summary>
/// <param name="IsPicture">Text recognition, and not the text that is already in the file.</param>
internal sealed record ReadingRequest(bool IsPicture, string Path, FileReader Reader, ReadLimits Limits);

/// <param name="Error">The name of the exception, for the log. Never its message, which can quote the file.</param>
internal sealed record ReadingReply(ReadingStatus Status, string Text, bool LooksScanned, string Error, int HResult);

/// <summary>
/// The file could not be read, and it was the reading process that found out. Carries what the log needs and nothing
/// from inside the file.
/// </summary>
internal sealed class ReadingFailedException : Exception
{
    public ReadingFailedException(string kind, int hresult, bool isEncrypted = false)
        : base(kind)
    {
        Kind = kind;
        IsEncrypted = isEncrypted;
        HResult = hresult;
    }

    /// <summary>The name of the exception in the reading process, or why there is none.</summary>
    public string Kind { get; }

    public bool IsEncrypted { get; }
}

/// <summary>
/// The few bytes that go between the program and its reading process. Lengths first, and every length is checked
/// against a limit before anything is set aside for it, in both directions: the reading process works on files made by
/// strangers, so the program believes nothing it says without checking.
/// </summary>
internal static class ReadingProtocol
{
    private const int LongestPath = 40_000;
    private const int LongestError = 200;

    public static void Write(Stream stream, ReadingRequest request)
    {
        var buffer = new MemoryStream();
        buffer.WriteByte(request.IsPicture ? (byte)1 : (byte)0);
        WriteInt(buffer, (int)request.Reader);
        WriteInt(buffer, request.Limits.MaxCharacters);
        WriteInt(buffer, request.Limits.MaxPdfPages);
        WriteInt(buffer, request.Limits.MaxScannedPages);
        WriteLong(buffer, request.Limits.EnoughTime.Ticks);
        WriteLong(buffer, request.Limits.MaxUnpackedBytes);
        WriteText(buffer, request.Path);
        Send(stream, buffer);
    }

    /// <summary>Null when the other end has closed.</summary>
    public static ReadingRequest? ReadRequest(Stream stream)
    {
        var first = stream.ReadByte();
        if (first < 0)
        {
            return null;
        }

        var reader = (FileReader)ReadInt(stream);
        var limits = new ReadLimits
        {
            MaxCharacters = Math.Clamp(ReadInt(stream), 0, 4_000_000),
            MaxPdfPages = Math.Max(0, ReadInt(stream)),
            MaxScannedPages = Math.Max(0, ReadInt(stream)),
            EnoughTime = TimeSpan.FromTicks(Math.Clamp(ReadLong(stream), 0, TimeSpan.FromHours(1).Ticks)),
            MaxUnpackedBytes = Math.Max(0, ReadLong(stream)),
        };
        var path = ReadText(stream, LongestPath);
        return Enum.IsDefined(reader) && reader != FileReader.None && first <= 1
            ? new ReadingRequest(first == 1, path, reader, limits)
            : throw new InvalidDataException("Not a request.");
    }

    public static void Write(Stream stream, ReadingReply reply)
    {
        var buffer = new MemoryStream();
        buffer.WriteByte((byte)reply.Status);
        buffer.WriteByte(reply.LooksScanned ? (byte)1 : (byte)0);
        WriteInt(buffer, reply.HResult);
        WriteText(buffer, reply.Error.Length > LongestError ? reply.Error[..LongestError] : reply.Error);
        WriteText(buffer, reply.Text);
        Send(stream, buffer);
    }

    /// <param name="maxCharacters">The longest text that was asked for. A longer one is not from our reading process.</param>
    public static ReadingReply ReadReply(Stream stream, int maxCharacters)
    {
        var status = stream.ReadByte();
        var scanned = stream.ReadByte();
        if (status < 0 || scanned < 0)
        {
            throw new EndOfStreamException();
        }

        var hresult = ReadInt(stream);
        var error = ReadText(stream, LongestError);
        var text = ReadText(stream, maxCharacters);
        return Enum.IsDefined((ReadingStatus)status) && scanned <= 1
            ? new ReadingReply((ReadingStatus)status, text, scanned == 1, error, hresult)
            : throw new InvalidDataException("Not a reply.");
    }

    private static void Send(Stream stream, MemoryStream buffer)
    {
        // In one piece, so the other end never sees half a message from a process that was stopped.
        stream.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
        stream.Flush();
    }

    private static void WriteInt(Stream stream, int value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    private static void WriteLong(Stream stream, long value)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    /// <summary>
    /// The characters as they are, two bytes each. A file name on Windows can hold half a character pair, which no
    /// encoding would carry over, and then the file could not be found by the name that arrived.
    /// </summary>
    private static void WriteText(Stream stream, string text)
    {
        WriteInt(stream, text.Length);
        stream.Write(MemoryMarshal.AsBytes(text.AsSpan()));
    }

    private static int ReadInt(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadInt32LittleEndian(bytes);
    }

    private static long ReadLong(Stream stream)
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        stream.ReadExactly(bytes);
        return BinaryPrimitives.ReadInt64LittleEndian(bytes);
    }

    private static string ReadText(Stream stream, int maxCharacters)
    {
        var length = ReadInt(stream);
        if (length < 0 || length > maxCharacters)
        {
            throw new InvalidDataException("Longer than what was asked for.");
        }

        return string.Create(length, stream, static (characters, from) => from.ReadExactly(MemoryMarshal.AsBytes(characters)));
    }
}
