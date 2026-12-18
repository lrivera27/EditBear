"""Audit PR session measurements and replay the submitted C# changes without using a model."""

import argparse
import csv
import difflib
import json
import random
import re
import shutil
import statistics
from pathlib import Path

from pr_sessions import (ARMS, PullRequest, configure, key, prepare_context, prompt, read,
                         schedule, status, summarize)
from pr_workspace import PRIMARY, SERIES, Series, changed, check, check_path, detected, passed, snapshot
from verify import digest, populate, sha, workspace


def encode(value):
    return json.dumps(value, separators=(",", ":"), sort_keys=True)


def write_lines(path, values):
    with path.open("w", encoding="utf8", newline="\n") as stream:
        for value in values:
            stream.write(encode(value) + "\n")


def read_lines(path):
    with path.open(encoding="utf8") as stream:
        return [json.loads(line) for line in stream]


def edits(original, updated):
    # Zero-based, half-open ranges of original lines. No surrounding source or full project copies.
    before = original.splitlines(keepends=True)
    after = updated.splitlines(keepends=True)
    opcodes = difflib.SequenceMatcher(None, before, after, autojunk=False).get_opcodes()
    return [[lo, hi, b"".join(after[a:b]).decode("utf8")] for tag, lo, hi, a, b in opcodes if tag != "equal"]


def apply(original, patch):
    items = original.splitlines(keepends=True)
    result = []
    start = 0
    for lo, hi, text in patch:
        check(start <= lo <= hi <= len(items), "Invalid patch bounds")
        result.extend(items[start:lo])
        result.append(text.encode("utf8"))
        start = hi
    return b"".join([*result, *items[start:]])


def replay(pr, row, changes):
    check(row["before_sha256"] == digest(pr.before), "Unexpected upstream source")
    files = pr.before.copy()
    for name in row["removed"]:
        files.pop(name)
    for path, patch in changes.items():
        check_path(path)
        check(path not in row["removed"], "Duplicate deletion")
        files[path] = apply(files.get(path, b""), patch)
    check(row["changed"] == changed(pr.before, files), "Changed paths differ")
    check(row["after_sha256"] == digest(files), "Different submission")
    return files


def intervals(actions):
    # Avoid counting parallel subprocesses twice.
    end = busy = 0
    for a in sorted(actions, key=lambda v: v["start_ns"]):
        busy += max(0, a["end_ns"] - max(a["start_ns"], end))
        end = max(end, a["end_ns"])
    return busy


def command_notes(folder):
    # Store one-based action numbers, never commands or local skill paths.
    found = dict(host_skill=[], ambiguous=[], conditional_refusal=[])
    index = 0
    reconnects = []
    clock = read(folder / "timing.json")
    for event, ns in zip(read_lines(folder / "events.jsonl"), clock["at_ns"], strict=True):
        if event["type"] == "error" and event.get("message", "").startswith("Reconnecting"):
            reconnects.append(ns)
        item = event.get("item", {})
        if event["type"] != "item.completed" or item["type"] not in ("command_execution", "file_change"):
            continue
        index += 1
        command = item.get("command", "").replace("\\", "/")
        output = item.get("aggregated_output") or ""
        if re.search(r"(?i)/\.(?:codex|agents)/skills/[^/]+/skill\.md", command):
            found["host_skill"].append(index)
        if "editbear.dll" not in command.lower():
            continue
        if re.search(r" is ambiguous\. Try |Choose one unique VB method", output):
            found["ambiguous"].append(index)
        if "Review conditional compilation in " in output:
            found["conditional_refusal"].append(index)
    return found, reconnects


