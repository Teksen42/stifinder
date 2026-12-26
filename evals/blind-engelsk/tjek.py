"""Checks the English blind test set. Python 3, standard library only.

    cd evals/blind-engelsk && py -3 tjek.py

Exit code 0 when everything holds, 1 when something is wrong. The file kinds are read from the app itself. When the
folder lies somewhere else, point STIFINDER_FILEKINDS at FileKinds.cs, or the kinds are not checked. Add --vis to list the
questions that copy a file name.
"""
import json
import os
import re
import sys
from collections import Counter
from datetime import date, datetime, timedelta
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
HERE = Path(__file__).resolve().parent
TODAY = date(2026, 12, 25)
ROOTS = {"d": r"C:\Users\tessa", "e": r"C:\Users\gwen"}
NO_ANSWER = "intet svar"
DANISH_FILE = "dansk fil"
CATEGORIES = {
    "navn": 8, "synonym": 10, "stavefejl": 8, "indhold": 15, "tid": 12, "type": 5, "sted": 5, "størrelse": 4,
    "omskrivning": 10, DANISH_FILE: 16, "mappe": 5, "version": 4, NO_ANSWER: 18,
}
SPLITS = {"offentlig": 60, "laast": 60}
FORMS = {"sætning": 60, "kort": 60}
PEOPLE = {"d": 60, "e": 60}
MONTHS = "january february march april may june july august september october november december".split()
WEEKDAYS = "monday tuesday wednesday thursday friday saturday sunday".split()
LEAK_LIMIT = 0.20
STOP = set(
    "a about am an and any are as at be been but by can can't could did didn't do does doing don't for from get got had has have he her "
    "his how i i'm i've if in is it it's its let me mine my no not of off on one or our out over please s she show so some t that that's "
    "the their them then there these they this those to up us ve was wasn't we we've were what what's when when's where where's which "
    "who whose why will with would you your find open see look looking file files folder".split())
DANISH_WORDS = set("og ikke det den til af som er på med skal du dig din har for ved om eller kan vi".split())

errors: list[str] = []


def check(ok: bool, message: str) -> None:
    if not ok:
        errors.append(message)


def normalize(text: str) -> str:
    text = text.lower().replace("å", "aa").replace("æ", "ae").replace("ø", "oe").replace("é", "e").replace("'", "").replace("’", "")
    return " ".join(re.findall(r"[a-z0-9]+", text))


def load_kinds() -> dict[str, str] | None:
    """Reads the extensions from the app itself, so the two can not drift apart. None when the app is not here."""
    given = os.environ.get("STIFINDER_FILEKINDS")
    source = Path(given) if given else HERE.parents[1] / "src/Stifinder.Core/Model/FileKinds.cs"
    if not source.is_file():
        return None
    found = re.findall(r'Add\(FileKind\.(\w+), "([^"]+)"\)', source.read_text(encoding="utf-8"))
    return {e: kind for kind, es in found for e in es.split()}


