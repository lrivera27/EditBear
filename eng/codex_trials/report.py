"""Export an allowlist of paired-session evidence and replay the submitted source offline."""

import argparse
import csv
from dataclasses import replace
import difflib
import io
import json
from pathlib import Path
import re
import statistics

from run import measures, prompt
from tickets import TICKETS
from verify import check, digest, encoded, sha, snapshot


COLUMNS = """record task round position arm status check_status wall_ms first_action_ms build_ms input_tokens
cached_input_tokens uncached_input_tokens output_tokens reasoning_tokens total_tokens
tool_calls shell patches failed_calls editbear verified_writes changed_count""".split()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf8"))


def json_lines(path):
    return [json.loads(line) for line in path.read_text(encoding="utf8").splitlines()]


def recover(ticket, row, blobs):
    files = encoded(ticket.before)
    allowed = set(ticket.before) | set(ticket.reference)
    for name, fingerprint in row["changes"].items():
        require(name in allowed, "Unexpected source path")
        if fingerprint is None:
            files.pop(name)
            continue
        data = blobs[fingerprint].encode("utf8")
        require(sha(data) == fingerprint and files.get(name) != data, "Incorrect changed file")
        files[name] = data
    return files


def csv_text(rows):
    output = io.StringIO()
    writer = csv.DictWriter(output, fieldnames=COLUMNS, lineterminator="\n")
    writer.writeheader()
    for row in rows:
        writer.writerow({k: row.get(k) for k in COLUMNS})
    return output.getvalue()


def export(private, destination):
    """Keep raw logs, actual session IDs, shell text and machine paths private."""
    plan = read(private / "plan.json")
    result = []
    blobs = {}
    for row in json_lines(private / "results.jsonl"):
        session = private / row["record"]
        clock = read(session / "timing.json")
        expected = measures(session, clock)
        require(all(row[k] == v for k, v in expected.items() if k != "status"), "Event extraction mismatch")
        times = clock["at_ns"]
        require(times == sorted(times) and times[-1] <= clock["elapsed_ns"], "Inconsistent event times")
        events = json_lines(session / "events.jsonl")
        starts = [ns for event, ns in zip(events, times, strict=True)
                  if event["type"] == "item.started" and event["item"]["type"] in ("command_execution", "file_change")]
        row["first_action_ms"] = round(starts[0] / 1_000_000) if starts else None
        completed = [event for event in events if event["type"] == "turn.completed"]
        require(len(completed) == int(row["status"] != "incomplete"), "Review incomplete session")
        require(sha((session / "prompt.txt").read_bytes()) == row["prompt_sha256"], "Prompt mismatch")
        final = snapshot(session / "after")
        require(digest(final) == row["after_sha256"], "Final tree mismatch")
        ticket = TICKETS[row["task"]]()
        original = encoded(ticket.before)
        changed = sorted(k for k in original.keys() | final.keys() if original.get(k) != final.get(k))
        require(changed == row["changed_files"], "Changed paths mismatch")
        changes = {}
        for name in changed:
            if name not in final:
                changes[name] = None
                continue
            require(name in ticket.reference, "Review unexpected file before publishing")
            content = final[name].decode("utf8")
            require(not re.search(r"(?i)[A-Z]:[\\/]|/home/|/Users/|AppData|codex-case-|\.codex[\\/]", content),
                    "Review a possible workstation identifier")
            key = sha(final[name])
            changes[name] = key
            blobs[key] = content
        row["changed_count"] = len(changes)
        evidence = {k: row[k] for k in COLUMNS if k in row}
        evidence.update({k: row[k] for k in ("started", "session_sha256", "events_sha256", "timeline",
                        "cli_sha256", "before_sha256", "prompt_sha256", "after_sha256", "build_sha256")})
        evidence.update(changes=changes, elapsed_ns=clock["elapsed_ns"],
                        usage=completed[0]["usage"] if completed else None)
        result.append(evidence)

    validate(plan, result, blobs)
    destination.mkdir()
    for name, payload in (("plan", plan), ("solutions", blobs)):
        data = json.dumps(payload, ensure_ascii=False, indent=2) + "\n"
        (destination / f"{name}.json").write_text(data, encoding="utf8", newline="\n")
    lines = "".join(json.dumps(item, ensure_ascii=False, separators=(",", ":")) + "\n" for item in result)
    (destination / "events.jsonl").write_text(lines, encoding="utf8", newline="\n")
    (destination / "sessions.csv").write_text(csv_text(result), encoding="utf8", newline="\n")