def metrics(row):
    keys = ("record", "task", "round", "position", "arm", "result", "wall_ms", "input_tokens",
            "cached_input_tokens", "uncached_input_tokens", "output_tokens", "reasoning_tokens", "total_tokens",
            "tool_calls", "shell", "patches", "failed_calls", "editbear", "verified_writes", "context_chars")
    actions = row["actions"]
    tests = [a for a in actions if "test" in a["kind"]]
    first = min((a["start_ns"] for a in actions), default=0)
    background = row["elapsed_ns"] - intervals(actions)
    grade = row["checks"]
    return dict({k: row[k] for k in keys}, first_action_ms=round(first / 1e6),
                reconnect_notices=len(row["reconnect_ns"]),
                host_skill_commands=len(row["notes"]["host_skill"]), ambiguities=len(row["notes"]["ambiguous"]),
                conditional_refusals=len(row["notes"]["conditional_refusal"]),
                outside_actions_ms=round(background / 1e6), test_shell_ms=round(intervals(tests) / 1e6),
                preparation_ms=round(row["prep_ns"] / 1e6), returned_chars=sum(a["chars"] for a in actions),
                changed_count=len(row["changed"]), observed_pass=row["observed"].get("passed"),
                upstream_pass=grade.get("upstream", {}).get("passed"), submission_pass=grade.get("submission", {}).get("passed"),
                regression_failure=grade.get("regression", {}).get("failed"),
                regression_errors=" ".join(grade.get("regression", {}).get("errors", [])))


def csv_text(rows):
    import io
    stream = io.StringIO(newline="")
    writer = csv.DictWriter(stream, list(metrics(rows[0])), lineterminator="\n")
    writer.writeheader()
    writer.writerows(map(metrics, rows))
    return stream.getvalue()


def validate(row, item, control):
    check(all(row[k] == v for k, v in item.items()), "Workflow or order changed")
    check(row["before_sha256"] == control["before"], "Unexpected parent checkout")
    check(row["wall_ms"] == round((row["elapsed_ns"] + row["prep_ns"]) / 1e6), "Timing differs")
    check((row["prep_ns"] > 0) == (item["arm"] == "prepared"), "Unexpected context timing")
    for action in row["actions"]:
        check(row["prep_ns"] <= action["start_ns"] <= action["end_ns"] <= row["prep_ns"] + row["elapsed_ns"],
              "Tool interval beyond the clock")
    check(all(0 <= ns <= row["elapsed_ns"] for ns in row["reconnect_ns"]), "Invalid reconnect time")
    for positions in row["notes"].values():
        check(positions == sorted(set(positions)) and all(1 <= i <= len(row["actions"]) for i in positions),
              "Invalid action index")
    check(row["shell"] + row["patches"] == len(row["actions"]), "Different action count")
    check(sum(a["kind"] == "patch" for a in row["actions"]) == row["patches"], "Different patch count")
    check(sum(bool(a["code"]) or a["status"] != "completed" for a in row["actions"]) == row["failed_calls"],
          "Different failure count")
    check(row["result"] == status(row), "Grade differs")
    check(row["arm"] != "direct" or not row["editbear"], "Contaminated direct session")
    check(row["arm"] == "prepared" or row["context_chars"] == 0, "Unexpected input context")
    if row["result"] == "incomplete":
        return
    check(row["status"] == "complete" and row["session_sha256"], "Missing session identity")
    check(row["input_tokens"] == row["cached_input_tokens"] + row["uncached_input_tokens"], "Input accounting")
    check(row["total_tokens"] == row["input_tokens"] + row["output_tokens"], "Total accounting")
    if row["result"] == "passed":
        checks = row["checks"]
        check(checks["upstream"]["passed"] == control["merged"]["passed"], "Upstream tests missing")
        check(checks["submission"]["passed"] > control["parent"]["passed"], "New test missing")
        check(passed(checks["upstream"]) and passed(checks["submission"]), "Failing test run")
        check(detected(checks["regression"]), "No regression detected")


def export(repo, raw, output, partial, series=PRIMARY):
    check(not output.exists(), "Choose an empty output location")
    check(read(raw / "plan.json") == read(series.path / "plan.json"), "Collection plan changed")
    records = []
    patches = {}
    prior = None
    for item in schedule(series):
        if item["task"] != prior:
            pr = PullRequest(repo, item["task"], series)
            prior = item["task"]
        name = key(item)
        attempt = 1
        while True:
            folder = raw / (name if attempt == 1 else f"{name}-{attempt}")
            if partial and not (folder / "result.json").is_file():
                break
            row = read(folder / "result.json")
            actual = summarize(pr, item, folder)
            check(all(row[k] == v for k, v in actual.items()), f"Different trace: {name}")
            row["notes"], row["reconnect_ns"] = command_notes(folder)
            updates = snapshot(folder / "updates")
            patch = {p: edits(pr.before.get(p, b""), data) for p, data in updates.items()}
            replay(pr, row, patch)
            content = encode(patch).encode("utf8")
            address = sha(content)
            row["patch_sha256"] = address
            patches[address] = patch
            records.append(row)
            if row["result"] != "incomplete":
                break
            attempt += 1
        if partial and not (folder / "result.json").is_file():
            break
    check(records, "No completed records")
    output.mkdir()
    write_lines(output / "events.jsonl", records)
    write_lines(output / "submissions.jsonl", (dict(sha256=addr, changes=value) for addr, value in patches.items()))
    complete = [r for r in records if r["result"] != "incomplete"]
    (output / "sessions.csv").write_text(csv_text(complete), encoding="utf8", newline="\n")


