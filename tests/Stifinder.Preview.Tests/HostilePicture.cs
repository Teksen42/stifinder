namespace Stifinder.Preview.Tests;

/// <summary>Small pictures written by hand to keep the program that shows them busy. They can do nothing else.</summary>
internal static class HostilePicture
{
    /// <summary>
    /// A grey progressive JPEG with nothing on it. It is allowed to come in as many passes as it likes, and each one goes
    /// over the whole picture again.
    /// </summary>
    public static string ManyPasses(string path, int side, int passes)
    {
        using var file = File.Create(path);
        file.Write([0xFF, 0xD8]);
        Part(file, 0xDB, [0, .. Enumerable.Repeat((byte)1, 64)]);
        Part(file, 0xC2, [8, (byte)(side >> 8), (byte)side, (byte)(side >> 8), (byte)side, 1, 1, 0x11, 0]);
        byte[] oneCode = [1, .. new byte[15]];
        Part(file, 0xC4, [0x00, .. oneCode, 0]);
        Part(file, 0xC4, [0x10, .. oneCode, 0xE0]); // the next 16384 blocks and more are empty

        var bits = new List<bool>();
        for (var blocks = (long)((side + 7) / 8) * ((side + 7) / 8); blocks > 0; blocks -= 32767)
        {
            bits.Add(false);
            bits.AddRange(Enumerable.Repeat(true, 14));
        }

        while (bits.Count % 8 != 0)
        {
            bits.Add(true);
        }

        var empty = new List<byte>();
        for (var i = 0; i < bits.Count; i += 8)
        {
            var value = 0;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value * 2) + (bits[i + bit] ? 1 : 0);
            }

            empty.Add((byte)value);
            if (value == 0xFF)
            {
                empty.Add(0);
            }
        }

        var pass = empty.ToArray();
        for (var i = 0; i < passes; i++)
        {
            var part = (byte)(1 + (i % 63));
            Part(file, 0xDA, [1, 1, 0x00, part, part, 0]);
            file.Write(pass);
        }

        file.Write([0xFF, 0xD9]);
        return path;
    }

    /// <summary>An animation of one pixel with millions of pictures in it.</summary>
    public static string ManyFrames(string path, int frames)
    {
        using var file = File.Create(path);
        file.Write("GIF89a"u8);
        file.Write([1, 0, 1, 0, 0x80, 0, 0, 0, 0, 0, 255, 255, 255]);
        for (var i = 0; i < frames; i++)
        {
            file.Write([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0]);
        }

        file.WriteByte(0x3B);
        return path;
    }

    private static void Part(Stream file, byte marker, byte[] content)
    {
        var length = content.Length + 2;
        file.Write([0xFF, marker, (byte)(length >> 8), (byte)length]);
        file.Write(content);
    }
}