def check_timeline(row):
    commands = [line.split() for line in row["timeline"]]
    times = [int(parts[0]) for parts in commands]
    require(sorted(times) == times and all(0 <= t <= row["wall_ms"] for t in times), "Invalid event order")
    calls = [parts[1] for parts in commands]
    require(all(c in ("patch", "shell", "editbear", "shell+build", "editbear+build") for c in calls),
            "Unknown command")
    require(calls.count("patch") == row["patches"] and len(calls) - row["patches"] == row["shell"],
            "Command count mismatch")
    require(any(c.startswith("editbear") for c in calls) == row["editbear"], "CLI use mismatch")
    require(sum(parts[2:] == ["failed"] for parts in commands) == row["failed_calls"], "Failure count mismatch")
    builds = [t for t, c in zip(times, calls) if c.endswith("+build")]
    require((builds[-1] if builds else None) == row["build_ms"], "Build time mismatch")


def validate(plan, rows, blobs):
    completed = [r for r in rows if r["status"] != "incomplete"]
    actual = [[r[k] for k in ("round", "task", "position", "arm")] for r in completed]
    require(actual == plan["plan"], "Incomplete or reordered sessions")
    require(len({r["record"] for r in rows}) == len(rows), "Duplicate record")
    require(len({r["session_sha256"] for r in completed}) == len(completed), "Session reuse")
    for row in rows:
        task = row["task"]
        arm = row["arm"]
        ticket = TICKETS[task]()
        require(row["before_sha256"] == plan["tasks"][task]["before"] == digest(encoded(ticket.before)),
                "Task inputs differ")
        require(row["prompt_sha256"] == plan["tasks"][task]["prompts"][arm], "Unexpected prompt")
        require(row["cli_sha256"] == plan["builds"][arm], "Unexpected tool build")
        require(row["wall_ms"] == round(row["elapsed_ns"] / 1_000_000), "Elapsed time mismatch")
        check_timeline(row)
        require(len(row["changes"]) == row["changed_count"], "Invalid change count")
        require(digest(recover(ticket, row, blobs)) == row["after_sha256"], "Final source digest mismatch")
        if row["status"] == "incomplete":
            continue
        usage = row["usage"]
        for key in ("input_tokens", "cached_input_tokens", "output_tokens"):
            require(row[key] == usage[key], "Token count mismatch")
        require(row["reasoning_tokens"] == usage.get("reasoning_output_tokens"), "Reasoning tokens mismatch")
        require(row["uncached_input_tokens"] + row["cached_input_tokens"] == row["input_tokens"], "Input mismatch")
        require(row["total_tokens"] == usage["input_tokens"] + usage["output_tokens"], "Total tokens mismatch")
        require(not usage.get("cache_write_input_tokens"), "Unexpected cache writes")
        require(arm != "direct" or not row["editbear"], "Direct session invoked EditBear")
        if row["status"] == "passed":
            require(row["check_status"] == "passed" and set(row["changes"]) == ticket.changed, "Scope mismatch")
            require(row["build_sha256"] and 0 < row["first_action_ms"] <= row["build_ms"] <= row["wall_ms"],
                    "Missing build")


def load_public(root):
    plan, rows = read(root / "plan.json"), json_lines(root / "events.jsonl")
    blobs = read(root / "solutions.json")
    validate(plan, rows, blobs)
    require(csv_text(rows) == (root / "sessions.csv").read_text(encoding="utf8"), "CSV mismatch")
    return rows, blobs


def check_inputs(plan, prior, candidate):
    """Reconstruct the exact prompts without starting a Codex session."""
    builds = {"direct": None, "candidate": candidate}
    if prior is not None:
        builds["prior"] = prior
    require(set(builds) == set(plan["builds"]), "Supply the same builds used in the plan")
    for arm, path in builds.items():
        if path is not None:
            require(sha(path.read_bytes()) == plan["builds"][arm], f"Different DLL for {arm}")
        for task, details in plan["tasks"].items():
            text = prompt(TICKETS[task](), path)
            require(sha(text.encode("utf8")) == details["prompts"][arm], f"Different prompt for {task} {arm}")
    print("Builds and prompts match across", len(plan["tasks"]), "tasks and", len(builds), "workflows")


def replay(rows, blobs, same_build):
    # Identical final sources for the same task share one rebuild and hidden probe.
    seen = {}
    for row in rows:
        ticket = TICKETS[row["task"]]()
        files = recover(ticket, row, blobs)
        binary = row["build_sha256"] if same_build else None
        key = (row["task"], row["after_sha256"], binary)
        if key not in seen:
            seen[key] = check(ticket, files, binary)
            print(row["record"], seen[key][0], flush=True)
        status, log = seen[key]
        require(status == row["check_status"], f"Different grade for {row['record']}.\n{log}")
    print(f"Rechecked {len(rows)} submissions across {len(seen)} distinct cases")


def show_diff(rows, blobs, record):
    wanted = [r for r in rows if r["record"] == record]
    require(len(wanted) == 1, "Choose a record from sessions.csv")
    row = wanted[0]
    ticket = TICKETS[row["task"]]()
    actual = recover(ticket, row, blobs)
    for name in sorted(row["changes"]):
        old = ticket.before.get(name, "").splitlines()
        new = actual.get(name, b"").decode("utf-8-sig").splitlines()
        print("\n".join(difflib.unified_diff(old, new, "a/" + name, "b/" + name, lineterm="")))


