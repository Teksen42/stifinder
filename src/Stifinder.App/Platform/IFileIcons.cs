using System.Windows.Media;

namespace Stifinder.App.Platform;

internal enum IconSubject
{
    File,
    Folder,

    /// <summary>A program file whose own icon is wanted, also in the demo.</summary>
    Program,
}

internal readonly record struct IconRequest(string Path, IconSubject Subject, int Pixels);

/// <summary>Windows' own icons for files and folders.</summary>
internal interface IFileIcons
{
    /// <summary>The icon when it is already known, otherwise null.</summary>
    ImageSource? TryGet(IconRequest request);

    /// <summary>Finds the icon on another thread. <paramref name="done"/> is called there, with a frozen picture.</summary>
    void Find(IconRequest request, Func<bool> isWanted, Action<ImageSource> done);
}
