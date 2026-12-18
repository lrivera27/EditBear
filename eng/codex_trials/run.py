"""Run fresh, workspace-write Codex sessions and save private raw evidence locally."""

import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

from tickets import TICKETS
from verify import (BUILD, OUTPUT, WINDOWS_SANDBOX, check, digest, encoded, environment, populate,
                    prepare, preflight, sha, snapshot, workspace)


COMMON = f"""Work only on the requested behavior. Preserve unrelated files, comments and existing behavior.
Use local shell, scripts or patches freely. No network, installs, Git, subagents or external services.
Work only in this project. The project has been restored. Finish by running {BUILD}.
Keep the final answer brief and report the build result. Do not leave scripts or scratch files in the project."""

DIRECT = "Use ordinary editing tools. No EditBear or other external refactoring tools."
ASSISTED = """Use the supplied EditBear CLI for supported work. Use ordinary edits for the rest.
The following is its installed skill.
"""
FLAGS = ["exec", "-c", 'approval_policy="never"', *WINDOWS_SANDBOX,
         "--ignore-user-config", "--skip-git-repo-check", "--ephemeral",
         "-c", 'model_reasoning_effort="low"', "-c", 'web_search="disabled"',
         "--disable", "apps", "--disable", "plugins", "--disable", "hooks",
         "--disable", "browser_use", "--disable", "multi_agent",
         "--sandbox", "workspace-write", "--json", "--color", "never"]
TOOL = "EditBear.dll"


def prompt(ticket, artifact):
    policy = DIRECT
    if artifact:
        skill = (artifact.parent / "SKILL.md").read_text(encoding="utf8")
        policy = ASSISTED + skill.replace("${CLAUDE_SKILL_DIR}", "../tool")
    shell = "Shell is Windows PowerShell 5.1. Give rg an explicit search path.\n" if os.name == "nt" else ""
    return f"{ticket.request.strip()}\n\n{shell}{COMMON}\n\n{policy.strip()}\n"


def session(root, text, model, record, *, extra_flags=()):
    args = ["codex", *FLAGS, *extra_flags, "--model", model, "-"]
    (record / "prompt.txt").write_text(text, encoding="utf8", newline="\n")
    timeline = []
    with (record / "stderr.log").open("wb") as err, (record / "events.jsonl").open("wb") as events:
        stamp = datetime.now(timezone.utc).isoformat(timespec="milliseconds")
        start = time.perf_counter_ns()
        with subprocess.Popen(args, cwd=root, env=environment(), stdin=subprocess.PIPE,
                              stdout=subprocess.PIPE, stderr=err) as proc:
            proc.stdin.write(text.encode("utf8"))
            proc.stdin.close()
            for line in proc.stdout:
                timeline.append(time.perf_counter_ns() - start)
                events.write(line)
                events.flush()
            exit_code = proc.wait()
            elapsed = time.perf_counter_ns() - start
    clock = {"started": stamp, "at_ns": timeline, "elapsed_ns": elapsed, "returncode": exit_code}
    (record / "timing.json").write_text(json.dumps(clock), encoding="utf8")
    return clock


def measures(record, clock):
    rows = (record / "events.jsonl").read_bytes()
    trace = []
    shell = patches = failed = calls = verified = 0
    saw_tool = False
    build_ms = None
    usage = thread = None
    for raw, ns in zip(rows.splitlines(), clock["at_ns"], strict=True):
        ev = json.loads(raw)
        kind = ev["type"]
        ms = round(ns / 1_000_000)
        if kind == "thread.started":
            thread = sha(ev["thread_id"].encode())
        if kind == "turn.completed":
            if usage is not None:
                raise ValueError("Expected exactly one completed turn")
            usage = ev["usage"]
        if kind != "item.completed":
            continue
        item = ev["item"]
        tool = item["type"]
        if tool == "tool_call":
            calls += 1
        if tool not in ("command_execution", "file_change"):
            continue
        bad = item["status"] != "completed"
        label = "patch"
        if tool == "command_execution":
            shell += 1
            bad |= item["exit_code"] != 0
            cmd = item["command"]
            output = item.get("aggregated_output") or ""
            writes = re.findall(r"\bVerified (\d+) (?:written )?files?\b", output)
            verified += sum(map(int, writes))
            uses = TOOL.lower() in cmd.lower() or "🐻 EditBear " in output or bool(writes)
            saw_tool |= uses
            label = "editbear" if uses else "shell"
            if not bad and re.search(r"\bdotnet(?:\.exe)?\s+build\b", cmd, re.I) and "Build succeeded." in output:
                build_ms = ms
                label += "+build"
        else:
            patches += 1
        failed += int(bad)
        trace.append(f"{ms} {label}" + (" failed" if bad else ""))

    result = {"started": clock["started"], "wall_ms": round(clock["elapsed_ns"] / 1_000_000),
              "build_ms": build_ms, "verified_writes": verified,
              "session_sha256": thread, "events_sha256": sha(rows), "shell": shell, "patches": patches,
              "failed_calls": failed, "tool_calls": calls, "editbear": saw_tool, "timeline": trace}
    if usage is None or thread is None or clock["returncode"] != 0:
        return dict(result, status="incomplete")
    inputs, cached = usage["input_tokens"], usage["cached_input_tokens"]
    output = usage["output_tokens"]
    if not 0 <= cached <= inputs or usage.get("cache_write_input_tokens", 0):
        raise ValueError("Review token accounting")
    return dict(result, input_tokens=inputs, cached_input_tokens=cached, uncached_input_tokens=inputs-cached,
                output_tokens=output, reasoning_tokens=usage.get("reasoning_output_tokens"),
                total_tokens=inputs+output, status="complete")


