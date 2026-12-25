using System.IO.Compression;
using System.Xml;

namespace Stifinder.Core.Indexing;

/// <summary>Thrown when a file unpacks to more than we want to read. The text found so far is kept.</summary>
internal class TooMuchException : IOException;

/// <summary>Thrown when one part of a file is larger than we want to read. The other parts can still be read.</summary>
internal sealed class PartTooLargeException : TooMuchException;

/// <summary>The parts of an Office file. Counts what is unpacked, so a tiny file cannot fill the memory.</summary>
internal sealed class Unpacker(Stream stream, long maxBytes, CancellationToken cancellationToken) : IDisposable
{
    /// <summary>
    /// The most that is read of one XML part. One name or attribute has to be held in memory as a whole, however long it
    /// is, so this is also the largest thing a hostile file can make the reader hold.
    /// </summary>
    public const long LargestXmlPart = 16 * 1024 * 1024;

    /// <summary>Real documents stay below twenty. Every open element costs memory until it is closed.</summary>
    public const int DeepestXml = 256;

    private readonly ZipArchive _zip = new(stream, ZipArchiveMode.Read, leaveOpen: true);
    private long _unpacked;

    public IEnumerable<ZipArchiveEntry> Parts => _zip.Entries;

    public ZipArchiveEntry? Find(string name) => _zip.GetEntry(name);

    public Stream Open(ZipArchiveEntry part, long maxBytes = long.MaxValue) => new CountingStream(this, part.Open(), maxBytes);

    /// <summary>Use <see cref="Next"/> and not Read on the reader, so the depth is watched too.</summary>
    public XmlReader OpenXml(ZipArchiveEntry part) => XmlReader.Create(Open(part, LargestXmlPart), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CloseInput = true,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CheckCharacters = false,
    });

    public byte[] ReadAll(ZipArchiveEntry part, int maxLength)
    {
        using var content = Open(part);
        using var memory = new MemoryStream();
        var buffer = new byte[32 * 1024];
        int read;
        while (memory.Length < maxLength && (read = content.Read(buffer)) > 0)
        {
            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    /// <summary>Moves to the next node. False at the end of the part.</summary>
    public static bool Next(XmlReader xml)
    {
        if (!xml.Read())
        {
            return false;
        }

        return xml.Depth > DeepestXml ? throw new TooMuchException() : true;
    }

    public void Dispose() => _zip.Dispose();

    private sealed class CountingStream(Unpacker owner, Stream inner, long maxBytes) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            owner.CheckStop();
            var read = inner.Read(buffer);
            owner._unpacked += read;
            _read += read;
            return owner._unpacked > owner.MaxBytes ? throw new TooMuchException()
                : _read > maxBytes ? throw new PartTooLargeException()
                : read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private long MaxBytes => maxBytes;

    private void CheckStop() => cancellationToken.ThrowIfCancellationRequested();
}
