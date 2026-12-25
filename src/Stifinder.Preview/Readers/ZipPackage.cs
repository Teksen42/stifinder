using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Preview.Readers;

/// <summary><see cref="Name"/> is only for showing and looking up. Nothing is ever unpacked to disk.</summary>
internal sealed record ZipItem(string Name, long Size, long PackedSize, DateTime? Modified, bool IsEncrypted, int Method, long HeaderOffset)
{
    public bool IsFolder => Name.EndsWith('/') || Name.EndsWith('\\');
}

/// <summary>
/// Reads the list at the end of a zip file. .NET's own ZipArchive reads the whole list into memory first, and a
/// hostile file can have millions of names; this one stops when it has enough.
/// </summary>
internal sealed class ZipPackage
{
    private const uint EndSignature = 0x06054b50;
    private const uint End64Signature = 0x06064b50;
    private const uint End64LocatorSignature = 0x07064b50;
    private const uint ItemSignature = 0x02014b50;
    private const uint LocalSignature = 0x04034b50;
    private const int EndLength = 22;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Encoding OldDanish = CodePagesEncodingProvider.Instance.GetEncoding(850)!;

    private readonly Stream _stream;
    private readonly long _shift;

    private ZipPackage(Stream stream, long shift, List<ZipItem> items, long total)
    {
        _stream = stream;
        _shift = shift;
        Items = items;
        TotalItems = total;
    }

    public IReadOnlyList<ZipItem> Items { get; }

    /// <summary>How many the file says it has. Can be more than <see cref="Items"/>.</summary>
    public long TotalItems { get; }

    /// <param name="stream">Must stay open while items are read.</param>
    /// <exception cref="InvalidDataException">The file is not a zip file, or it is broken.</exception>
    public static ZipPackage Open(Stream stream, int mostItems, CancellationToken cancellationToken)
    {
        try
        {
            var (listStart, listLength, total, listEnd) = FindList(stream);

            // A program that unpacks itself has the zip file after the program, so every position is shifted.
            var shift = listEnd - listLength - listStart;
            if (shift < 0 || listLength < 0 || listStart < 0)
            {
                throw new InvalidDataException(Say("Zip-listen peger uden for filen.", "The list in the zip file points outside the file."));
            }

            var items = new List<ZipItem>();
            stream.Position = listStart + shift;
            using var reader = new BinaryReader(new BufferedStream(new SliceStream(stream, listStart + shift, listLength), 64 * 1024), Encoding.UTF8, leaveOpen: true);
            var left = listLength;
            while (left >= 46 && items.Count < mostItems && items.Count < total)
            {
                cancellationToken.ThrowIfCancellationRequested();
                left -= ReadItem(reader, items);
            }

            return new ZipPackage(stream, shift, items, total);
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."), e);
        }
    }

    public ZipItem? Find(string name) =>
        Items.FirstOrDefault(item => string.Equals(item.Name.Replace('\\', '/'), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The content of one item, and never more than <paramref name="limit"/> bytes of it.</summary>
    /// <exception cref="LimitReachedException">While reading, when the item is longer than the limit.</exception>
    public Stream OpenItem(ZipItem item, long limit)
    {
        if (item.IsEncrypted)
        {
            throw new PreviewProblemException(Say("Filen er beskyttet med adgangskode. Åbn filen for at se den.", "The file is protected with a password. Open the file to see it."));
        }

        var header = new byte[30];
        var at = item.HeaderOffset + _shift;
        if (at < 0 || at > _stream.Length - header.Length)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."));
        }

        _stream.Position = at;
        _stream.ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != LocalSignature)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."));
        }

