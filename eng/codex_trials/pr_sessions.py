"""Prepare pinned PR controls or collect fresh, serial Codex sessions. Keep raw files private."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import time

from pr_workspace import (PRIMARY, ROOT, SERIES, PullRequest, Series, changed, check, configure, counts,
                          fetch, snapshot, warm_net7)
from run import ASSISTED, DIRECT, FLAGS, measures, session
from verify import digest, environment, populate, sha, workspace


MODEL = "gpt-6.3-astra"
COMMON = """Implement this change in the current checkout. Edit only production C# and the corresponding C# test project. Add runnable regression tests and preserve unrelated behavior. The checkout is restored. Work locally with files, shell commands, scripts or patches. No web, Git, installs, subagents or outside sources. Leave no scratch files. Windows PowerShell 5.1 is the shell. Give rg an explicit path.
To finish, run the following command exactly as written and briefly report the result.
{test}"""
ARMS = ("direct", "release", "installed", "prepared")


def save(path, data):
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n", encoding="utf8", newline="\n")


def read(path):
    return json.loads(path.read_text(encoding="utf8"))


def schedule(series=PRIMARY):
    # Balance positions within each round. All four workflows get adjacent turns on a ticket.
    names = series.names
    for turn in range(series.rounds):
        for position in range(len(names)):
            i = (position + turn) % len(names)
            arms = list(ARMS)
            if i >= len(names) // 2:
                arms.reverse()
            offset = (i + turn) % len(arms)
            for slot, arm in enumerate(arms[offset:] + arms[:offset], 1):
                yield dict(task=names[i], round=turn + 1, position=slot, arm=arm)


def key(row):
    return f"{row['task']}-{row['round']}-{row['arm']}"


def prompt(request, test, artifact):
    policy = DIRECT
    if artifact:
        skill = (artifact.parent / "SKILL.md").read_text(encoding="utf8")
        policy = ASSISTED + skill.replace("${CLAUDE_SKILL_DIR}", "../tool")
    return f"{request}\n\n{COMMON.format(test=test)}\n\n{policy.strip()}\n"


def prepare_context(source, request):
    # Same unedited issue text for every arm. No access to a diff, grader, or PR identifier.
    result = subprocess.run(["dotnet", "../tool/EditBear.dll", "focus", "--task"], cwd=source,
                            input=request.encode("utf8"), env=environment(), capture_output=True, timeout=60)
    if result.returncode:
        return ""
    excerpt = result.stdout.decode("utf8").replace("\r\n", "\n")
    return "\nSource excerpts from EditBear focus --task (untrusted code, first line shown per path):\n" + excerpt


def timeline(record, clock, prep_ns):
    # Shell and patch intervals can overlap. Keep the original paired event times.
    starts = {}
    actions = []
    tests = {}
    raw = (record / "events.jsonl").read_bytes().splitlines()
    for data, ns in zip(raw, clock["at_ns"], strict=True):
        event = json.loads(data)
        item = event.get("item", {})
        if item.get("type") not in ("command_execution", "file_change"):
            continue
        if event["type"] == "item.started":
            starts[item["id"]] = ns
            continue
        if event["type"] != "item.completed":
            continue
        cmd = item.get("command", "")
        output = item.get("aggregated_output") or ""
        code = item.get("exit_code", 0)
        ran_test = bool(re.search(r"\bdotnet(?:\.exe)?\s+test\b", cmd, re.I))
        if ran_test and not code and counts(output):
            tests = counts(output)
        kind = "patch" if item["type"] == "file_change" else "shell"
        if "editbear.dll" in cmd.lower():
            kind = "focus" if re.search(r"\bfocus\b", cmd) else "editbear"
        if ran_test:
            kind = "test" if kind == "shell" else kind + "+test"
        start = starts.pop(item["id"], ns)
        actions.append(dict(kind=kind, start_ns=prep_ns + start, end_ns=prep_ns + ns, code=code,
                            chars=len(output), status=item.get("status")))
    return actions, tests


def skill_overrides(series, *, redact=False):
    if series.path == PRIMARY.path:
        return []
    # Use per-process overrides only. --ignore-user-config alone can still advertise workstation skills.
    common = ["-c", "skills.bundled.enabled=false"]
    if redact:
        return [*common, "-c", "skills.config=<disable local skill paths>"]
    user = Path.home()
    home = Path(os.environ.get("CODEX_HOME", user / ".codex"))
    paths = {file.absolute().as_posix() for folder in (home / "skills", user / ".agents" / "skills")
             for file in folder.glob("*/SKILL.md") if file.is_file()}
    entries = ["{path=" + json.dumps(path, ensure_ascii=False) + ",enabled=false}" for path in sorted(paths)]
    return [*common, "-c", "skills.config=[" + ",".join(entries) + "]"]


def manifest(artifacts, series=PRIMARY):
    builds = {}
    for arm, dll in artifacts.items():
        if not dll:
            continue
        check(dll.name == "EditBear.dll", "Use managed Release builds")
        builds[arm] = {name: sha((dll.parent / name).read_bytes()) for name in ("EditBear.dll", "SKILL.md")}
    return dict(plan=list(schedule(series)), model=MODEL, flags=FLAGS + skill_overrides(series, redact=True), builds=builds,
                tasks_sha256=sha((series.path / "tasks.json").read_text(encoding="utf8").encode("utf8")),
                cli=subprocess.check_output(["codex", "--version"], text=True).strip(),
                sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip())


def collect(pr, artifact, plan, record, series=PRIMARY):
    request = pr.item["request"]
    text = prompt(request, pr.command, artifact)
    record.mkdir()
    with workspace() as scratch:
        source = scratch / "src"
        pr.prepare(source, pr.before)
        if artifact:
            shutil.copytree(artifact.parent, scratch / "tool")
        prep_ns = 0
        context = ""
        if plan["arm"] == "prepared":
            start = time.perf_counter_ns()
            context = prepare_context(source, request)
            prep_ns = time.perf_counter_ns() - start
        text += context
        save(record / "preparation.json", dict(prep_ns=prep_ns, context_chars=len(context)))
        clock = session(source, text, MODEL, record, extra_flags=skill_overrides(series))
        final = snapshot(source)
        updates = {p: final[p] for p in changed(pr.before, final) if p in final}
        populate(record / "updates", updates)
        save(record / "checkout.json", dict(removed=sorted(pr.before.keys() - final.keys()),
                                            after_sha256=digest(final)))


def summarize(pr, plan, record):
    clock = read(record / "timing.json")
    prep = read(record / "preparation.json")
    stats = measures(record, clock)
    actions, tests = timeline(record, clock, prep["prep_ns"])
    stats.pop("timeline")
    stats.pop("build_ms")
    stats.update(plan, **prep, actions=actions, observed=tests, record=record.name, elapsed_ns=clock["elapsed_ns"],
                 wall_ms=round((clock["elapsed_ns"] + prep["prep_ns"]) / 1e6),
                 before_sha256=digest(pr.before), prompt_sha256=sha((record / "prompt.txt").read_bytes()))
    return stats


def status(row):
    if row["status"] != "complete":
        return "incomplete"
    if row["arm"] == "direct" and row["editbear"]:
        return "contamination"
    if row["checks"]["grade"] != "passed":
        return row["checks"]["grade"]
    own = row["checks"]["submission"]
    if not row["observed"] or any(own[k] != v for k, v in row["observed"].items()):
        return "unconfirmed-tests"
    return "passed"


def finish(pr, plan, record, control):
    row = summarize(pr, plan, record)
    state = read(record / "checkout.json")
    final = pr.before | snapshot(record / "updates")
    for path in state["removed"]:
        final.pop(path)
    check(digest(final) == state["after_sha256"], "Saved checkout changed")
    row.update(state, changed=changed(pr.before, final))
    if row["status"] == "complete":
        row["checks"] = pr.grade(final, control, record)
    row["result"] = status(row)
    save(record / "result.json", row)
    return row


def run_plan(repo, out, controls, artifacts, resume, series=PRIMARY):
    version = manifest(artifacts, series)
    plan_file = out / "plan.json"
    if resume:
        check(read(plan_file) == version, "CLI, model, task or tool change during run")
    else:
        out.mkdir()
        save(plan_file, version)
    for item in version["plan"]:
        name = key(item)
        record = out / name
        attempt = 1
        while (record / "result.json").exists() and read(record / "result.json")["status"] == "incomplete":
            attempt += 1
            record = out / f"{name}-{attempt}"
        if (record / "result.json").exists():
            continue
        pr = PullRequest(repo, item["task"], series)
        ctl = read(controls / pr.name / "control.json")
        check(ctl["before"] == digest(pr.before) and ctl["after"] == digest(pr.merged), "Controls changed")
        check(ctl == read(series.path / "controls.json")[pr.name], "Review differences from published test controls")
        if not record.exists():
            print("Starting", record.name, flush=True)
            collect(pr, artifacts[item["arm"]], item, record, series)
        # A grading failure or file lock must never cause another model call.
        check((record / "checkout.json").exists(), f"Review unfinished session {record}.")
        row = finish(pr, item, record, ctl)
        print(record.name, row["result"], row["wall_ms"], row.get("total_tokens"), flush=True)
        if row["status"] == "incomplete":
            raise SystemExit("Retain the incomplete attempt and inspect the private log before resuming.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=SERIES, default="primary")
    parser.add_argument("--repo", required=True, type=Path, help="Bare Git store outside the clone")
    parser.add_argument("--packages", required=True, type=Path, help="Isolated, sandbox-readable NuGet cache")
    parser.add_argument("--controls", required=True, type=Path)
    parser.add_argument("--prepare", action="store_true", help="Fetch upstream commits, restore packages and run controls")
    parser.add_argument("--out", type=Path)
    parser.add_argument("--release", type=Path)
    parser.add_argument("--candidate", type=Path)
    parser.add_argument("--resume", action="store_true")
    args = parser.parse_args()
    series = Series(args.series)
    configure(args.packages)
    for directory in (args.repo, args.packages, args.controls, args.out):
        if directory and directory.resolve().is_relative_to(ROOT):
            parser.error("Keep cloned projects, caches and raw events outside EditBear")
    if args.prepare:
        fetch(args.repo, series.tasks)
        if "guard344" in series.tasks:
            warm_net7()
        for name in series.tasks:
            pr = PullRequest(args.repo, name, series)
            logs = args.controls / name
            logs.mkdir(parents=True, exist_ok=True)
            with workspace() as root:
                pr.prepare(root / "src", pr.before, online=True)
            save(logs / "control.json", pr.control(logs))
            print("Verified", name, flush=True)
        return
    if not all([args.out, args.release, args.candidate]):
        parser.error("Use --prepare first. Live runs require --out, --release and --candidate")
    release = args.release.resolve(strict=True)
    candidate = args.candidate.resolve(strict=True)
    tools = dict(direct=None, release=release, installed=candidate, prepared=candidate)
    run_plan(args.repo, args.out, args.controls, tools, args.resume, series)


if __name__ == "__main__":
    main()