def trial(ticket, artifact, model, record):
    record.mkdir()
    original = encoded(ticket.before)
    text = prompt(ticket, artifact)
    with workspace() as root:
        source = root / "src"
        prepare(source, original)
        if artifact:
            shutil.copytree(artifact.parent, root / "tool")
        clock = session(source, text, model, record)
        row = measures(record, clock)
        row["prompt_sha256"] = sha(text.encode("utf8"))
        row["before_sha256"] = digest(original)
        row["cli_sha256"] = sha(artifact.read_bytes()) if artifact else None
        final = snapshot(source)
        populate(record / "after", final)
        row["after_sha256"] = digest(final)
        row["changed_files"] = sorted(p for p in final.keys() | original.keys() if final.get(p) != original.get(p))
        output = source / OUTPUT
        built = sha(output.read_bytes()) if output.is_file() else None

    status, details = check(ticket, final, built)
    row["check_status"] = status
    row["build_sha256"] = built
    (record / "verification.log").write_text(details, encoding="utf8")
    if row["status"] != "complete":
        return row
    if not built or not row["build_ms"]:
        status = "no-build"
    if not artifact and row["editbear"]:
        status = "contamination"
    return dict(row, status=status)


def schedule(tasks, arms, rounds):
    for turn in range(rounds):
        for index in range(len(tasks)):
            task = tasks[(index + turn) % len(tasks)]
            cycle = list(arms)
            if len(arms) == 3 and tasks.index(task) % 2:
                cycle.reverse()
            first = (tasks.index(task) + turn) % len(cycle)
            order = cycle[first:] + cycle[:first]
            for pos, arm in enumerate(order, start=1):
                yield turn+1, task, pos, arm


def manifest(tasks, arms, rounds, model):
    version = subprocess.check_output(["codex", "--version"], text=True).strip()
    schedule_rows = [list(row) for row in schedule(tasks, arms, rounds)]
    sources = {key: sha(path.read_bytes()) if path else None for key, path in arms.items()}
    tickets = {}
    for name in tasks:
        ticket = TICKETS[name]()
        tickets[name] = {"before": digest(encoded(ticket.before)),
                         "prompts": {key: sha(prompt(ticket, path).encode()) for key, path in arms.items()}}
    return {"cli": version, "model": model, "flags": FLAGS, "builds": sources,
            "plan": schedule_rows, "tasks": tickets}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tasks", choices=list(TICKETS), nargs="+", default=list(TICKETS))
    parser.add_argument("--check", action="store_true", help="Validate fixtures locally without running Codex")
    parser.add_argument("--out", type=Path, help="New private results directory outside any checkout")
    parser.add_argument("--model", default="gpt-6.3-astra")
    parser.add_argument("--prior", type=Path, help="Optional previous EditBear.dll")
    parser.add_argument("--candidate", type=Path, help="New EditBear.dll")
    parser.add_argument("--rounds", type=int, default=3)
    parser.add_argument("--resume", action="store_true",
                        help="Continue a stopped plan. Preserve every completed turn and any incomplete events.")
    options = parser.parse_args()
    if options.check:
        for name in options.tasks:
            preflight(TICKETS[name]())
            print("Passed", name, flush=True)
        return
    if len(options.tasks) != len(set(options.tasks)):
        parser.error("Do not duplicate tasks")
    if not options.out or not options.candidate or options.rounds < 1:
        parser.error("For live sessions supply --out, --candidate and a positive number of rounds")
    out = options.out.resolve()
    if out.is_relative_to(Path(__file__).resolve().parents[2]):
        parser.error("Keep raw events outside the repository")
    arms = {"direct": None, "candidate": options.candidate.resolve(strict=True)}
    if options.prior:
        arms["prior"] = options.prior.resolve(strict=True)
    for path in arms.values():
        if path and path.name != TOOL:
            parser.error("Choose an EditBear.dll from a managed Release build")
    metadata = manifest(options.tasks, arms, options.rounds, options.model)
    completed = set()
    plan = out / "plan.json"
    results = out / "results.jsonl"
    if options.resume:
        if json.loads(plan.read_text(encoding="utf8")) != metadata:
            parser.error("The CLI, build, prompts or schedule have changed")
        for line in results.read_text(encoding="utf8").splitlines():
            row = json.loads(line)
            if row["status"] != "incomplete":
                completed.add((row["round"], row["task"], row["arm"]))
    else:
        out.mkdir()
        plan.write_text(json.dumps(metadata, indent=2), encoding="utf8")
    for turn, name, order, arm in metadata["plan"]:
        if (turn, name, arm) in completed:
            continue
        key = f"{name}-{turn}-{arm}"
        attempt = 1
        while (out / key).exists():
            if not options.resume:
                raise ValueError("Existing record")
            attempt += 1
            key = f"{name}-{turn}-{arm}-{attempt}"
        print("Starting", key, flush=True)
        row = trial(TICKETS[name](), arms[arm], options.model, out / key)
        row.update(task=name, round=turn, position=order, arm=arm, record=key)
        with results.open("a", encoding="utf8") as log:
            print(json.dumps(row), file=log)
        print(key, row["status"], row["wall_ms"], row.get("total_tokens"), row["timeline"], flush=True)
        if row["status"] == "incomplete":
            raise SystemExit("Session infrastructure failed. Keep private events for diagnosis.")


if __name__ == "__main__":
    main()
