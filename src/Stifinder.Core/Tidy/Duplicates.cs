using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Stifinder.Core.Windows;

namespace Stifinder.Core.Tidy;

/// <summary>A file with exactly the same content as <paramref name="Original"/>, which is the one to keep.</summary>
internal sealed record Duplicate(LooseFile Copy, LooseFile Original);

internal static partial class Duplicates
{
    private const int FirstPart = 64 * 1024;

    /// <summary>
    /// Compares size first, then the first 64 KB, then everything, so big files are read to the end only when they are
    /// likely to be equal. Files that are only in the cloud are left out, because reading them would download them.
    /// </summary>
    public static async Task<IReadOnlyList<Duplicate>> FindAsync(IEnumerable<LooseFile> files, CancellationToken cancellationToken)
    {
        var found = new List<Duplicate>();
        foreach (var sameSize in files.Where(file => file.IsWhole && file.Size > 0 && !file.CloudOnly).GroupBy(file => file.Size).Where(group => group.Count() > 1))
        {
            foreach (var sameStart in await GroupByHashAsync(sameSize, FirstPart, cancellationToken).ConfigureAwait(false))
            {
                var equal = sameSize.Key <= FirstPart
                    ? [sameStart]
                    : await GroupByHashAsync(sameStart, long.MaxValue, cancellationToken).ConfigureAwait(false);
                foreach (var group in equal)
                {
                    var original = group
                        .OrderBy(file => CopyMarks(file.Name))
                        .ThenBy(file => file.ModifiedUtc)
                        .ThenBy(file => file.Name.Length)
                        .ThenBy(file => file.Name, StringComparer.OrdinalIgnoreCase)
                        .First();
                    found.AddRange(group.Where(file => file != original).Select(file => new Duplicate(file, original)));
                }
            }
        }

        return found;
    }

    private static async Task<List<List<LooseFile>>> GroupByHashAsync(IEnumerable<LooseFile> files, long bytes, CancellationToken cancellationToken)
    {
        var groups = new Dictionary<string, List<LooseFile>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (await HashAsync(file.Path, bytes, cancellationToken).ConfigureAwait(false) is { } hash)
            {
                if (!groups.TryGetValue(hash, out var group))
                {
                    groups[hash] = group = [];
                }

                group.Add(file);
            }
        }

        return [.. groups.Values.Where(group => group.Count > 1)];
    }

    private static async Task<string?> HashAsync(string path, long bytes, CancellationToken cancellationToken)
    {
        try
        {
            // OneDrive can have let go of the file since the folder was read.
            if (CloudFiles.IsCloudOnly(File.GetAttributes(path)))
            {
                return null;
            }

            await using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[FirstPart];
            for (var left = bytes; left > 0;)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, buffer.Length)), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                hash.AppendData(buffer, 0, read);
                left -= read;
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // Not readable, so nobody can say that it is a copy.
        }
    }

    private static int CopyMarks(string name) => CopyMark().Count(Path.GetFileNameWithoutExtension(name));

    [GeneratedRegex(@"\(\d+\)|\b(kopi|copy)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CopyMark();
}
