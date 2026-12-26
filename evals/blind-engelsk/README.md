# Blind test set in English

120 questions in English with known right answers, asked to an invented file world of 779 entries. The 60 locked ones are
the exam: whoever writes the search does not read them and does not tune on them.

| File | What it is |
|---|---|
| `filer.json` | The files and folders: `id`, `person`, `path`, `kind` (a `FileKind`), `size`, `modified`, `created`, `text` |
| `spoergsmaal.json` | The questions: `id`, `person`, `question`, `expected`, `acceptable`, `category`, `form`, `difficulty`, `split`, `why`, and `time` when the question is about time |
| `resultat-laast.md` | The locked questions, asked once to the finished search. `resultat-laast-foer.md` is the search before it |
| `resultat.md` | The open questions, which the search has been tuned on since |
| `tjek.py` | Checks both files. `cd evals/blind-engelsk && py -3 tjek.py`, add `--vis` to list the questions that copy a file name |

## Rules

- **Today is Friday 2026-12-25, 12:00 in Copenhagen.** Everything relative is counted from there, and a week begins on
  Monday. The clock has to be set to that day in the test.
- **Each person is one computer.** Person d is an English speaker who lives in Denmark, with her own things in English and
  the official papers in Danish. Person e lives in Britain, has everything in English and an untidy computer. A question is
  asked only to that person's files.
- `expected` are the files that are fully right, and one of them is enough. `acceptable` are second best and are counted
  separately, never as right.
- When a question asks for the newest, the approved or the sent version, the other versions are wrong, not second best.
- `intet svar` means that nothing fits. Showing a file as a sure answer is a mistake there.
- `form` is `sætning` for a whole sentence or question the way people talk, and `kort` for two to six words.
- `split`: 60 questions are `offentlig` and may be used to follow progress. The 60 `laast` ones are run only for the final
  number. No answer is shared between the two. Once somebody has changed the search because of a locked question, it is no
  longer locked, and that has to be written next to the number.
- **The open ones are not blind any more.** On 26 December 2026 they were asked once, before anybody had read them: 58 % of
  the sentences and 84 % of the short ones had the right file first. Then they were read and the search was changed because
  of them, so `resultat.md` only shows whether a change makes it worse. The locked ones were run after that, once on the
  old search and once on the new, and nothing has been changed because of them.
- Both halves are about the same two people, so what was learned from the open ones may help a little on the locked ones too.
- `text` null means the program can not read the file: a photo, a scan without text, a video, or a file nobody opened.

## Categories

The names are the Danish ones from the first set. Both forms and both people are split evenly, 60 and 60.

| Category | Questions | Sentences | Short | What it tests |
|---|---|---|---|---|
| navn | 8 | 1 | 7 | The words are in the name |
| synonym | 10 | 2 | 8 | Another word for the same thing |
| stavefejl | 8 | 2 | 6 | Typing mistakes |
| indhold | 15 | 11 | 4 | The answer is in the text, not in the name |
| tid | 12 | 9 | 3 | When it was made or changed, or the time it is about |
| type | 5 | 1 | 4 | A kind of file, in everyday words |
| sted | 5 | 2 | 3 | Where it lies |
| størrelse | 4 | 1 | 3 | How big it is |
| omskrivning | 10 | 9 | 1 | Said in a completely different way |
| dansk fil | 16 | 10 | 6 | An English question whose answer is a Danish file, person d only |
| mappe | 5 | 1 | 4 | The answer is a folder |
| version | 4 | 2 | 2 | The right one of several versions |
| intet svar | 18 | 9 | 9 | Nothing fits |

32 are easy (`let`), 68 medium (`middel`) and 20 hard (`svær`).

## How it was made

The files that matter, their texts and all questions were written one by one by Claude. The dull bulk (payslips, invoices,
statements, newsletters, homework, photos) came from a script with a fixed seed, and the scans of person e got a few
misread letters from the same script. Then every question was held up against the world: a plain keyword search over names
and texts, and a second search with other words for the same thing in both languages, listed the files that compete with the
right answer. For questions about time all files from the period were listed. Questions with more than one sensible answer
were rewritten, or got the other answers listed. The writer had read the first blind set's rules and checker, a handful of
its entries, the file kinds and the format the measuring program reads, but not the search, its tests or the other question set.

## Weaknesses

- **Written by a language model, not by users.** Real people make other mistakes and leave out more. The number says how
  well the search does on this set, not how happy a user will be.
- **The same model wrote the files, the questions and the answers**, and no human has checked the answers yet. What counts
  as easy or hard is its guess.
- **If Claude also answers the questions**, it may find questions written by Claude easier than real ones.
- **The texts are short**, most of them 40 to 110 words. Real letters and manuals are much longer, and that makes content harder.
- **Only two people**, about 380 and 400 entries each. A real computer has many thousands of files, so there is less to
  confuse here than in real life.
- **The numbers per category are small.** One question is 1.7 percentage points in a split, and a category with four or five
  questions is only a hint.
- **Photos, videos and sound have no content**, so they can only be found by name, place, time, kind and size.
