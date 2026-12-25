using Stifinder.App.Files;
using Stifinder.App.Platform;
using Stifinder.App.Shell;
using Stifinder.Core.Model;
using Stifinder.Core.Settings;

namespace Stifinder.App;

/// <summary>The services together with the few things that belong to the window alone.</summary>
internal sealed record AppParts(
    AppServices Services,
    IFolderSource Folders,
    IFileClipboard Clipboard,
    IFileIcons Icons,
    IReadOnlyList<KnownFolder> KnownFolders,
    UiStateStore State,
    Action<Uri> Browse);