def whole_month(number: int) -> tuple[date, date]:
    """The latest month with that number that has begun by the test's own today."""
    year = TODAY.year if number <= TODAY.month else TODAY.year - 1
    after = date(year + number // 12, number % 12 + 1, 1)
    return date(year, number, 1), after - timedelta(1)


def period_in(question: str) -> tuple[date, date] | None:
    """The days a time expression means on the test's own today. None when the question has no such expression."""
    q = question.lower()
    monday = TODAY - timedelta(TODAY.weekday())
    if "yesterday" in q or "last night" in q or "on christmas eve" in q:
        return TODAY - timedelta(1), TODAY - timedelta(1)
    if match := re.search(rf"\b(?:on|last) ({'|'.join(WEEKDAYS)})\b", q):
        back = (TODAY.weekday() - WEEKDAYS.index(match[1])) % 7 or 7
        return TODAY - timedelta(back), TODAY - timedelta(back)
    if "week before last" in q:
        return monday - timedelta(14), monday - timedelta(8)
    if "last weekend" in q:
        return monday - timedelta(2), monday - timedelta(1)
    if "last week" in q:
        return monday - timedelta(7), monday - timedelta(1)
    if "this week" in q:
        return monday, TODAY
    if "last month" in q:
        return whole_month(TODAY.month - 1)
    if match := re.search(rf"\b(?:in|from|this|from this|last|since) ({'|'.join(MONTHS)})\b(?! \d)", q):
        return whole_month(MONTHS.index(match[1]) + 1)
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
        check(kinds is None or f["kind"] == kinds.get(extension, "Other"), f"{where}: kind {f['kind']} does not fit the extension")
        check(f["size"] > 0, f"{where}: no size")
    for field in ("modified", "created"):
        check(date(2022, 1, 1) <= day(f[field]) <= TODAY, f"{where}: {field} {f[field]} is outside 2022 to today")
    check(f["created"] <= f["modified"], f"{where}: changed before it was made")
    if f["text"] is not None:
        words = len(f["text"].split())
        check(30 <= words <= 300, f"{where}: {words} words of text")
with_text = sum(1 for f in files if f["text"])
per_person = Counter(f["person"] for f in files)
check(all(300 <= per_person[p] <= 420 for p in ROOTS) and set(per_person) == set(ROOTS), f"files per person: {dict(per_person)}")
check(with_text >= 360, f"only {with_text} entries with text")

# --- nothing personal
# Sizes are left out: a file of a few GB is a number of ten digits too.
written = "\n".join(f"{f['path']}\n{f['text'] or ''}" for f in files)
for label, text in (("filer.json", written), ("spoergsmaal.json", raw_questions)):
    for what, pattern in (
        ("CPR-like number", r"(?<!\d)\d{6}[-\s]?\d{4}(?!\d)"),
        ("e-mail address", r"[\w.+-]+@[\w-]+\.\w+"),
        ("phone number", r"(?<!\d)(?:\+4[45]\s?\d|\d{2} \d{2} \d{2} \d{2}(?!\d)|0\d{3,4} \d{3} ?\d{3,4})"),
    ):
        found = re.findall(pattern, text)
        check(not found, f"{label}: {what}: {found[:5]}")

# --- the questions
check(len(questions) == 120, f"{len(questions)} questions, 120 wanted")
check(len({q["id"] for q in questions}) == len(questions), "question ids are not unique")
for i, q in enumerate(questions):
    mine = set(normalize(q["question"]).split())
    for other in questions[:i]:
        theirs = set(normalize(other["question"]).split())
        check(len(mine & theirs) / len(mine | theirs) < 0.7, f"{q['id']} and {other['id']} are nearly the same question")
openings = Counter(" ".join(normalize(q["question"]).split()[:2]) for q in questions if q["form"] == "sætning")
check(max(openings.values()) <= 4, f"too many sentences open the same way: {openings.most_common(3)}")

leaks = []
for q in questions:
    where = f"{q['id']} '{q['question']}'"
    required = {"id", "person", "question", "expected", "acceptable", "category", "form", "difficulty", "split", "why"}
    check(required <= set(q) <= required | {"time"}, f"{where}: wrong fields")
    check(q["category"] in CATEGORIES, f"{where}: unknown category {q['category']}")
    check(q["difficulty"] in ("let", "middel", "svær"), f"{where}: unknown difficulty {q['difficulty']}")
    check(bool(q["why"].strip()) and "\n" not in q["why"], f"{where}: 'why' has to be one line")
    length = len(q["question"].split())
    check(2 <= length <= 6 if q["form"] == "kort" else length >= 6, f"{where}: {length} words does not fit the form {q['form']}")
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
    if q["category"] == DANISH_FILE:
        check(q["person"] == "d", f"{where}: only person d has Danish files")
        for f in expected:
            said = re.findall(r"\w+", (f["text"] or "").lower())
            check(sum(w in DANISH_WORDS for w in said) >= 0.12 * max(1, len(said)), f"{where}: {f['path']} is not in Danish")

    # Dates: the period in the question is worked out again here, and the right files have to lie in it.
    wanted, given = period_in(q["question"]), q.get("time")
    check(wanted is None or given is not None, f"{where}: talks about time but has no 'time'")
    check(q["category"] != "tid" or given is not None, f"{where}: a time question without 'time'")
    if given and given["basis"] == "content":
        month = MONTHS.index(given["month"]) + 1
        check(wanted is None or (wanted[0].year, wanted[0].month) == (int(given["year"]), month), f"{where}: means {wanted}, but 'time' says {given}")
        for f in expected:
            said = normalize(f["path"].rpartition("\\")[2] + " " + (f["text"] or ""))
            check(f"{given['month']} {given['year']}" in said, f"{where}: {f['path']} does not say {given['month']} {given['year']}")
    elif given:
        first, last = date.fromisoformat(given["from"]), date.fromisoformat(given["to"])
        check(first <= last <= TODAY, f"{where}: the period {first} to {last} is wrong")
        check(wanted in (None, (first, last)), f"{where}: means {wanted}, but 'time' says {first} to {last}")
        for f in expected:
            check(first <= day(f[given["basis"]]) <= last, f"{where}: {f['path']} is from {f[given['basis']]}")

    # Does the question give the answer away? Yes when two thirds of its words are in the name of a right file.
    words = [w for w in normalize(" ".join(w for w in re.findall(r"[\w'’]+", q["question"].lower()) if w.replace("’", "'") not in STOP)).split() if len(w) > 1]
    for f in expected:
        name = normalize(f["path"].rpartition("\\")[2])
        if words and sum(w in name for w in words) / len(words) >= 2 / 3:
            leaks.append(q)
            break

for field, wanted_counts in (("category", CATEGORIES), ("split", SPLITS), ("form", FORMS), ("person", PEOPLE)):
    counted = Counter(q[field] for q in questions)
    check(dict(counted) == wanted_counts, f"{field} counts: {dict(counted)}")
check(len(leaks) <= LEAK_LIMIT * len(questions), f"{len(leaks)} questions copy the file name")

# --- the two splits have to be alike, and nothing may be learned about the one from the other
for name, of, slack in (
    ("person", lambda q: q["person"], 0), ("form", lambda q: q["form"], 0), ("person and form", lambda q: (q["person"], q["form"]), 0),
    ("category", lambda q: q["category"], 1), ("difficulty", lambda q: q["difficulty"], 2),
    ("no answer", lambda q: q["category"] == NO_ANSWER, 0), ("no answer and form", lambda q: (q["category"] == NO_ANSWER, q["form"]), 1),
    ("no answer and person", lambda q: (q["category"] == NO_ANSWER, q["person"]), 1),
):
    total, locked = Counter(map(of, questions)), Counter(of(q) for q in questions if q["split"] == "laast")
    uneven = {k: (total[k] - locked[k], locked[k]) for k in total if abs(total[k] - 2 * locked[k]) > slack}
    check(not uneven, f"{name} is not even between the splits: {uneven}")
answers_in = {s: {a for q in questions if q["split"] == s for a in q["expected"] + q["acceptable"]} for s in SPLITS}
shared = answers_in["laast"] & answers_in["offentlig"]
check(not shared, f"answers used in both splits: {sorted(shared)}")

# --- the numbers
print(f"Files: {len(files)} ({', '.join(f'{p} {n}' for p, n in sorted(per_person.items()))}), {len(folders)} folders, {with_text} with text")
print("Years: " + ", ".join(f"{y} {n}" for y, n in sorted(Counter(f["modified"][:4] for f in files if f["kind"] != "Folder").items())))
print("Kinds: " + ("checked against the app" if kinds else "NOT checked, FileKinds.cs was not found"))
print(f"Questions: {len(questions)}, with more than one right file {sum(len(q['expected']) > 1 for q in questions)}, "
      f"with a second best {sum(bool(q['acceptable']) for q in questions)}")
print(f"\n{'category':<13}{'all':>5}{'let':>6}{'middel':>8}{'svær':>6}{'d':>5}{'e':>4}{'sætning':>9}{'kort':>6}{'offentlig':>11}{'laast':>7}")
for name in [*CATEGORIES, None]:
    rows = [q for q in questions if name in (None, q["category"])]
    count = lambda field, value: sum(q[field] == value for q in rows)
    print(f"{name or 'total':<13}{len(rows):>5}{count('difficulty', 'let'):>6}{count('difficulty', 'middel'):>8}{count('difficulty', 'svær'):>6}"
          f"{count('person', 'd'):>5}{count('person', 'e'):>4}{count('form', 'sætning'):>9}{count('form', 'kort'):>6}{count('split', 'offentlig'):>11}{count('split', 'laast'):>7}")
print(f"\nQuestions that copy the file name: {len(leaks)} of {len(questions)} ({len(leaks) / len(questions):.0%}, limit {LEAK_LIMIT:.0%})")
if "--vis" in sys.argv:
    for q in leaks:
        print(f"  {q['id']} {q['question']}")

for e in errors:
    print("ERROR", e)
print("\nOK" if not errors else f"\n{len(errors)} errors")
sys.exit(1 if errors else 0)
