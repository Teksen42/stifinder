using System.Text.Json;
using Stifinder.App.Files;
using Stifinder.Core;

namespace Stifinder.App.Shell;

/// <summary>Where the window was. In physical pixels of the screen, as Windows gives it.</summary>
internal sealed record WindowPlace(int Left, int Top, int Width, int Height, bool IsMaximized);

/// <summary>Small things the window remembers. Kept apart from the settings, which belong to the whole program.</summary>
internal sealed record UiState
{
    public WindowPlace? Window { get; init; }

    public IReadOnlyList<string> Pinned { get; init; } = [];

    public bool AiHintDismissed { get; init; }

    public bool ShowHidden { get; init; }

    public SortColumn SortColumn { get; init; } = SortColumn.Name;

    public bool SortDescending { get; init; }

    public bool PreviewClosed { get; init; }

    /// <summary>The interrupted tidy-ups the user does not want to be told about any more, by the id of the journal.</summary>
    public IReadOnlyList<string> ClosedTidyNotes { get; init; } = [];

    /// <summary>The width the user has given the preview, or null as long as the window decides.</summary>
    public double? PreviewWidth { get; init; }
}

internal sealed class UiStateStore(AppPaths paths)
{
    private readonly string _file = Path.Combine(paths.Root, "vindue.json");

    public UiState Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(_file))
            {
                Current = JsonSerializer.Deserialize<UiState>(File.ReadAllText(_file)) ?? new();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("Vinduets tilstand", e);
        }
    }

    public void Change(Func<UiState, UiState> change)
    {
        var next = change(Current);
        if (next == Current)
        {
            return;
        }

        Current = next;
        try
        {
            File.WriteAllText(_file + ".ny", JsonSerializer.Serialize(Current));
            File.Move(_file + ".ny", _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Vinduets tilstand", e);
        }
    }
}