def audit(directory, partial, series=PRIMARY):
    plan = read(series.path / "plan.json")
    check(plan["plan"] == list(schedule(series)), "Unexpected order")
    task_hash = sha((series.path / "tasks.json").read_text(encoding="utf8").encode("utf8"))
    check(task_hash == plan["tasks_sha256"], "Changed task descriptions")
    controls = read(series.path / "controls.json")
    patches = {}
    for blob in read_lines(directory / "submissions.jsonl"):
        check(sha(encode(blob["changes"]).encode("utf8")) == blob["sha256"], "Changed patch")
        patches[blob["sha256"]] = blob["changes"]
    all_rows = read_lines(directory / "events.jsonl")
    complete = []
    sessions = set()
    used = set()
    for row in all_rows:
        check(len(complete) < len(plan["plan"]), "Extra measurement")
        item = plan["plan"][len(complete)]
        check(row["record"] not in used, "Duplicate record")
        used.add(row["record"])
        validate(row, item, controls[item["task"]])
        check(row["patch_sha256"] in patches, "Missing patch")
        if row["session_sha256"]:
            check(row["session_sha256"] not in sessions, "Reused session")
            sessions.add(row["session_sha256"])
        if row["result"] != "incomplete":
            complete.append(row)
    check(complete and (partial or len(complete) == len(plan["plan"])), "Incomplete schedule")
    check({r["patch_sha256"] for r in all_rows} == patches.keys(), "Unreferenced patch")
    check(csv_text(complete) == (directory / "sessions.csv").read_text(encoding="utf8"), "Changed CSV")
    print(len(complete), "completed sessions and", len(all_rows) - len(complete), "incomplete attempts")
    return complete, patches


def verify_submissions(repo, rows, patches, configs, recheck, show, series=PRIMARY):
    controls = read(series.path / "controls.json")
    expected = read(series.path / "plan.json")["builds"]
    count = 0
    seen = {}
    for name in series.names:
        selected = [row for row in rows if name == row["task"] and (not show or show == row["record"])]
        if not selected:
            continue
        pr = PullRequest(repo, name, series)
        check(digest(pr.merged) == controls[name]["after"], "Upstream merge mismatch")
        if configs:
            for arm, path in configs.items():
                if path:
                    for file, fingerprint in expected[arm].items():
                        check(sha((path.parent / file).read_bytes()) == fingerprint, f"Different {arm} build")
            with workspace() as temp:
                populate(temp / "src", pr.before)
                shutil.copytree(configs["prepared"].parent, temp / "tool")
                context = prepare_context(temp / "src", pr.item["request"])
        for row in selected:
            files = replay(pr, row, patches[row["patch_sha256"]])
            if configs:
                text = prompt(pr.item["request"], pr.command, configs[row["arm"]])
                if row["arm"] == "prepared":
                    check(len(context) == row["context_chars"], "Different attached context length")
                    text += context
                check(sha(text.encode("utf8")) == row["prompt_sha256"], "Different prompt")
            if show:
                for file in row["changed"]:
                    a = pr.before.get(file, b"").decode("utf8").splitlines()
                    b = files.get(file, b"").decode("utf8").splitlines()
                    print("\n".join(difflib.unified_diff(a, b, "a/" + file, "b/" + file, lineterm="")))
                return
            if recheck:
                source = name, row["after_sha256"]
                if source not in seen:
                    with workspace() as logs:
                        seen[source] = pr.grade(files, controls[name], logs)
                    print(row["record"], seen[source]["grade"], flush=True)
                check(seen[source] == row["checks"], f"Different test outcome: {row['record']}")
            count += 1
    check(not show, f"Unknown record: {show}")
    print(f"Reconstructed {count} submissions. Regraded {len(seen)} distinct trees.")


