using System.Text.Json;

namespace Stifinder.Core.Settings;

/// <summary>Reads and writes the settings as JSON. The API key is not here; it is encrypted in a file of its own.</summary>
public sealed class SettingsStore(AppPaths paths)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Lock _gate = new();

    public event EventHandler<AppSettings>? Saved;

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(paths.SettingsFile))
            {
                return Defaults();
            }

            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.SettingsFile), Json);
                return settings is null || settings.IndexedFolders.Count == 0 ? (settings ?? new()) with { IndexedFolders = DefaultFolders() } : settings;
            }
            catch (JsonException)
            {
                File.Copy(paths.SettingsFile, paths.SettingsFile + ".ødelagt", overwrite: true);
                return Defaults();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            // Write next to the file and swap, so a crash never leaves half a file.
            var temporary = paths.SettingsFile + ".ny";
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
            File.Move(temporary, paths.SettingsFile, overwrite: true);
        }

        Saved?.Invoke(this, settings);
    }

    public static AppSettings Defaults() => new() { IndexedFolders = DefaultFolders() };

    /// <summary>Drops folders that lie inside another folder on the list.</summary>
    public static IReadOnlyList<string> WithoutNested(IEnumerable<string> folders)
    {
        var clean = folders
            .Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return
        [
            .. clean.Where(folder => !clean.Any(other =>
                other.Length < folder.Length &&
                folder.StartsWith(Path.TrimEndingDirectorySeparator(other) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))),
        ];
    }

    private static IReadOnlyList<string> DefaultFolders() =>
        WithoutNested(KnownFolders.All().Select(folder => folder.Path).Where(Directory.Exists));
}
