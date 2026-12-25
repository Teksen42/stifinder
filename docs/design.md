# Stifinder: design

A file explorer for Windows with search in plain Danish. "find min kontrakt fra novafikt" finds the contract,
even when the file is called something else. One right-click opens a folder in VS Code, IntelliJ or Claude Code, and a messy
folder can be tidied up with a plan the user approves and can undo.

The user is Danish, so the program starts in Danish. English can be chosen under Settings. The two texts stand side by side
in the code, `Say("Åbn", "Open")`, and a test fails when one is missing. The log, the installer and the command line are only in
Danish. Code, comments and this document are English.

## Rules that are never bent

1. **Nothing is deleted permanently.** Only the Recycle Bin, and never when Windows would have deleted instead.
2. **Nothing is moved without the user's yes.** Every tidy-up is a plan first, and it can be undone.
3. **Nothing is overwritten.** A taken name becomes "navn (2).pdf".
4. **CPR numbers never reach the index.** Text is masked before it is stored, shown or sent. A file's name is kept as it
   is, or the file could not be found and opened, so a number in a name is in the index. It is masked before it leaves
   the computer.
5. **File contents stay on the computer.** Claude gets the question and file names. Excerpts are sent only when the
   user has switched it on, and are masked.
6. **OneDrive files that are only in the cloud are not downloaded.** Their name is searchable, their text is not.
7. **Everything works without AI, without a key and without a network.** AI makes it better, never possible.
8. **The API key** is encrypted with DPAPI, never logged and never shown again.

## Parts

| Part | Namespace | What it does |
|---|---|---|
| Contracts | `Stifinder.Core.Model` | Records and interfaces everything else is written against |
| Text | `Stifinder.Core.Text` | One way of writing text: å = aa, æ = ae, ø = oe, no accents, lower case |
| Settings | `Stifinder.Core.Settings` | JSON settings, the user's own folders |
| Index | `Stifinder.Core.Indexing` | Scan, text from PDF/Office/text/pictures, SQLite FTS5, watching for changes |
| Search | `Stifinder.Core.Search` | Understands the question, ranks files, combines with Claude |
| Measuring | `Stifinder.Cli.Measuring` | Runs a set of questions with known answers and counts how often the right file is found |
| Tidy | `Stifinder.Core.Tidy` | Plans, carries out and undoes a tidy-up |
| AI | `Stifinder.Core.Ai` | Claude through the official Anthropic SDK, and the encrypted key |
| Windows | `Stifinder.Core.Windows` | Editors, right-click menu, Recycle Bin, autostart, start arguments |
| Drawing | `Stifinder.Core.Drawing` | Has PDF pages and pictures drawn in a process of their own |
| Window | `Stifinder.App` | WPF, MVVM with CommunityToolkit |
| Preview | `Stifinder.Preview` | The pane that shows a file. Knows files, not the index |
| Command line | `Stifinder.Cli` | The same Core without a window, the measuring, and an MCP server that only reads |

`Model/Services.cs` has the interfaces the window uses, gathered in `AppServices`.

## Start arguments

| Arguments | What happens |
|---|---|
| none, or a folder | Opens the window, at the folder when there is one |
| `--baggrund` | Starts hidden in the tray |
| `--editor <name> <path>` | Opens the path and ends, without a window. The names are `vscode`, `intellij`, `claude` and `claude-terminal` |
| `--vis <path>` | Opens the window at the item |
| `--ryd-op <folder>` | Opens the window with a tidy-up plan for the folder |
| `--demo` | Runs on made-up files and touches nothing |
| `--laeser` | Not for the user. The program starts itself this way to read files in a process of its own, see below |

The program runs once: a second start hands its arguments to the first and ends.

## Reading files happens in a process of its own

Reading a PDF, an Office file or a picture means running a lot of code on a file made by a stranger. A file made for it
can use all the memory, never finish, or end the process with a stack overflow, and none of that can be caught from the
inside. So the index starts the program once more with `--laeser` (`ReadingWorker`), asks it for the text of one file at
a time over a pipe, and masks the answer again before it is stored. The reading processes sit in a Windows job object
that limits their memory and ends them with the program. A file that ends its reading process, or takes too long, is
written off, and the next file gets a new process. This is not a sandbox: the reading process runs as the user and can
read and write what the user can.

The preview does the same with what Windows itself has to read: the pages of a PDF, pictures, and the length and cover of
sound and video. `DrawingHost` has one process for each pane, which is asked for one page or picture at a time, with a path
and a width, and answers with raw pixels, never with a picture file the window would have to decode. The size is checked
against what was asked for before any memory is set aside. The process stays while a PDF or a picture is on screen, so
scrolling does not wait for it to start, and is closed 30 seconds after the last use, or with the window. It gets ten
seconds for a page, and half a second once nobody wants the page any more. Then it is stopped, the page says "Siden kunne
ikke vises", and the next page gets a new process. The window never draws the page itself instead.

What the window does lay out itself is text, on the one thread it has. `ForScreen` holds it to what can be laid out at once.

## Conventions

- .NET 10, C#, warnings are errors. Comments say why, in plain English, and only where the code does not say it.
- Tests are xUnit v3, on real files in `TempFolder`, and never touch the user's own files, registry or key.
- `STIFINDER_DATA` points the app's own data somewhere else. `STIFINDER_ARTIFACTS` does the same for build output.
- Commit messages are in Danish, short, one thing per commit, and they name Claude as co-author when it wrote the change.
