"""Checks the blind test set. Python 3, standard library only.

    cd evals/blind && py -3 tjek.py

Exit code 0 when everything holds, 1 when something is wrong.
"""
import json
import re
import sys
from collections import Counter
from datetime import date, datetime, timedelta
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).resolve().parent
TODAY = date(2026, 12, 25)
ROOTS = {"a": r"C:\Users\emilt", "b": r"C:\Users\gitte", "c": r"C:\Users\torben"}
NO_ANSWER = "intet svar"
CATEGORIES = {
    "navn": 14, "synonym": 16, "stavefejl": 18, "sammensat ord": 14, "indhold": 22, "tid": 20, "type": 10, "sted": 10,
    "størrelse": 8, "omskrivning": 18, "engelsk": 12, "mappe": 12, "version": 6, NO_ANSWER: 20,
}
SPLITS = {"offentlig": 150, "laast": 50}
MONTHS = "januar februar marts april maj juni juli august september oktober november december".split()
WEEKDAYS = "mandags tirsdags onsdags torsdags fredags lørdags søndags".split()
LEAK_LIMIT = 0.20
STOP = set(
    "af alle alt andre at mappe mappen fil filen find da de den der det du en er et find for fra fik får gå går ham han har hos hun hvad hvem hvilken "
    "hvor hvorfor hvornår i ikke jeg jer kan lige med men mig min mine mit må ned nogen noget nu når og også om op os over "
    "på sagen sig skal som så til ud under ved vi vil vores var for the my to of in".split())

errors: list[str] = []


def check(ok: bool, message: str) -> None:
    if not ok:
        errors.append(message)


def normalize(text: str) -> str:
    text = text.lower().replace("å", "aa").replace("æ", "ae").replace("ø", "oe").replace("é", "e")
    return " ".join(re.findall(r"[a-z0-9]+", text))


def load_kinds() -> dict[str, str]:
    """Reads the extensions from the app itself, so the two can not drift apart."""
    source = (HERE.parents[1] / "src/Stifinder.Core/Model/FileKinds.cs").read_text(encoding="utf-8")
    return {e: kind for kind, es in re.findall(r'Add\(FileKind\.(\w+), "([^"]+)"\)', source) for e in es.split()}


def period_in(question: str) -> tuple[date, date] | None:
    """The days a time expression means on the test's own today. None when the question has no such expression."""
    q = question.lower()
    if "i går" in q:
        return TODAY - timedelta(1), TODAY - timedelta(1)
    for number, name in enumerate(WEEKDAYS):
        if f"i {name}" in q:
            back = (TODAY.weekday() - number) % 7 or 7
            return TODAY - timedelta(back), TODAY - timedelta(back)
    monday = TODAY - timedelta(TODAY.weekday())
    if "sidste uge" in q:
        return monday - timedelta(7), monday - timedelta(1)
    if "denne uge" in q:
        return monday, TODAY
    if "3. søndag i advent" in q:
        return date(2026, 12, 13), date(2026, 12, 13)
    if "sidste måned" in q:
        return date(2026, 11, 1), date(2026, 11, 30)
    return None


def day(stamp: str) -> date:
    return datetime.strptime(stamp, "%Y-%m-%dT%H:%M:%SZ").date()


raw_questions = (HERE / "spoergsmaal.json").read_text(encoding="utf-8")
files = json.loads((HERE / "filer.json").read_text(encoding="utf-8"))
questions = json.loads(raw_questions)
kinds = load_kinds()

