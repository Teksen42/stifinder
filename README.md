# Stifinder

A file explorer for Windows that understands plain Danish. Ask for "find min lejekontrakt" and get the lease, even
when the file is called `Scan_0042.pdf`. It can also tidy up a messy folder and open any folder in VS Code or IntelliJ
with a right-click.

**Under construction. There is nothing to install yet:** the window is still being built, so please don't run
`Installer.cmd`.

## Where it stands

Built and covered by tests:

- **Search** in file names, folders and text, with synonyms, spelling mistakes, dates and compound words.
- **Tidy-up** that makes a plan first, moves nothing without a yes, and can be undone.
- **Claude as an option.** It gets the question and file names, and excerpts only if you switch that on. Everything
  works without it. Not yet tried against the real API.
- **Windows integration:** the right-click menu, finding the editors, and the installer. Not yet tried outside tests.

Still being built: the index on disk, the window, the file preview and the command line.

The first measurements of the search are in [evals/resultat.md](evals/resultat.md). They come from invented files and
questions, so expect lower numbers on a real computer.

## Rules it must never break

Nothing is deleted for good, nothing is overwritten, and file contents stay on the computer unless you choose
otherwise. The full list is in [docs/design.md](docs/design.md).

## Build and test

Needs Windows 11 and the .NET 10 SDK.

```
dotnet build
dotnet test --project tests/Stifinder.Core.Tests
```

## Who made it

The idea and the choices are by Yasir Lokman Teksen. Most of the code is written with Claude, which is why Claude is
named as co-author on the commits.
