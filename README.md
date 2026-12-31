# Stifinder

A file explorer for Windows that understands plain Danish, and English too. Ask for "find min lejekontrakt" and get the
lease, even when the file is called `Scan_0042.pdf`. It can also tidy up a messy folder and open any folder in VS Code,
IntelliJ or Claude Code with a right-click.

![The front page with the search field, projects and recent files](docs/billeder/hjem-en.png)

The pictures come from the built-in demo. The files, the company and Claude's answer in them are invented.

[Website](https://teksen42.github.io/stifinder/) · [Guide](docs/guide.md) ([in Danish](docs/vejledning.md)) · [Design](docs/design.md) · [Threat model](docs/trusselsmodel.md)
· [How the code works, in Danish](docs/saadan-virker-koden.md)

## What it does

- **Finds files from a question.** It searches names, folders and text, and handles synonyms, spelling mistakes, dates,
  sizes and compound words. When nothing fits well, it says so.
- **Reads what is inside** PDF, Word, PowerPoint, Excel, code, and text in pictures.
- **Tidies up** with a plan you approve first and can undo afterwards.
- **Shows files** beside the list or with a press of Space.
- **Opens projects** in VS Code, IntelliJ or Claude Code (the app or the terminal), from the program and from Windows'
  own right-click menu.
- **Forgives a wrong path.** Paste a path with a mistake in it, and it shows the files and folders that look most like it.
- **Speaks Danish or English.** It starts in Danish, and you can switch under Settings. The search understands both, and
  is best in Danish.
- **Asks Claude, if you want it to.** Claude gets the question and file names, and excerpts only if you switch that on.
  Everything else works without it.

![An answer with Claude's best guess at the top](docs/billeder/svar-en.png)

## How well does it search?

Measured on 200 invented questions about three invented people's computers. The search was tuned on other questions. 50 of
the 200 were locked away and never used to change it. They were asked again when the answer from Claude was made faster.

| | Questions with an answer | Right file first | Right file in the top three |
|---|---:|---:|---:|
| **With Claude**, locked | 45 | **93 %** (84-100) | **98 %** (93-100) |
| With Claude, open | 135 | 87 % (81-93) | 93 % (88-97) |
| **Local search alone**, locked | 45 | **78 %** (64-89) | **91 %** (82-98) |
| Local search alone, open | 135 | 76 % (68-83) | 84 % (78-90) |
| File names only, locked | 45 | 2 % | 2 % |
| File names only, open | 135 | 10 % | 10 % |

The numbers in brackets are the 95 % range. Between rounds, only the totals for the open questions were looked at. Files and
questions were written by Claude, so expect lower numbers on a real computer, and most of all with Claude.

The local search is strong on names, contents, dates and sizes, and answers in milliseconds. It is weak when a question
shares no words with the file: 1 of 14 right first among the open ones. Claude gets 7 of them in a little over a second. It
does worse when the answer is only in the text, 13 of 16 against 15, because it only sees names. With excerpts switched on
it gets all 16, and 93 % of the open questions.

In 14 of the 20 questions without an answer the local search says that nothing fits. With Claude it is 17.
The reports are in [evals/blind](evals/blind).

### And in English?

Measured on 120 other questions about two invented people, one with English and Danish files and one with English files
only. These are the 60 locked ones, asked once to the search before it learned to read English sentences and once after.

| Local search alone, locked | Questions with an answer | Right file first, before | Right file first, now |
|---|---:|---:|---:|
| Whole sentences | 25 | 44 % (24-64) | **60 %** (40-80) |
| A few words | 26 | 73 % (54-88) | **81 %** (65-96) |

The search used to doubt nearly every right answer to a whole sentence, 9 of 11. Now it is 5 of 15. It says that nothing
fits in 7 of the 9 questions without an answer, as before. With so few questions the numbers are rough, and a few precise
words still work best. The reports are in [evals/blind-engelsk](evals/blind-engelsk).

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

- Claude with real people's questions and files. The search is measured on invented ones, and the tidy-up has only seen one
  small invented folder.
- The installer on more than one computer.
- Files that OneDrive keeps only in the cloud, beyond leaving them alone.

## Build and test

```
dotnet build
dotnet test --project tests/Stifinder.Core.Tests
```

`tools/test.ps1` runs every test project and measures coverage.

## Who made it

The idea and the choices are by Yasir Lokman Teksen.

## License

[MIT](LICENSE). You may use, change and share the code, also in something you sell. In return, my name and the license
text must stay in every copy and in anything built on a substantial part of it: "Copyright (c) 2026 Yasir Lokman Teksen".
