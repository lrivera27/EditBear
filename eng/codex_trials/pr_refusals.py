"""Summarize rejected EditBear commands without publishing local command lines."""

import argparse
from collections import Counter
import csv
import io
from pathlib import Path
import re

from pr_report import audit, read_lines
from pr_workspace import check, Series
from verify import sha


def diagnostic(item):
    command = item.get("command", "")
    if "editbear.dll" not in command.lower() or not re.search(r"--(?:apply|preview)\b", command):
        return None
    output = item.get("aggregated_output") or ""
    if "Review conditional compilation" in output:
        return "conditional"
    if "Search incomplete. Unsupported encoding" in output:
        return "encoding"
    if "New C# compiler error" in output or "Fix the C# syntax error first" in output:
        first = re.search(r"error (CS\d+)", output)
        return first[1] if first else "compiler"
    if "Unexpected argument after change" in output:
        return "argument"
    if "The changes leave " in output and " unchanged." in output:
        return "unchanged"
    if re.search(r"Change \d+ (?:matched more than|found more than|expected)", output):
        return "count"
    if "No groups applied" in output or "No files written" in output:
        return "other"
    return None


def extract(raw, rows):
    output = io.StringIO(newline="")
    writer = csv.writer(output, lineterminator="\n")
    writer.writerow(["record", "action", "diagnostic"])
    for row in rows:
        path = raw / row["record"] / "events.jsonl"
        check(sha(path.read_bytes()) == row["events_sha256"], "Different raw events")
        position = 0
        for event in read_lines(path):
            item = event.get("item", {})
            if event["type"] != "item.completed" or item.get("type") not in ("command_execution", "file_change"):
                continue
            position += 1
            label = diagnostic(item)
            if label:
                writer.writerow([row["record"], position, label])
        check(position == len(row["actions"]), "Different action count")
    return output.getvalue()


def describe(text, rows):
    records = {row["record"]: row for row in rows}
    seen = set()
    affected = set()
    reasons = Counter()
    for entry in csv.DictReader(io.StringIO(text)):
        name = entry["record"]
        row = records[name]
        position = int(entry["action"])
        key = name, position
        check(key not in seen and 1 <= position <= len(row["actions"]), "Invalid action index")
        check(row["actions"][position - 1]["kind"].startswith(("editbear", "focus")), "Expected a tool command")
        check(row["arm"] != "direct", "Direct session contains an EditBear command")
        seen.add(key)
        affected.add(name)
        reasons[row["arm"], entry["diagnostic"]] += 1
    for arm in ("release", "installed", "prepared"):
        subset = [r for r in rows if r["arm"] == arm and r["record"] in affected]
        counts = {k: n for (a, k), n in reasons.items() if a == arm}
        print(arm, len(subset), "sessions", sum(counts.values()), "commands", counts)
    cases = {(r["task"], r["round"]) for r in rows if r["arm"] == "installed" and r["record"] in affected}
    for hits in (True, False):
        for arm in ("direct", "release", "installed"):
            subset = [r for r in rows if r["arm"] == arm and ((r["task"], r["round"]) in cases) == hits]
            print("with refusal" if hits else "without refusal", arm, len(subset),
                  sum(r["wall_ms"] for r in subset) / 1000, "s", sum(r["total_tokens"] for r in subset), "tokens")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=("confirmation", "guidance"), required=True)
    parser.add_argument("--directory", type=Path, help="Optional review directory of exported session data")
    parser.add_argument("--raw", type=Path, help="Write the summary from the private CLI logs")
    args = parser.parse_args()
    series = Series(args.series)
    directory = args.directory or series.path
    rows, _ = audit(directory, False, series)
    path = directory / "refusals.csv"
    if args.raw:
        text = extract(args.raw, rows)
        check(not path.exists() or text == path.read_text(encoding="utf8"), "Existing summary differs")
        path.write_text(text, newline="\n", encoding="utf8")
    describe(path.read_text(encoding="utf8"), rows)


if __name__ == "__main__":
    main()
