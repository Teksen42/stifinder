# Stifinder

A file explorer for Windows that understands plain Danish. Ask for "find min lejekontrakt" and get the lease, even
when the file is called `Scan_0042.pdf`. It can also tidy up a messy folder and open any folder in VS Code,
IntelliJ or Claude Code with a right-click.

![The front page with the search field, projects and recent files](docs/billeder/hjem.png)

The pictures come from the built-in demo. The files, the company and Claude's answer in them are invented.

[Guide in Danish](docs/vejledning.md) · [Design](docs/design.md) · [Threat model](docs/trusselsmodel.md) ·
[How the code works, in Danish](docs/saadan-virker-koden.md)

## What it does

- **Finds files from a question.** It searches names, folders and text, and handles synonyms, spelling mistakes, dates,
  sizes and compound words. When nothing fits well, it says so.
- **Reads what is inside** PDF, Word, PowerPoint, Excel, code, and text in pictures.
- **Tidies up** with a plan you approve first and can undo afterwards.
- **Shows files** beside the list or with a press of Space.
- **Opens projects** in VS Code, IntelliJ or Claude Code (the app or the terminal), from the program and from Windows'
  own right-click menu.
- **Forgives a wrong path.** Paste a path with a mistake in it, and it shows the files and folders that look most like it.
- **Asks Claude, if you want it to.** Claude gets the question and file names, and excerpts only if you switch that on.
  Everything else works without it.

![An answer with Claude's best guess at the top](docs/billeder/svar.png)

## How well does it search?

Measured on 200 invented questions about three invented people's computers. The search was tuned on other questions. 50 of
the 200 were locked away and asked once, after the last change to the search. This is the local search alone, without Claude:

| | Questions with an answer | Right file first | Right file in the top three |
|---|---:|---:|---:|
| **Locked questions** | 45 | **78 %** (64-89) | **91 %** (82-98) |
| Open questions | 135 | 76 % (68-83) | 84 % (78-90) |
| File names only, locked | 45 | 2 % | 2 % |
| File names only, open | 135 | 10 % | 10 % |

The numbers in brackets are the 95 % range. Between rounds, only the totals for the open questions were looked at. Files and
questions were written by Claude, so expect lower numbers on a real computer.

It is strong on names, contents, dates and sizes. It is weak when a question shares no words with the file: 7 % right first
on those, which is where Claude is meant to help. In 14 of the 20 questions without an answer, it says that nothing fits.
The reports are in [evals/blind](evals/blind).

## Rules it must never break

Nothing is deleted for good, nothing is overwritten, and file contents stay on the computer unless you choose
otherwise. Files from strangers are read in a separate process with a time and memory limit, so a broken PDF cannot take
the program down. The full list is in [docs/design.md](docs/design.md).

## Install

Needs Windows 11 and the .NET 10 SDK. Download the project and double-click `Installer.cmd`. It installs for one user,
without administrator rights, and `Afinstaller.cmd` removes it again.

`.\Installer.cmd -Proev` shows what would happen without changing anything.

## Not yet tried

Honest list, so nobody is surprised:

- Claude's answers against the real API. The code is tested against a stand-in.
- The installer on more than test folders, and the right-click menu on a computer used every day.
- Files that OneDrive keeps only in the cloud, beyond leaving them alone.

## Build and test

```
dotnet build
dotnet test --project tests/Stifinder.Core.Tests
```

`tools/test.ps1` runs every test project and measures coverage.

## Who made it

The idea and the choices are by Yasir Lokman Teksen.
