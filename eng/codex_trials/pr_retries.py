"""Replay two GuardClauses #344 edit attempts on fresh public trees without a model."""

import argparse
import re
import statistics
import subprocess
import time
from pathlib import Path

from pr_workspace import DATA, PullRequest, changed, check, configure, snapshot
from pr_sessions import read
from verify import digest, environment, workspace


# Digest from the original agent's first edit command replayed under PowerShell 5.1.
# This is an intermediate state, before the agent fixed forwarding and added tests.
INTERMEDIATE = "5d98375b374a41e4afcd161de52b969e80249a455a30eb5a768a027b036d7765"


def installed(name):
    for end in ("message = null", "parameterName = null", "string message", "string paramName"):
        yield end + ")", end + ",\n        Exception? exception = null)"
    yield "/// <returns>", ('/// <param name="exception">The exception to throw if the input fails validation.'
                            '</param>\n    /// <returns>')
    for kind in ("ArgumentNullException", "ArgumentOutOfRangeException", "InvalidEnumArgumentException",
                 "NotFoundException", "ArgumentException"):
        if "OutOfRange" not in name or kind != "ArgumentException":
            yield "throw new " + kind, "throw exception ?? new " + kind
    if "NotFound" in name:
        yield "using System.Diagnostics", "using System;\nusing System.Diagnostics"


def prepared(name):
    for end in ("string? message = null", "string? parameterName = null", "string message", "string paramName"):
        yield end + ")", end + ", Exception? exception = null)"
    yield "/// <returns>", ("/// <param name='exception'>The exception to throw if the input fails validation. "
                            "If null, the default exception is used.</param>\r\n    /// <returns>")
    if "OutOfRange" in name:
        for kind in ("ArgumentOutOfRangeException", "InvalidEnumArgumentException"):
            yield "throw new " + kind, "throw exception ?? new " + kind
    else:
        yield "throw new ", "throw exception ?? new "
    for end in ("parameterName, message", "parameterName!, message", "predicate, message",
                "rangeTo, message", "sqlMaxDateTicks), message"):
        yield end + ");", end + ", exception);"


def commands(pr, attempt, batch):
    # Expand the two observed loops ourselves. Do not execute shell code from a trace.
    groups = []
    for path in sorted(pr.before, key=str.casefold):
        if not re.fullmatch(r"src/GuardClauses/GuardAgainst[^/]*\.cs", path):
            continue
        text = pr.before[path].decode("utf-8-sig")
        args = [path]
        for old, new in attempt(path):
            count = text.count(old)
            if count:
                args.extend([f"--replace={count}", old, new])
        groups.append(args)
    check(len(groups) == 10, "Unexpected number of targets")
    if batch:
        joined = groups[0].copy()
        for group in groups[1:]:
            joined.extend(["--next", *group])
        groups = [joined]
    return [["--summary", "edit", *group, "--apply"] for group in groups]


def grouped():
    # The union of the observed replacements includes an import in NotFound only.
    prefix = "src/GuardClauses/GuardAgainst"
    preview = ["--summary", "edit", prefix + "*.cs"]
    for old, new in installed("NotFound"):
        if old == "throw new ArgumentException":
            # The numeric range precondition must retain its built-in argument error.
            preview.extend(["--next", *[prefix + name + "*.cs" for name in ("E", "I", "Negative", "Null", "S", "Z")]])
        if old == "using System.Diagnostics":
            preview.extend(["--next", prefix + "NotFoundExtensions.cs"])
        preview.extend(["--replace-total", old, new])
    return [*preview, "--preview"]


def grouped_apply(preview, output):
    suggested = re.findall(r"Use (--replace-total=\d+)\.", output)
    check(preview.count("--replace-total") == len(suggested), "Preview did not cover every change")
    counts = iter(suggested)
    return [next(counts) if arg == "--replace-total" else arg for arg in preview[:-1]] + ["--apply"]


def replay(pr, artifact, attempt, batch, expected):
    prefix = (["dotnet"] if artifact.suffix.lower() == ".dll" else []) + [str(artifact)]
    edits = [grouped()] if attempt is grouped else commands(pr, attempt, batch)
    verified = replacements = elapsed = 0
    with workspace() as root:
        source = root / "src"
        pr.prepare(source, pr.before)
        env = environment()
        while edits:
            request = edits.pop(0)
            start = time.perf_counter_ns()
            result = subprocess.run(prefix + request, cwd=source, env=env, capture_output=True, timeout=60)
            elapsed += time.perf_counter_ns() - start
            output = (result.stdout + result.stderr).decode("utf8", errors="replace")
            if request[-1] == "--preview":
                check(result.returncode == 0 and snapshot(source) == pr.before, "Preview failed or wrote files")
                apply = grouped_apply(request, output)
                check(len(apply) == 46 and len(commands(pr, installed, True)[0]) == 127, "Argument count changed")
                edits.append(apply)
                continue
            if expected:
                check(result.returncode != 0 and expected in output, output)
                check(snapshot(source) == pr.before, "Refused edit wrote files")
                return elapsed / 1e6
            summary = re.search(r"(\d+) replacements?\. Verified (\d+) files?", output)
            check(result.returncode == 0 and summary, output)
            replacements += int(summary[1])
            verified += int(summary[2])
        after = snapshot(source)
        check(verified == 10 and replacements == 140 and len(changed(pr.before, after)) == 10, "Write count mismatch")
        check(digest(after) == INTERMEDIATE, "Result differs from PowerShell replay")
    return elapsed / 1e6


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, required=True, help="Bare store for the primary study")
    parser.add_argument("--packages", type=Path, required=True)
    parser.add_argument("--first", type=Path, required=True, help="Managed or native 220fdc5")
    parser.add_argument("--final", type=Path, required=True, help="Matching build of the subsequent revision")
    parser.add_argument("--rounds", type=int, default=3)
    args = parser.parse_args()
    configure(args.packages)
    pr = PullRequest(args.repo, "guard344")
    check(read(DATA / "controls.json")[pr.name]["before"] == digest(pr.before), "Parent changed")
    first = args.first.resolve(strict=True)
    final = args.final.resolve(strict=True)
    check(args.rounds >= 1 and first.suffix == final.suffix, "Check rounds or builds")
    cases = [
        ("First, installed", first, installed, True, "conditional compilation"),
        ("Final, installed", final, installed, True, ""),
        ("First, prepared", first, prepared, True, "conditional compilation"),
        ("Final, prepared", final, prepared, True, "CS0246"),
        ("Final, installed, separate launches", final, installed, False, ""),
        ("Final, grouped preview plus apply", final, grouped, True, ""),
    ]
    samples = {name: [] for name, *_ in cases}
    for i in range(args.rounds):
        for name, artifact, attempt, batch, error in (cases if i % 2 == 0 else reversed(cases)):
            ms = replay(pr, artifact, attempt, batch, error)
            samples[name].append(round(ms, 1))
            print(i + 1, name, "refused" if error else "verified", round(ms, 1), "ms", flush=True)
    for name, times in samples.items():
        print(name, statistics.median(times), "ms median", times)


if __name__ == "__main__":
    main()