def audit_search(rows, blobs):
    """A post-run check motivated by reviewing the implementations. Leave the frozen grade intact."""
    original = TICKETS["exclusions"]()
    extra = """
Put("tests/Billing.csproj", "<Project />");
var directory = System.IO.Path.Combine(root, "tests");
if (SourceSearch.Run("find", "Read", directory, "--exclude-tests").Count > 0)
{
    throw new Exception("Included a named test directory");
}
"""
    ticket = replace(original, probe=original.probe + extra)
    baseline, details = check(ticket, encoded(ticket.reference))
    require(baseline == "passed", "Additional check failed on reference: " + details)
    cache = {}
    failures = []
    for row in rows:
        if row["task"] != "exclusions" or row["status"] != "passed":
            continue
        key = row["after_sha256"]
        if key not in cache:
            files = recover(ticket, row, blobs)
            cache[key] = check(ticket, files)
        status, log = cache[key]
        if status != "passed":
            require(status == "behavior" and "Included a named test directory" in log, log)
            failures.append(row["record"])
        print(row["record"], status, flush=True)
    print("Failed the extra check:", ", ".join(failures) or "none")
    print("Excluding pairs where either solution failed any check")
    audited = [dict(r, status="extra-check-failed") if r["record"] in failures else r
               for r in rows if r["status"] != "incomplete"]
    compare(audited, "direct", "candidate", only_passes=True)
    if any(r["arm"] == "prior" for r in audited):
        compare(audited, "prior", "candidate", only_passes=True)


def compare(rows, left, right, only_passes=False):
    by_arm = {arm: {(r["task"], r["round"]): r for r in rows if r["arm"] == arm} for arm in (left, right)}
    keys = list(by_arm[left])
    require(set(keys) == set(by_arm[right]), "Comparison requires matched sessions")
    if only_passes:
        keys = [k for k in keys if by_arm[left][k]["status"] == by_arm[right][k]["status"] == "passed"]
    if not keys:
        print("No passing pairs")
        return
    print(left, "/", right, "verified pairs" if only_passes else "all pairs", len(keys))
    for metric in ("wall_ms", "total_tokens", "output_tokens", "uncached_input_tokens"):
        previous = [by_arm[left][k][metric] for k in keys]
        current = [by_arm[right][k][metric] for k in keys]
        wins = sum(a > b for a, b in zip(previous, current))
        print(f"  {metric}: {sum(previous):,} / {sum(current):,} = {sum(previous)/sum(current):.3f}x, wins {wins}")


def summarize(records):
    rows = [r for r in records if r["status"] != "incomplete"]
    print(len(rows), "completed sessions,", len(records)-len(rows), "incomplete")
    for arm in dict.fromkeys(r["arm"] for r in rows):
        group = [r for r in rows if r["arm"] == arm]
        print(arm, sum(r["status"] == "passed" for r in group), "of", len(group), "passed")
        for task in dict.fromkeys(r["task"] for r in group):
            cases = [r for r in group if r["task"] == task]
            print(" ", task, statistics.median(r["wall_ms"] for r in cases), "ms,",
                  statistics.median(r["total_tokens"] for r in cases), "tokens")
    compare(rows, "direct", "candidate")
    compare(rows, "direct", "candidate", only_passes=True)
    if any(r["arm"] == "prior" for r in rows):
        compare(rows, "prior", "candidate")
    if any(r["task"] == "clocks" for r in rows) and any(r["task"] != "clocks" for r in rows):
        print("Excluding the generated integration family")
        compare([r for r in rows if r["task"] != "clocks"], "direct", "candidate")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="Public evidence directory")
    parser.add_argument("--export-from", type=Path, help="Create a review copy from private raw events")
    parser.add_argument("--candidate", type=Path, help="Verify DLL and prompt hashes on the original platform")
    parser.add_argument("--prior", type=Path, help="Previous DLL to check alongside --candidate")
    parser.add_argument("--diff", help="Display one submitted patch")
    parser.add_argument("--audit-search", action="store_true",
                        help="Run the extra named-test-directory check on the search solutions")
    parser.add_argument("--recheck", action="store_true", help="Rebuild and run the hidden checks with the local SDK")
    parser.add_argument("--same-build", action="store_true", help="Also require identical binary hashes (same SDK)")
    args = parser.parse_args()
    if args.prior and not args.candidate:
        parser.error("Supply --candidate with --prior")
    if args.export_from:
        export(args.export_from, args.directory)
    rows, blobs = load_public(args.directory)
    if args.candidate:
        check_inputs(read(args.directory / "plan.json"), args.prior, args.candidate)
    if args.diff:
        show_diff(rows, blobs, args.diff)
        return
    if args.audit_search:
        audit_search(rows, blobs)
        return
    summarize(rows)
    if args.recheck or args.same_build:
        replay(rows, blobs, args.same_build)


if __name__ == "__main__":
    main()
