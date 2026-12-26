# How to use Stifinder

![The front page with the search field, projects and recent files](billeder/hjem-en.png)

The pictures are taken in the program's demo. The files and the answer from Claude are made up.
This guide is also [in Danish](vejledning.md).

## Install

You need Windows 11 and the .NET 10 SDK, because the program is built on your own computer.

1. Go to [the project on GitHub](https://github.com/Teksen42/stifinder), press **Code** and choose **Download ZIP**.
2. Right-click the ZIP file and choose **Extract All**. The installer does not work from inside the ZIP file.
3. Double-click `Installer.cmd` in the new folder. Windows may ask if you want to run it, because it comes from the internet.
4. The installer speaks Danish. It asks if you want a shortcut on the desktop: `J` is yes and `n` is no.

The first time you have to be online, and it takes a minute or two. The parts the program is built from take up just
under 1 GB on the disk.

The program is only installed for you, and it does not need administrator rights. To see what would happen before it
happens, right-click in the folder of the project, choose **Open in Terminal**, and write:

```
.\Installer.cmd -Proev
```

To update the program, download the new version and double-click `Installer.cmd` again.

## Switch to English

Stifinder starts in Danish. Open **Indstillinger**, choose **English** at the top, and press **Open again now**. The
windows, the right-click menu and Claude's answers are in English from then on. You can ask in both languages whatever
you choose, but the search is best in Danish. In English you can ask in whole sentences, and a few precise words work even better.

## The first time

Stifinder reads your files once and saves what it needs to find them. On a computer with 35,000 files it took a quarter
of an hour. You can search meanwhile, but you only get everything when it is done.

It reads Desktop, Documents, Downloads, Pictures and OneDrive, if you have them. You can choose other folders and leave
folders out under **Settings**. Files that are only in the cloud are not downloaded. Those it finds by name.

If you choose a whole drive such as `C:\`, it skips Windows, programs and folders such as `.vscode`. They can hold a
million files that you never look for. To search one of them, add that folder by itself.

## Find a file

Press **Win+Shift+F** in any program, and write what you are looking for:

- `lease`
- `payslip november`
- `pdfs from last week`
- `the largest video`
- `spreadsheets over 5 MB`

It copes with spelling mistakes and looks in the names of the files, in folders and in the text. It can also read the
text in pictures and scanned PDFs. When nothing fits well, it says so and shows what comes closest.

![An answer with Claude's best guess at the top](billeder/svar-en.png)

If you know the path, you can paste it into the same field. Enter opens it. If there is a mistake in it, Stifinder shows
the files and folders that are most alike, also when the file has been moved.

## Open in VS Code, IntelliJ or Claude Code

The projects on the front page have a button for each. In the list the icons appear when you point at a folder. Otherwise
right-click the folder. You only see the ones you have installed.

Claude Code is there twice: the orange icon opens the app, and the black one opens it in the terminal. The app asks if it
may use the folder before it starts.

![The menu when you right-click a folder](billeder/menu-en.png)

In Windows' own File Explorer the items are under **Show more options**. They can be there at once if you switch on
**Use the classic right-click menu** in Settings. That changes the menu for all programs, and it can be switched off again.

## Tidy up

Choose **Tidy up**, and choose a folder. First you get a plan. Untick what should stay where it is, and press the button
when the plan is good. If you have entered a key, Claude can make the plan. It only does so when you switch on **With
Claude** at the top of the page.

![A plan for the Downloads folder](billeder/ryd-op-lys-en.png)

- Nothing is moved before you press.
- Nothing is deleted for good, and no file is overwritten.
- **Undo** puts the moved files back. If something is missing, it says what and why.
- What you chose to put in the Recycle Bin yourself, Undo does not bring back. Open the Recycle Bin, right-click the file
  and choose **Restore**.
- Files that were changed within the last 24 hours stay where they are.

Try it the first time on a copy of a small folder, and press Undo afterwards, so you have seen that it works on your
computer. If the Recycle Bin is nearly full, empty it first. Otherwise Stifinder says no, because Windows could delete
something for good.

## Use Claude, if you want to

Stifinder works without Claude. With Claude it gets better at questions where you use quite different words from the ones
in the file.

1. Make a key at [console.anthropic.com](https://console.anthropic.com), and set a limit on the spending.
2. Paste the key under **Settings**, and press **Try the key**.

You pay for the use through your own key, and a claude.ai plan is not the same as a key. Haiku 5.5 is chosen from the
start, because it is the fastest and cheapest. You can choose Sonnet or Opus instead.

When you press Enter, your question is sent together with the name, folder, type and date of the files that fit best. When
you tidy up with Claude, the name of the folder, the names of the folders in it, and the name, type, size and date of the
files are sent. Text from the files is only sent when you search, and only if you switch it on yourself. Numbers that look
like Danish CPR numbers are hidden first. The filter can be wrong, so leave out folders that must never be mentioned to
anyone.

## What it saves about you

The text from your files is in `%LOCALAPPDATA%\Stifinder` on your own computer. It is not encrypted, so check in Windows'
settings that BitLocker or device encryption is on. CPR numbers are hidden in the text, but file names are saved as they
are.

## Shortcuts

| Key | What it does |
|---|---|
| Win+Shift+F | Opens Stifinder from any program |
| Enter | Opens the file |
| Ctrl+Enter | Shows the file in its folder |
| Space | A quick look at the file without opening it |
| Alt+P | Shows or hides the preview |
| F2 | Renames |
| Delete | Moves to the Recycle Bin |
| Ctrl+Shift+N | Makes a new folder |
| Ctrl+Shift+C | Copies the path |
| Ctrl+L | Write a path |
| Alt+left, Alt+right, Alt+up | Back, forward and up |

F2, Delete, Ctrl+Shift+N, Ctrl+Shift+C and Alt+up work when you are in a folder. In the search, Delete edits what you have
written.

## If something is wrong

- **It does not find a file:** Check under Settings that the folder is included, and whether files are still being read.
- **The right-click menu is missing:** Look under **Show more options**, or switch the menu on in Settings.
- **The shortcut does not work:** Another program may be using it. Choose another one in Settings.
- **Everything looks wrong:** Press **Read everything again** in Settings. Your files are not touched.

## Remove Stifinder

Double-click `Afinstaller.cmd`. The program, the shortcuts and the right-click menu are removed. Your own files are not
touched.
