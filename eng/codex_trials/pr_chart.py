"""Build the repository's static per-PR chart from audited session records."""

import argparse
from html import escape
from math import ceil

from pr_report import audit, pairs
from pr_workspace import PRIMARY, Series


def task_name(task, study):
    if not task:
        return "All requests"
    item = study.tasks[task]
    return item["repo"].split("/")[1] + " #" + str(item["number"])


def series(rows, arm, study=PRIMARY):
    matched = pairs(rows, "direct", arm)
    result = []
    for task in [*study.names, None]:
        group = [(a, b) for a, b in matched if task is None or a["task"] == task]
        if not group:
            continue
        values = []
        for measure in ("wall_ms", "total_tokens"):
            before = sum(a[measure] for a, b in group)
            after = sum(b[measure] for a, b in group)
            values.append(100 * (after / before - 1))
        checks = [sum(pair[i]["result"] == "passed" for pair in group) for i in range(2)]
        result.append((task_name(task, study), values, checks))
    return result


def render(items, rounds=5):
    attempts = "one attempt" if rounds == 1 else f"{rounds} attempts"
    runs = "one run" if rounds == 1 else f"{rounds} runs"
    height = 196 + 52 * len(items)
    scale = max(10, 10 * ceil(max(abs(v) for _, values, _ in items for v in values) / 10))
    parts = [f'<svg xmlns="http://www.w3.org/2000/svg" width="1060" height="{height}" '
             f'viewBox="0 0 1060 {height}" role="img" aria-labelledby="title desc">',
             '<title id="title">Codex with EditBear installed versus direct editing</title>',
             f'<desc id="desc">Time and token changes summed over {attempts} per workflow and PR. '
             'Left of zero means less. The final column counts verified solutions before and after.</desc>',
             '<style>text{font-family:Segoe UI,DejaVu Sans,sans-serif;fill:#162d41;font-variant-numeric:tabular-nums}'
             '.sheet{fill:#fff}.axis{fill:#9caab5}.rule{fill:#dce4e8}.total{fill:#eff4f6}.muted{fill:#435969}'
             '.less{fill:#08715b}.more{fill:#b33826}'
             '@media(prefers-color-scheme:dark){text{fill:#e7edf2}.sheet{fill:#101d29}.axis{fill:#778898}'
             '.rule{fill:#304252}.total{fill:#1e3346}.muted{fill:#b0c1ce}.less{fill:#63d7b1}.more{fill:#ff9e84}}</style>']

    def box(x, y, w, h, color):
        parts.append(f'<rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}" class="{color}"/>')

    def label(x, y, text, size=17, weight=400, color="", anchor="start"):
        parts.append(f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{weight}" class="{color}" '
                     f'text-anchor="{anchor}">{escape(text)}</text>')

    box(0, 0, 1060, height, "sheet")
    label(26, 42, "Codex with EditBear installed versus direct editing", 28, 650)
    label(26, 75, f"Change in totals over {runs} per workflow and PR, including unsuccessful attempts.", 18, color="muted")
    label(26, 123, "Pull request", weight=600)
    label(964, 112, "Passed", weight=600, anchor="middle")
    label(964, 134, "Direct → EditBear", 15, color="muted", anchor="middle")
    box(12, height - 99, 1036, 52, "total")
    centers = (376, 679)
    for center, title in zip(centers, ("Wall time", "Total tokens")):
        label(center, 112, title, 18, 650, anchor="middle")
        for dx, text in [(-100, f"−{scale}%"), (0, "0"), (100, f"+{scale}%")]:
            label(center + dx, 134, text, 14, color="muted", anchor="middle")
        box(center, 149, 1, 52 * len(items), "axis")
    for index, (name, change, checks) in enumerate(items):
        y = 175 + 52 * index
        box(24, y - 26, 1012, 1, "rule")
        label(26, y + 6, name, 17, 650 if name == "All requests" else 450)
        for center, value in zip(centers, change):
            length = abs(value) * 100 / scale
            color = "less" if value < 0 else "more" if value > 0 else "muted"
            box(center - length if value < 0 else center + 1, y - 8, length, 16, color)
            text = f"{value:+.1f}%".replace("-", "−") if abs(value) >= 0.05 else "≈0%"
            label(center + 193, y + 6, text, 17, 600, color, anchor="end")
        label(964, y + 6, f"{checks[0]} → {checks[1]}", 17, 600, anchor="middle")
    label(26, height - 17, "Negative values mean less time or fewer tokens. Each percentage compares sums across runs.", 16, color="muted")
    return "\n".join([*parts, "</svg>", ""])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--series", choices=("primary", "validation", "confirmation", "guidance"), default="primary")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    study = Series(args.series)
    data, _ = audit(study.path, False, study)
    chart = render(series(data, "installed", study), study.rounds)
    output = study.path / "by-pr.svg"
    if args.check:
        if output.read_text(encoding="utf8") != chart:
            raise SystemExit("Chart differs from measured data")
    else:
        output.write_text(chart, encoding="utf8", newline="\n")