# --- the files
by_id = {f["id"]: f for f in files}
check(len(by_id) == len(files), "file ids are not unique")
paths = Counter(f["path"].lower() for f in files)
check(max(paths.values()) == 1, f"the same path twice: {[p for p, n in paths.items() if n > 1][:5]}")
folders = {f["path"].lower() for f in files if f["kind"] == "Folder"}
for f in files:
    where = f"{f['id']} {f['path']}"
    check(set(f) == {"id", "person", "path", "kind", "size", "modified", "created", "text"}, f"{where}: wrong fields")
    root = ROOTS.get(f["person"], "?")
    check(f["path"].startswith(root + "\\"), f"{where}: not under the folder of person {f['person']}")
    parent, _, name = f["path"].rpartition("\\")
    check(parent == root or parent.lower() in folders, f"{where}: the folder it is in is missing")
    check(not re.search(r'[<>:"/|?*]', name), f"{where}: not a name Windows allows")
    if f["kind"] == "Folder":
        check(f["size"] == 0 and f["text"] is None, f"{where}: a folder with size or text")
    else:
        extension = name.rpartition(".")[2].lower() if "." in name else ""
        check(f["kind"] == kinds.get(extension, "Other"), f"{where}: kind {f['kind']} does not fit the extension")
        check(f["size"] > 0, f"{where}: no size")
    for field in ("modified", "created"):
        check(date(2022, 1, 1) <= day(f[field]) <= TODAY, f"{where}: {field} {f[field]} is outside 2022 to today")
    if f["text"] is not None:
        words = len(f["text"].split())
        check(30 <= words <= 300, f"{where}: {words} words of text")
with_text = sum(1 for f in files if f["text"])
check(1400 <= len(files) <= 1600, f"{len(files)} entries, about 1,500 wanted")
check(with_text >= 450, f"only {with_text} entries with text")

# --- nothing personal
# Sizes are left out: a file of a few GB is a number of ten digits too.
written = "\n".join(f"{f['path']}\n{f['text'] or ''}" for f in files)
for label, text in (("filer.json", written), ("spoergsmaal.json", raw_questions)):
    for what, pattern in (
        ("CPR-like number", r"(?<!\d)\d{6}[-\s]?\d{4}(?!\d)"),
        ("e-mail address", r"[\w.+-]+@[\w-]+\.\w+"),
        ("phone number", r"(?<!\d)(?:\+45\s?\d|\d{2} \d{2} \d{2} \d{2}(?!\d))"),
    ):
        found = re.findall(pattern, text)
        check(not found, f"{label}: {what}: {found[:5]}")

# --- the questions
check(len(questions) == 200, f"{len(questions)} questions, 200 wanted")
check(len({q["id"] for q in questions}) == len(questions), "question ids are not unique")
texts = Counter((q["person"], normalize(q["question"])) for q in questions)
check(max(texts.values()) == 1, f"the same question twice: {[t for t, n in texts.items() if n > 1]}")
for i, q in enumerate(questions):
    mine = set(normalize(q["question"]).split())
    for other in questions[:i]:
        theirs = set(normalize(other["question"]).split())
        same = q["person"] == other["person"] and len(mine & theirs) / len(mine | theirs) >= 0.75
        check(not same, f"{q['id']} and {other['id']} are nearly the same question")

