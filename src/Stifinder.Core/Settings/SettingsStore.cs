using System.Text.Json;
using Stifinder.Core.Indexing;
using Stifinder.Core.Text;

namespace Stifinder.Core.Settings;

/// <summary>
/// Reads and writes the settings as JSON. The API key is not here; it is encrypted in a file of its own. There is a copy of
/// the settings, because they say which folders are held out, and that must not be forgotten when a file breaks.
/// </summary>
public sealed class SettingsStore(AppPaths paths)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Lock _gate = new();

    private string Copy => paths.SettingsFile + ".kopi";

    public event EventHandler<AppSettings>? Saved;

    /// <summary>True when the settings on the disk could not be read, and neither could the copy, so the user starts over.</summary>
    public bool AreLost { get; private set; }

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(paths.SettingsFile) && !File.Exists(Copy))
            {
                return Defaults(); // the first start
            }

            if (Read(paths.SettingsFile) is { } settings)
            {
                return settings;
            }

            var copy = Read(Copy);
            Repair(copy is not null);
            if (copy is not null)
            {
                return copy;
            }

            AreLost = true;
            return Defaults() with { AiEnabled = false };
        }
    }

    /// <summary>Only the language, for a start that is over in a moment. Repairs nothing.</summary>
    public string SavedLanguage()
    {
        foreach (var file in (string[])[paths.SettingsFile, Copy])
        {
            try
            {
                if (File.Exists(file))
                {
                    using var settings = JsonDocument.Parse(File.ReadAllBytes(file));
                    return settings.RootElement.ValueKind == JsonValueKind.Object
                        && settings.RootElement.TryGetProperty(nameof(AppSettings.Language), out var language)
                        && language.ValueKind == JsonValueKind.String ? language.GetString()! : Speech.Danish;
                }
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
            }
        }

        return Speech.Danish;
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            var content = JsonSerializer.SerializeToUtf8Bytes(settings, Json);
            Write(Copy, content);
            Write(paths.SettingsFile, content);
            AreLost = false;
        }

        Saved?.Invoke(this, settings);
    }

    public static AppSettings Defaults() => new() { IndexedFolders = DefaultFolders() };

    /// <summary>
    /// Drops folders that are found by looking in another one on the list. A folder on a drive that is on the list too
    /// stays, so it is still there when the user takes the drive away again.
    /// </summary>
    public static IReadOnlyList<string> WithoutNested(IEnumerable<string> folders)
    {
        var clean = folders
            .Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var rules = new ScanRules([]);
        return
        [
            .. clean.Where(folder => !clean.Any(other =>
                !Path.EndsInDirectorySeparator(other) && PathText.IsUnder(folder, other) && !rules.SkipsByName(folder, other))),
        ];
    }

    /// <summary>Puts the broken file aside and the copy in its place. The disk may be full, and then it is tried again next time.</summary>
    private void Repair(bool hasCopy)
    {
        try
        {
            if (File.Exists(paths.SettingsFile))
            {
                File.Copy(paths.SettingsFile, paths.SettingsFile + ".ødelagt", overwrite: true);
            }

            if (hasCopy)
            {
                Write(paths.SettingsFile, File.ReadAllBytes(Copy));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Null when the file is missing or is not settings.</summary>
    private static AppSettings? Read(string file)
    {
        try
        {
            return (File.Exists(file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file), Json) : null) switch
            {
                null or { IndexedFolders: null } or { ExcludedFolders: null } => null,
                { IndexedFolders.Count: 0 } settings => settings with { IndexedFolders = DefaultFolders() },
                var settings => settings,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes next to the file, waits until the disk has it, and swaps. So a power cut never leaves half a file.</summary>
    private static void Write(string file, byte[] content)
    {
        var temporary = file + ".ny";
        using (var stream = File.Create(temporary))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporary, file, overwrite: true);
    }

    private static IReadOnlyList<string> DefaultFolders() =>
        WithoutNested(KnownFolders.All().Select(folder => folder.Path).Where(Directory.Exists));
}
