namespace Stifinder.App.Navigation;

internal enum Page
{
    Home,
    Folder,
    Search,
    Tidy,
    Settings,
}

/// <summary>A place in the window. <see cref="Select"/> is the item that is marked when the place opens.</summary>
internal sealed record Location(Page Page, string? Path = null, string? Question = null, string? Select = null)
{
    public static Location Home { get; } = new(Page.Home);

    public static Location Settings { get; } = new(Page.Settings);

    public static Location Folder(string path, string? select = null) => new(Page.Folder, Path: Clean(path), Select: select);

    public static Location Search(string question) => new(Page.Search, Question: question);

    /// <param name="folder">Null shows the choice of folder and the earlier tidy-ups.</param>
    public static Location Tidy(string? folder = null) => new(Page.Tidy, Path: folder is null ? null : Clean(folder));

    public bool IsSamePlace(Location other) =>
        Page == other.Page && string.Equals(Path, other.Path, StringComparison.OrdinalIgnoreCase);

    // TrimEndingDirectorySeparator leaves "C:\" alone.
    private static string Clean(string path) => System.IO.Path.TrimEndingDirectorySeparator(path);
}
