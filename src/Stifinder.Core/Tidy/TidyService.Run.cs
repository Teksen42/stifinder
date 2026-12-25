using Stifinder.Core.Model;
using Stifinder.Core.Windows;
using static Stifinder.Core.Text.Speech;

namespace Stifinder.Core.Tidy;

/// <content>Carries out a plan, one file at a time.</content>
public sealed partial class TidyService
{
    /// <summary>One go at carrying out a plan.</summary>
    private sealed class Run(TidyService service, string root, JournalFile journal)
    {
        private readonly string _realRoot = NativeFiles.RealPath(root);
        private readonly List<string> _made = [];

        public int Handled { get; private set; }

        public int Moved { get; private set; }

        public int Recycled { get; private set; }

        public List<TidyFailure> Failures { get; } = [];

        public void Handle(TidyItem item)
        {
            Handled++;
            try
            {
                var problem = Problem(item, out var file) ?? (item.Action == TidyAction.Recycle ? Recycle(item, file!) : Move(item, file!));
                if (problem is not null)
                {
                    Failures.Add(new TidyFailure(item.SourcePath, problem));
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // One file must not stop the rest, whatever Windows or OneDrive comes up with.
                Failures.Add(new TidyFailure(item.SourcePath, TidyMessages.Explain(e, item.SourcePath, Say("Filen kunne ikke flyttes.", "The file could not be moved."))));
            }
        }

        /// <summary>Folders that were made for files that could not be moved after all.</summary>
        public void RemoveUnusedFolders()
        {
            foreach (var folder in _made)
            {
                RemoveIfEmpty(folder);
            }
        }

        /// <summary>Everything the plan was built on is looked at again, because time has passed while the user read it.</summary>
        private string? Problem(TidyItem item, out FileInfo? file)
        {
            file = null;
            var path = Path.GetFullPath(item.SourcePath);
            if (!TidyGuard.IsSame(Path.GetDirectoryName(path) ?? "", root) || Path.GetFileName(path) != Path.GetFileName(item.SourcePath))
            {
                return Say("Filen ligger ikke direkte i mappen, så den er ikke rørt.", "The file is not directly in the folder, so it has not been touched.");
            }

            if (Directory.Exists(path))
            {
                return Say("Det er en mappe og ikke en fil, så den er ikke rørt.", "This is a folder and not a file, so it has not been touched.");
            }

            file = new FileInfo(path);
            if (!file.Exists)
            {
                return TidyMessages.Gone;
            }

            if (file.LinkTarget is not null)
            {
                return Say("Filen er en henvisning til et andet sted, så den er ikke rørt.", "The file is a link to another place, so it has not been touched.");
            }

            if (FolderNames.HasBrokenCharacter(file.Name))
            {
                return Say(
                    "Der er et tegn i filens navn, som er gået i stykker. Så ville flytningen ikke kunne fortrydes, og derfor er filen blevet liggende.",
                    "There is a broken character in the name of the file. The move could not have been undone, so the file has stayed where it was.");
            }

            return service._suggested.TryGetValue(path, out var then) && (then.Size != file.Length || then.ModifiedUtc != file.LastWriteTimeUtc)
                ? Say("Filen er ændret, siden forslaget blev lavet, så den er blevet liggende.", "The file has changed since the suggestion was made, so it has stayed where it was.")
                : null;
        }

        private string? Move(TidyItem item, FileInfo file)
        {
            if (!FolderNames.IsUsable(item.TargetFolder))
            {
                return Say("Mappenavnet kan ikke bruges, så filen er blevet liggende.", "The folder name cannot be used, so the file has stayed where it was.");
            }

            var target = Path.Combine(root, item.TargetFolder!);
            if (File.Exists(target))
            {
                return Say($"Der ligger en fil, der hedder {item.TargetFolder}, så mappen kan ikke laves.", $"There is a file called {item.TargetFolder}, so the folder cannot be made.");
            }

            if (!Directory.Exists(target))
            {
                journal.Write(new JournalLine(JournalFile.Folder, Folder: item.TargetFolder), toDisk: true);
                Directory.CreateDirectory(target);
                _made.Add(target);
            }

            if (!LooseFiles.IsDirectlyIn(target, _realRoot))
            {
                return Say(
                    $"Mappen {item.TargetFolder} er en henvisning til et andet sted, så filen er blevet liggende.",
                    $"The folder {item.TargetFolder} is a link to another place, so the file has stayed where it was.");
            }

            for (var attempt = 1; ; attempt++)
            {
                var destination = FolderNames.FreePath(target, file.Name);
                if (destination.Length > LongestForOtherPrograms && file.FullName.Length <= LongestForOtherPrograms)
                {
                    return Say(
                        "Navnet på filen og mapperne bliver for langt til Windows, så filen er blevet liggende. Giv filen et kortere navn først.",
                        "The name of the file and its folders becomes too long for Windows, so the file has stayed where it was. Give the file a shorter name first.");
                }

                journal.Write(Line(JournalFile.Move, file, destination), toDisk: true);
                try
                {
                    service._files.Move(file.FullName, destination);
                }
                catch (IOException) when (attempt < 5 && File.Exists(file.FullName) && Path.Exists(destination))
                {
                    continue; // Somebody took the name in the meantime. The next line in the journal replaces this one.
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    return Failed(
                        file,
                        e,
                        Say("Filen kunne ikke flyttes og er blevet liggende.", "The file could not be moved and has stayed where it was."),
                        Say(
                            $"Filen er der ikke længere, men Windows bekræftede ikke, at den blev flyttet. Kig efter den i {item.TargetFolder}.",
                            $"The file is no longer there, but Windows did not confirm that it was moved. Look for it in {item.TargetFolder}."));
                }

                journal.TryWrite(new JournalLine(JournalFile.Done, Handled));
                Moved++;
                return null;
            }
        }

        private string? Recycle(TidyItem item, FileInfo file)
        {
            if (CloudFiles.IsCloudOnly(file.Attributes))
            {
                return Say(
                    "Filen ligger kun i OneDrive og ville blive slettet uden om papirkurven, så den er blevet liggende.",
                    "The file is only in OneDrive and would be deleted without passing the Recycle Bin, so it has stayed where it was.");
            }

            if (service.Known(item)?.Original is { } original && !IsUnchanged(original))
            {
                return Say(
                    $"{original.Name} er ændret eller væk, så det her kan være den eneste kopi. Den er blevet liggende.",
                    $"{original.Name} has changed or is gone, so this may be the only copy. It has stayed where it was.");
            }

            journal.Write(Line(JournalFile.Recycle, file, null), toDisk: true);
            try
            {
                service._files.Recycle(file.FullName);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                return Failed(
                    file,
                    e,
                    Say("Filen kunne ikke lægges i papirkurven og er blevet liggende.", "The file could not be put in the Recycle Bin and has stayed where it was."),
                    Say(
                        "Filen er der ikke længere, men Windows bekræftede ikke, at den kom i papirkurven. Kig efter den der.",
                        "The file is no longer there, but Windows did not confirm that it reached the Recycle Bin. Look for it there."));
            }

            journal.TryWrite(new JournalLine(JournalFile.Done, Handled));
            Recycled++;
            return null;
        }

        private JournalLine Line(string type, FileInfo file, string? destination) =>
            new(type, Handled, file.FullName, destination, file.Length, ModifiedUtc: file.LastWriteTimeUtc, CreatedUtc: file.CreationTimeUtc);

        /// <summary>
        /// When the file is gone the journal has to stay in doubt, and the undo finds out. Even a file with the right name
        /// in the right folder does not count here: another Stifinder can have moved it, and it is in that one's journal.
        /// </summary>
        private string Failed(FileInfo file, Exception exception, string left, string gone)
        {
            if (!WasNeverTouched(exception, file.FullName))
            {
                return gone;
            }

            journal.TryWrite(new JournalLine(JournalFile.Failed, Handled));
            return File.Exists(file.FullName) ? TidyMessages.Explain(exception, file.FullName, left) : TidyMessages.Gone;
        }

        /// <summary>True when the file is still there, or when somebody else took it first: another Stifinder can be tidying the same folder.</summary>
        private static bool WasNeverTouched(Exception exception, string path) =>
            File.Exists(path) || exception is FileNotFoundException || FileErrors.IsTaken(exception);

        private static bool IsUnchanged(LooseFile file) =>
            new FileInfo(file.Path) is { Exists: true } now && now.Length == file.Size && now.LastWriteTimeUtc == file.ModifiedUtc;
    }
}