leaks = []
for q in questions:
    where = f"{q['id']} '{q['question']}'"
    required = {"id", "person", "question", "expected", "acceptable", "category", "difficulty", "split", "why"}
    check(required <= set(q) <= required | {"time"}, f"{where}: wrong fields")
    check(q["category"] in CATEGORIES, f"{where}: unknown category {q['category']}")
    check(q["difficulty"] in ("let", "middel", "svær"), f"{where}: unknown difficulty {q['difficulty']}")
    check(bool(q["why"].strip()) and "\n" not in q["why"], f"{where}: 'why' has to be one line")
    answers = q["expected"] + q["acceptable"]
    check(len(set(answers)) == len(answers), f"{where}: an answer is listed twice")
    missing = [a for a in answers if a not in by_id]
    check(not missing, f"{where}: unknown files {missing}")
    if missing:
        continue
    check(all(by_id[a]["person"] == q["person"] for a in answers), f"{where}: an answer belongs to another person")
    if q["category"] == NO_ANSWER:
        check(not answers, f"{where}: should have no answer")
        continue
    check(bool(q["expected"]), f"{where}: has no answer")
    expected = [by_id[a] for a in q["expected"]]
    if q["category"] == "mappe":
        check(all(f["kind"] == "Folder" for f in expected), f"{where}: the answer is not a folder")

    # Dates: the period in the question is worked out again here, and the right files have to lie in it.
    wanted, given = period_in(q["question"]), q.get("time")
    check(wanted is None or given is not None, f"{where}: talks about time but has no 'time'")
    check(q["category"] != "tid" or given is not None, f"{where}: a time question without 'time'")
    if given and given["basis"] == "content":
        for f in expected:
            said = normalize(f["path"].rpartition("\\")[2] + " " + (f["text"] or ""))
            check(given["month"] in MONTHS and given["month"] in said and given["year"] in said, f"{where}: {f['path']} does not say {given['month']} {given['year']}")
    elif given:
        first, last = date.fromisoformat(given["from"]), date.fromisoformat(given["to"])
        check(wanted in (None, (first, last)), f"{where}: means {wanted}, but 'time' says {first} to {last}")
        for f in expected:
            check(first <= day(f[given["basis"]]) <= last, f"{where}: {f['path']} is from {f[given['basis']]}")

    # Does the question give the answer away? Yes when two thirds of its words are in the name of a right file.
    words = [w for w in normalize(" ".join(w for w in re.findall(r"\w+", q["question"].lower()) if w not in STOP)).split() if len(w) > 1]
    for f in expected:
        name = normalize(f["path"].rpartition("\\")[2])
        if words and sum(w in name for w in words) / len(words) >= 2 / 3:
            leaks.append(q)
            break

per_category = Counter(q["category"] for q in questions)
check(dict(per_category) == CATEGORIES, f"category counts: {dict(per_category)}")
per_split = Counter(q["split"] for q in questions)
check(dict(per_split) == SPLITS, f"split counts: {dict(per_split)}")
check(len(leaks) <= LEAK_LIMIT * len(questions), f"{len(leaks)} questions copy the file name")
open_answers = {a for q in questions if q["split"] == "offentlig" for a in q["expected"]}
shared = {a for q in questions if q["split"] == "laast" for a in q["expected"]} & open_answers
check(not shared, f"right answers used in both splits: {sorted(shared)}")

# --- the numbers
print(f"Files: {len(files)} ({', '.join(f'{p} {n}' for p, n in sorted(Counter(f['person'] for f in files).items()))}), "
      f"{len(folders)} folders, {with_text} with text")
print("Years: " + ", ".join(f"{y} {n}" for y, n in sorted(Counter(f["modified"][:4] for f in files if f["kind"] != "Folder").items())))
print(f"Questions: {len(questions)}, with more than one right file {sum(len(q['expected']) > 1 for q in questions)}, "
      f"with a second best {sum(bool(q['acceptable']) for q in questions)}")
print(f"\n{'category':<15}{'all':>5}{'let':>6}{'middel':>8}{'svær':>6}{'a':>5}{'b':>4}{'c':>4}{'laast':>7}")
for name in [*CATEGORIES, None]:
    rows = [q for q in questions if name in (None, q["category"])]
    count = lambda field, value: sum(q[field] == value for q in rows)
    print(f"{name or 'total':<15}{len(rows):>5}{count('difficulty', 'let'):>6}{count('difficulty', 'middel'):>8}{count('difficulty', 'svær'):>6}"
          f"{count('person', 'a'):>5}{count('person', 'b'):>4}{count('person', 'c'):>4}{count('split', 'laast'):>7}")
print(f"\nQuestions that copy the file name: {len(leaks)} of {len(questions)} ({len(leaks) / len(questions):.0%}, limit {LEAK_LIMIT:.0%})")
if "--vis" in sys.argv:
    for q in leaks:
        print(f"  {q['id']} {q['question']}")

for e in errors:
    print("ERROR", e)
print("\nOK" if not errors else f"\n{len(errors)} errors")
sys.exit(1 if errors else 0)