        var content = at + 30 + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(26)) + BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(28));
        if (item.PackedSize < 0 || content > _stream.Length)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."));
        }

        var packed = new SliceStream(_stream, content, Math.Min(item.PackedSize, _stream.Length - content));
        return new LimitedStream(
            item.Method switch
            {
                0 => packed,
                8 => new DeflateStream(packed, CompressionMode.Decompress),
                _ => throw new InvalidDataException(Say("Zip-filen er pakket på en måde, vi ikke læser.", "The zip file is packed in a way Stifinder does not read.")),
            },
            limit);
    }

    private static (long Start, long Length, long Total, long End) FindList(Stream stream)
    {
        var length = (int)Math.Min(stream.Length, EndLength + ushort.MaxValue);
        var tail = new byte[length];
        stream.Position = stream.Length - length;
        stream.ReadExactly(tail);
        for (var i = length - EndLength; i >= 0; i--)
        {
            var end = tail.AsSpan(i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(end) != EndSignature || BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) > length - i - EndLength)
            {
                continue;
            }

            long total = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
            long listLength = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
            long start = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
            var position = stream.Length - length + i;
            if ((total == ushort.MaxValue || listLength == uint.MaxValue || start == uint.MaxValue)
                && i >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i - 20)) == End64LocatorSignature)
            {
                return FindList64(stream, BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(i - 12)));
            }

            return (start, listLength, total, position);
        }

        throw new InvalidDataException(Say("Filen er ikke en zip-fil.", "The file is not a zip file."));
    }

    private static (long Start, long Length, long Total, long End) FindList64(Stream stream, long position)
    {
        var end = new byte[56];
        if (position < 0 || position > stream.Length - end.Length)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."));
        }

        stream.Position = position;
        stream.ReadExactly(end);
        if (BinaryPrimitives.ReadUInt32LittleEndian(end) != End64Signature)
        {
            throw new InvalidDataException(Say("Zip-filen er ødelagt.", "The zip file is damaged."));
        }

        return (
            BinaryPrimitives.ReadInt64LittleEndian(end.AsSpan(48)),
            BinaryPrimitives.ReadInt64LittleEndian(end.AsSpan(40)),
            BinaryPrimitives.ReadInt64LittleEndian(end.AsSpan(32)),
            position);
    }

    /// <returns>How many bytes the item took in the list.</returns>
    private static int ReadItem(BinaryReader reader, List<ZipItem> items)
    {
        var fixedPart = reader.ReadBytes(46);
        if (fixedPart.Length < 46 || BinaryPrimitives.ReadUInt32LittleEndian(fixedPart) != ItemSignature)
        {
            throw new InvalidDataException(Say("Zip-listen er ødelagt.", "The list in the zip file is damaged."));
        }

        var flags = Short(8);
        var nameBytes = reader.ReadBytes(Short(28));
        var extra = reader.ReadBytes(Short(30));
        var comment = reader.ReadBytes(Short(32));
        long packed = Int(20), size = Int(24), offset = Int(42);
        ReadLargeSizes(extra, ref size, ref packed, ref offset);
        items.Add(new ZipItem(
            Name(nameBytes, isUtf8: (flags & 0x800) != 0),
            size,
            packed,
            Time(Short(14), Short(12)),
            (flags & 1) != 0,
            Short(10),
            offset));
        return 46 + nameBytes.Length + extra.Length + comment.Length;

        ushort Short(int at) => BinaryPrimitives.ReadUInt16LittleEndian(fixedPart.AsSpan(at));
        uint Int(int at) => BinaryPrimitives.ReadUInt32LittleEndian(fixedPart.AsSpan(at));
    }

    private static void ReadLargeSizes(ReadOnlySpan<byte> extra, ref long size, ref long packed, ref long offset)
    {
        while (extra.Length >= 4)
        {
            var id = BinaryPrimitives.ReadUInt16LittleEndian(extra);
            var length = Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(extra[2..]), extra.Length - 4);
            if (id == 1)
            {
                var field = extra.Slice(4, length);
                Take(ref size, ref field);
                Take(ref packed, ref field);
                Take(ref offset, ref field);
                return;
            }

            extra = extra[(4 + length)..];
        }

        static void Take(ref long value, ref ReadOnlySpan<byte> field)
        {
            if (value == uint.MaxValue && field.Length >= 8)
            {
                value = BinaryPrimitives.ReadInt64LittleEndian(field);
                field = field[8..];
            }
        }
    }

    private static string Name(byte[] bytes, bool isUtf8)
    {
        string name;
        try
        {
            name = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            name = (isUtf8 ? Encoding.UTF8 : OldDanish).GetString(bytes);
        }

        // Letters that turn the direction of the text can make "exe" look like "pdf".
        return string.Concat(name.Where(letter => !char.IsControl(letter) && char.GetUnicodeCategory(letter) != UnicodeCategory.Format));
    }

    private static DateTime? Time(int date, int time)
    {
        try
        {
            return new DateTime(1980 + (date >> 9), (date >> 5) & 15, date & 31, time >> 11, (time >> 5) & 63, Math.Min((time & 31) * 2, 59), DateTimeKind.Local);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
