# Blind test set for the search

200 questions in Danish with known right answers, asked to an invented file world of 1,532 entries. It is the exam, not
the training: whoever writes the search does not look in here and does not tune on it.

| File | What it is |
|---|---|
| `filer.json` | The files and folders: `id`, `person`, `path`, `kind` (a `FileKind`), `size`, `modified`, `created`, `text` |
| `spoergsmaal.json` | The questions: `id`, `person`, `question`, `expected`, `acceptable`, `category`, `difficulty`, `split`, `why`, and `time` when the question is about time |
| `tjek.py` | Checks both files. `cd evals/blind && py -3 tjek.py`, add `--vis` to list the questions that copy a file name |

## Rules

- **Today is 2026-12-25**, a Friday. "I går" is 24 December, "sidste uge" is 14 to 20 December. The clock has to be set to
  that day in the test.
- **Each person is one computer.** Person a is a software student with an IT job and small freelance jobs, b is a nurse
  with a family, a house and a handball club, c owns a small carpentry firm. A question is asked only to that person's files.
- `expected` are the files that are fully right, and one of them is enough. `acceptable` are second best and are counted
  separately, never as right.
- When a question asks for the newest or the corrected version, the older one is wrong, not second best.
- `intet svar` means that nothing fits. Showing a file as a sure answer is a mistake there.
- `split`: use the 150 `offentlig` questions to follow progress. The 50 `laast` ones are run only for the final number, and
  no right answer is shared between the two. Once somebody has changed the search because of a locked question, it is no
  longer locked, and that has to be written next to the number.
  They were run without Claude (`resultat-laast.md`) and with (`resultat-claude.md`) on 25 December 2026, and once more the
  same day when the answer from Claude had been made faster. Nothing has been changed because of them. The totals for the open ones are in `resultat.md`.
- `text` null means the program can not read the file: a photo, a scan without text, a video, or a file nobody opened.

## Categories

| Category | Questions | Locked | What it tests |
|---|---|---|---|
| navn | 14 | 4 | The words are in the name |
| synonym | 16 | 4 | Another word for the same thing |
| stavefejl | 18 | 5 | Typing mistakes, and no æ, ø, å |
| sammensat ord | 14 | 4 | Compounds split in two, "løn seddel" |
| indhold | 22 | 6 | The answer is in the text, not in the name |
| tid | 20 | 5 | Yesterday, last week, March last year |
| type | 10 | 2 | A kind of file, in everyday words |
| sted | 10 | 2 | Where it lies |
| størrelse | 8 | 2 | The largest, over 1 GB |
| omskrivning | 18 | 4 | Said in a completely different way |
| engelsk | 12 | 3 | English questions, or English files |
| mappe | 12 | 3 | The answer is a folder |
| version | 6 | 1 | The right one of several versions |
| intet svar | 20 | 5 | Nothing fits |

44 are easy (`let`), 110 medium (`middel`) and 46 hard (`svær`). 73 belong to person a, 66 to b and 61 to c.

## How it was made

The files that matter, their texts and all questions were written one by one by Claude. The dull bulk (payslips, invoices,
time sheets, code, photos) came from a script with a fixed seed. Then every question was held up against the world: a plain
keyword search listed the files that compete with the right answer, and all other files of the same kind in the same period
were listed for the questions about time. Questions with more than one sensible answer were rewritten, or got the other
answers listed. The writer knew the design document and the file and query types, but not the search or its own question set.

## Weaknesses

- **Written by a language model, not by users.** Real people make other mistakes. The number says how well the search does
  on this set, not how happy a user will be. Real questions from real users would be worth more than all of this.
- **The same model wrote the files, the questions and the answers.** What counts as easy or hard is its guess, and no
  human has checked the answers yet.
- **If Claude also answers the questions**, it may find questions written by Claude easier than real ones.
- **The texts are short and clean**, 30 to 70 words. Real documents are long and full of noise, and that makes content harder.
- **Only three people**, all Danish, and files with tidy folders. Many real computers are messier.
- **50 locked questions are few.** One question is two percentage points, so small differences between two runs mean nothing,
  and the numbers per category are only a hint.
- **Photos have no content.** "Billeder fra New York" has no answer because nothing says so, not because the photos were looked at.
