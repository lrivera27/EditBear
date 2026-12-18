"""Generate the Markdown tables with all denominators, comparisons and per-PR ranges."""

import argparse
import statistics
from collections import Counter

from pr_report import audit, comparison, metrics, pairs
from pr_sessions import ARMS
from pr_workspace import SERIES, Series


def render_table(headings, rows, left=1):
    alignment = ["---"] * left + ["---:"] * (len(headings) - left)
    return "\n".join("| " + " | ".join(map(str, row)) + " |" for row in [headings, alignment, *rows])


def stats(rows, arm):
    items = [metrics(row) for row in rows if row["arm"] == arm]
    result = Counter()
    for item in items:
        result.update({key: value for key, value in item.items() if type(value) is int})
        result["attempts"] += 1
        result["passes"] += item["result"] == "passed"
        result["used_tool"] += item["editbear"] or item["context_chars"] > 0
        result["host_sessions"] += item["host_skill_commands"] > 0
        result["behavior"] += int(bool(item["regression_failure"]) and item["result"] == "passed")
    return result


def seconds(ms):
    return f"{ms / 1000:,.3f}"


def total_table(totals):
    entries = []
    for arm, data in totals.items():
        entries.append([arm.title(), f"{data['passes']}/{data['attempts']}", seconds(data["wall_ms"]),
                        f"{data['total_tokens']:,}", f"{data['cached_input_tokens']:,}",
                        f"{data['uncached_input_tokens']:,}", f"{data['output_tokens']:,}"])
    return render_table(["Workflow", "Passed", "Seconds", "Total tokens", "Cached input", "Uncached input", "Output"], entries)


def component_table(totals):
    entries = []
    for arm, d in totals.items():
        entries.append([arm.title(), seconds(d["first_action_ms"]), seconds(d["outside_actions_ms"]),
                        seconds(d["test_shell_ms"]), seconds(d["preparation_ms"]), d["shell"] + d["patches"],
                        d["failed_calls"], f"{d['returned_chars']:,}", d["used_tool"], d["verified_writes"]])
    return render_table(["Workflow", "To first action", "Outside actions", "Test commands", "Prep",
                         "Actions", "Failed", "Output chars", "Used tool", "Verified files"], entries)


def ratio_cells(matched, measure):
    if not matched:
        return ["—", "—"]
    data = comparison(matched, measure)
    ratio = "{factor:.3f}×".format(**data)
    if len({row["task"] for row, _ in matched}) > 1:
        ratio += " [{lower:.3f}, {upper:.3f}]".format(**data)
    return [ratio, data["wins"]]


def comparisons(rows):
    results = []
    for a, b in (("direct", "installed"), ("direct", "prepared"), ("release", "installed"), ("installed", "prepared")):
        for passing in (False, True):
            matched = pairs(rows, a, b, passing)
            label = f"{a.title()} / {b.title()}"
            group = "Both passed" if passing else "All"
            results.append([label, group, len(matched), *ratio_cells(matched, "wall_ms"),
                            *ratio_cells(matched, "total_tokens")])
    return render_table(["Ratio", "Include", "Pairs", "Time", "Time wins", "Tokens", "Token wins"], results, left=2)


def span(items, factor=1):
    values = [v / factor for v in items]
    mid = statistics.median(values)
    if factor == 1:
        return f"{mid:,.0f} [{min(values):,.0f}, {max(values):,.0f}]"
    return f"{mid:.3f} [{min(values):.3f}, {max(values):.3f}]"


def per_request(series, rows):
    entries = []
    for key in series.names:
        case = series.tasks[key]
        repo = case["repo"]
        number = case["number"]
        label = f"[{repo.split('/')[-1]} #{number}](https://github.com/{repo}/pull/{number})"
        for arm in ARMS:
            group = [row for row in rows if row["arm"] == arm and row["task"] == key]
            successes = sum(r["result"] == "passed" for r in group)
            entries.append([label, arm.title(), f"{successes}/{len(group)}",
                            span([r["wall_ms"] for r in group], 1000),
                            span([r["total_tokens"] for r in group])])
            label = ""
    return render_table(["Pull request", "Workflow", "Passed", "Median seconds [range]", "Median tokens [range]"],
                        entries, left=2)


def differences(rows):
    headers = ["Submission", "Grade", "Timed tests", "Agent tests", "Upstream", "Errors"]
    entries = []
    for r in rows:
        if r["result"] == "passed":
            continue
        a = r["checks"].get("submission", {})
        b = r["checks"].get("upstream", {})
        errors = sorted(set(a.get("errors", []) + b.get("errors", [])))
        entries.append([r["record"], r["result"], test_count(r["observed"]), test_count(a),
                        test_count(b), ", ".join(errors) or "—"])
    return render_table(headers, entries, left=2) if entries else "Every completed session passed."


def test_count(item):
    if not item.get("total"):
        return "—"
    return f"{item['passed']}/{item['total'] - item['skipped']}"


