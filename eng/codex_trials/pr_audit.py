"""Check the published measurements across all series without Git, .NET, Codex or network access."""

import csv
from datetime import datetime, timedelta
import re

from pr_chart import render, series as chart_data
from pr_metrics import markdown
from pr_refusals import describe
from pr_report import audit
from pr_sessions import ARMS, read
from pr_workspace import DATA, SERIES, Series, check


def read_text(path):
    return path.read_text(encoding="utf8")


def check_tables(name, study, rows):
    folder = study.path
    check(read_text(folder / "measurements.md") == markdown(study, rows), f"{name} tables differ")
    if name in ("primary", "validation", "confirmation", "guidance"):
        expected = render(chart_data(rows, "installed", study), study.rounds)
        check(read_text(folder / "by-pr.svg") == expected, f"{name} chart differs")
    if name in ("confirmation", "guidance"):
        describe(read_text(folder / "refusals.csv"), rows)


def check_attempt(row, study, plan, prompts, identities, intervals):
    fingerprint = row["session_sha256"]
    check(re.fullmatch("[a-f0-9]{64}", fingerprint) and fingerprint not in identities, "Reused or invalid session")
    identities.add(fingerprint)
    start = datetime.fromisoformat(row["started"])
    intervals.append((start - timedelta(microseconds=row["prep_ns"] / 1000),
                      start + timedelta(microseconds=row["elapsed_ns"] / 1000)))

    task = study.tasks[row["task"]]
    arm = row["arm"]
    skill = plan["builds"].get(arm, {}).get("SKILL.md")
    key = task["base"], task["request"], skill, arm == "prepared"
    expected = prompts.setdefault(key, row["prompt_sha256"])
    check(expected == row["prompt_sha256"], "Prompt changed for the same request and skill")


def main():
    identities = set()
    intervals = []
    prompts = {}
    controls = {}
    solutions = set()
    accepted = 0
    for name in SERIES:
        study = Series(name)
        print(name)
        rows, _ = audit(study.path, False, study)
        plan = read(study.path / "plan.json")
        tests = read(study.path / "controls.json")
        for task in study.names:
            check(controls.setdefault(task, tests[task]) == tests[task], f"Different controls for {task}")
        for row in rows:
            check_attempt(row, study, plan, prompts, identities, intervals)
            solutions.add((row["task"], row["after_sha256"]))
            accepted += row["result"] == "passed"
        check_tables(name, study, rows)
        for arm in ARMS:
            group = [row for row in rows if row["arm"] == arm]
            print(arm, sum(row["result"] == "passed" for row in group), "/", len(group), "passed,",
                  sum(row["wall_ms"] for row in group) / 1000, "seconds,",
                  sum(row["total_tokens"] for row in group), "tokens")

    intervals.sort()
    check(all(a[1] <= b[0] for a, b in zip(intervals, intervals[1:])), "Overlapping measured sessions")
    with (DATA / "development.csv").open(encoding="utf8", newline="") as stream:
        pilots = [row["session_sha256"] for row in csv.DictReader(stream)]
    check(len(set(pilots)) == len(pilots) and not identities.intersection(pilots), "Reused development session")
    print(len(identities), "distinct scored sessions,", len(controls), "PRs,", accepted, "passed,",
          len(solutions), "distinct submissions across series,", len(pilots), "separate development sessions")


if __name__ == "__main__":
    main()