def pairs(rows, first, second, passing=False):
    by_key = {(r["task"], r["round"], r["arm"]): r for r in rows}
    matched = []
    for a in rows:
        if a["arm"] != first:
            continue
        b = by_key.get((a["task"], a["round"], second))
        if b is None or passing and (a["result"] != "passed" or b["result"] != "passed"):
            continue
        matched.append((a, b))
    return matched


def comparison(matched, metric):
    names = sorted({a["task"] for a, b in matched})
    totals = [(sum(a[metric] for a, b in matched if a["task"] == k),
               sum(b[metric] for a, b in matched if a["task"] == k)) for k in names]

    def ratio(selected):
        return sum(a for a, b in selected) / sum(b for a, b in selected)

    rng = random.Random(20261218)
    runs = [ratio(rng.choices(totals, k=len(names))) for _ in range(10000)]
    bounds = statistics.quantiles(runs, n=40, method="inclusive")
    return dict(factor=ratio(totals), lower=bounds[0], upper=bounds[-1],
                wins=sum(a[metric] > b[metric] for a, b in matched), n=len(matched))


def report(rows, series=PRIMARY):
    for arm in ARMS:
        group = [metrics(row) for row in rows if row["arm"] == arm]
        if not group:
            continue
        print(arm, sum(r["result"] == "passed" for r in group), "/", len(group), "passed",
              sum(r["wall_ms"] for r in group) / 1000, "s", sum(r["total_tokens"] for r in group), "tokens")
        for name in series.names:
            task = [r for r in group if r["task"] == name]
            if task:
                print(" ", name, "median [min, max]", end="")
                for field in ("wall_ms", "total_tokens"):
                    values = [r[field] for r in task]
                    print(f" {field} {statistics.median(values)} [{min(values)}, {max(values)}]", end="")
                print()
    for a, b in (("direct", "installed"), ("direct", "prepared"), ("release", "installed"), ("installed", "prepared")):
        for passing in (False, True):
            matched = pairs(rows, a, b, passing)
            if not matched:
                continue
            print(a, "/", b, "passing pairs" if passing else "all pairs", len(matched))
            for metric in ("wall_ms", "total_tokens"):
                stats = comparison(matched, metric)
                print(" ", metric, "{factor:.3f}x [{lower:.3f}, {upper:.3f}], {wins} wins".format(**stats))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=SERIES, default="primary")
    parser.add_argument("--directory", type=Path, help="Review output or existing evidence")
    parser.add_argument("--export", type=Path, help="Create a review copy from private traces")
    parser.add_argument("--partial", action="store_true", help="Inspect a prefix of the schedule during collection")
    parser.add_argument("--repo", type=Path, help="Reconstruct solutions with a prepared bare store")
    parser.add_argument("--release", type=Path, help="Recompute prompts and hashes with both exact builds")
    parser.add_argument("--candidate", type=Path)
    parser.add_argument("--diff", help="Display one submitted change")
    parser.add_argument("--recheck", type=Path, help="Run the tests again with a pre-warmed NuGet cache")
    args = parser.parse_args()
    series = Series(args.series)
    directory = args.directory or series.path
    if any([args.export, args.recheck, args.diff, args.release, args.candidate]) and not args.repo:
        parser.error("Supply --repo with a prepared bare store")
    if bool(args.release) != bool(args.candidate):
        parser.error("Supply both builds or neither")
    if args.export:
        export(args.repo, args.export, directory, args.partial, series)
    rows, patches = audit(directory, args.partial, series)
    if args.repo:
        if args.recheck:
            configure(args.recheck)
        builds = None
        if args.candidate:
            builds = dict(direct=None, release=args.release.resolve(strict=True),
                          installed=args.candidate.resolve(strict=True), prepared=args.candidate.resolve(strict=True))
        verify_submissions(args.repo, rows, patches, builds, args.recheck, args.diff, series)
    if not args.diff:
        report(rows, series)


if __name__ == "__main__":
    main()