def markdown(series, rows):
    totals = {arm: stats(rows, arm) for arm in ARMS}
    all_passed = sum(d["passes"] for d in totals.values())
    behavior = sum(d["behavior"] for d in totals.values())
    direct = totals["direct"]
    installed = totals["installed"]
    matched = pairs(rows, "direct", "installed", True)
    hundred = sum(b["wall_ms"] * 100 <= a["wall_ms"] and b["total_tokens"] * 100 <= a["total_tokens"]
                  for a, b in matched)
    parts = [
        "# Session measurements",
        "All scheduled attempts enter the totals, including unsuccessful submissions. "
        "Tokens include cached input once. Reasoning tokens are part of output.",
        total_table(totals),
        f"Of {all_passed} accepted submissions, {behavior} added tests that ran and failed on the original code. "
        f"The other {all_passed - behavior} produced compilation errors on that code.",
        "## Matched comparisons",
        "A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. "
        "Intervals show the middle 95% of 10,000 resamples of entire pull requests. "
        "All rounds of each selected PR stay together. No interval is shown for a single PR.",
        comparisons(rows),
        "## Where time went",
        "Values in the first four columns after the workflow are seconds summed over sessions. "
        "The first action is the first recorded shell or patch event. That interval overlaps with time outside actions "
        "and includes preparation when present. Outside actions excludes preparation and the union of shell and patch "
        "intervals. It includes startup, model activity, network waits, and final reporting. "
        "Test commands include whole shell intervals mentioning dotnet test, including conditional commands. "
        "These columns are diagnostics and must not be added together.",
        component_table(totals),
        "Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. "
        "A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an "
        "EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.",
        f"For the direct totals, the 100× targets were at most {direct['wall_ms'] / 100000:,.3f} seconds "
        f"and {direct['total_tokens'] // 100:,} tokens. The installed workflow spent "
        f"{seconds(installed['first_action_ms'])} seconds before first actions and generated "
        f"{installed['output_tokens']:,} output tokens. Of {len(matched)} pairs that passed in both workflows, "
        f"{hundred} met both targets on the individual pair.",
        "## Repeated lookups and refusals",
        "These counts come from command text and output, independent of the final shell exit code. "
        "The host skill columns count references to workstation skill files in recorded commands. "
        "Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count "
        "commands reporting a conditional compilation diagnostic. Raw command text stays private.",
        render_table(["Workflow", "Host skill sessions", "Host skill commands", "Ambiguities", "Conditional refusals"],
                     [[arm.title(), d["host_sessions"], d["host_skill_commands"], d["ambiguities"],
                       d["conditional_refusals"]] for arm, d in totals.items()]),
        "## Per-request variation", per_request(series, rows),
        "## Submissions that missed at least one check",
        "Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code "
        "was recorded. The two independent runs use the submitted tests and the upstream tests respectively.",
        differences(rows)
    ]
    if "guard344" in series.names and len(series.names) > 1:
        remaining = [r for r in rows if r["task"] != "guard344"]
        parts.extend(["## Sensitivity to GuardClauses #344",
                      "This secondary analysis drops the whole ambiguous request from every arm. "
                      "All other attempts remain, including failures. The original totals above stay unchanged.",
                      total_table({arm: stats(remaining, arm) for arm in ARMS}), comparisons(remaining)])
    exposed = {(r["task"], r["round"]) for r in rows if r["notes"]["host_skill"]}
    if exposed:
        unexposed = [r for r in rows if (r["task"], r["round"]) not in exposed]
        parts.extend(["## Workstation skill sensitivity",
                      f"In {len(exposed)} matched blocks at least one recorded command named a workstation skill. "
                      "This exploratory comparison removes each entire affected block across all workflows. "
                      "The same skills were available to every arm. This subset cannot establish their causal effect.",
                      comparisons(unexposed)])
    network = {(r["task"], r["round"]) for r in rows if r["reconnect_ns"]}
    if network:
        clean = [r for r in rows if (r["task"], r["round"]) not in network]
        affected = ", ".join(r["record"] for r in rows if r["reconnect_ns"])
        parts.extend(["## Connection sensitivity",
                      "The CLI reported reconnection attempts in " + affected + ". The main totals include these waits. "
                      "The exploratory comparison below removes each affected block across all workflows. "
                      "A reconnection notice does not identify the duration of a service interruption."])
        if clean:
            parts.append(comparisons(clean))
    return "\n\n".join(parts) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=SERIES, default="primary")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    series = Series(args.series)
    rows, _ = audit(series.path, False, series)
    output = series.path / "measurements.md"
    report = markdown(series, rows)
    if args.check:
        if output.read_text(encoding="utf8") != report:
            raise SystemExit("Measurements have changed")
        return
    output.write_text(report, encoding="utf8", newline="\n")


if __name__ == "__main__":
    main()
