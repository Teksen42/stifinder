using System.Text;

namespace Stifinder.Fixtures;

/// <summary>
/// A messy folder that is the same every time for the same seed: names that only differ in case, "(2)" names, copies,
/// empty and read-only files, and subfolders that already have files with the names a tidy-up wants to use.
/// </summary>
public static class RandomTree
{
    private static readonly string[] Words = ["rapport", "Faktura", "noter", "billede", "KONTRAKT", "Løn", "skærmbillede", "cv", "budget 2026", "ændringer"];
    private static readonly string[] Extensions = [".pdf", ".docx", ".txt", ".PNG", ".xlsx", ".zip", ".cs", ".mp4", "", ".PDF"];
    private static readonly string[] Endings = ["", "", "", " (1)", " (2)", " - Kopi", "_final"];

    /// <summary>The subfolders the tree always has. Tests use them as targets, so names clash.</summary>
    public static IReadOnlyList<string> Subfolders { get; } = ["Dokumenter", "Billeder", "Gammelt", "PDF"];

    public static void Fill(string root, int seed, int files)
    {
        var random = new Random(seed);
        var contents = new List<byte[]>();
        foreach (var folder in Subfolders)
        {
            FillOne(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, files / 4);
        }

        FillOne(Directory.CreateDirectory(Path.Combine(root, "Gammelt", "Endnu ældre")).FullName, 3);
        FillOne(root, files);

        void FillOne(string folder, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var name = Pick(Words) + Pick(Endings) + Pick(Extensions);
                if (random.Next(2) == 0)
                {
                    name = name.ToUpperInvariant();
                }

                if (random.Next(15) == 0)
                {
                    name = new string('n', 240 - name.Length) + name;
                }

                var path = LongPath.Of(Path.Combine(folder, name));
                if (File.Exists(path) || Directory.Exists(path))
                {
                    continue;
                }

                File.WriteAllBytes(path, Content());
                File.SetLastWriteTimeUtc(path, new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc).AddHours(-random.Next(40_000)));
                if (random.Next(12) == 0)
                {
                    File.SetAttributes(path, FileAttributes.ReadOnly);
                }
            }
        }

        byte[] Content()
        {
            switch (random.Next(10))
            {
                case 0:
                    return [];
                case 1 or 2 when contents.Count > 0:
                    return contents[random.Next(contents.Count)];
                default:
                    var content = Encoding.UTF8.GetBytes($"indhold {seed}-{contents.Count} {new string('x', random.Next(200))}");
                    contents.Add(content);
                    return content;
            }
        }

        string Pick(string[] from) => from[random.Next(from.Length)];
    }
}
