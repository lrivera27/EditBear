"""Count text in a completed local comparison using a supplied o200k_base vocabulary."""

import argparse
import base64
import functools
import hashlib
import json
import re
import statistics
from pathlib import Path

# Inputs use ASCII plus the bear and quote marks in the original skill.
# Reject other alphabets to avoid approximating Unicode token boundaries.
VOCAB_SHA256 = "446a9538cb6c348e3516120d7c08b09f57c36495e2acfffe59a5bf8b0cfb1a2d"
PIECES = re.compile(
    r"[^A-Za-z\r\n0-9]?[A-Z]*[a-z]+(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
    r"|[^A-Za-z\r\n0-9]?[A-Z]+[a-z]*(?i:'s|'t|'re|'ve|'m|'ll|'d)?"
    r"|[0-9]{1,3}| ?[^\sA-Za-z0-9]+[\r\n/]*|\s*[\r\n]+|\s+(?!\S)|\s+"
)


def token_counter(vocabulary):
    data = vocabulary.read_bytes()
    if hashlib.sha256(data).hexdigest() != VOCAB_SHA256:
        raise ValueError("Supply the unmodified local o200k_base.tiktoken vocabulary")
    ranks = {base64.b64decode(key): int(rank) for key, rank in (line.split() for line in data.splitlines())}

    @functools.cache
    def piece_count(piece):
        # Merge the lowest-ranked adjacent pair first, breaking ties from the left.
        parts = [bytes([byte]) for byte in piece.encode()]
        while len(parts) > 1:
            rank, index = min((ranks.get(a + b, len(ranks)), i)
                              for i, (a, b) in enumerate(zip(parts, parts[1:])))
            if rank == len(ranks):
                break
            parts[index:index + 2] = [parts[index] + parts[index + 1]]
        return len(parts)

    punctuation = str.maketrans("", "", "🐻“”")

    def count(text):
        if not text.translate(punctuation).isascii():
            raise ValueError("Unexpected non-ASCII text in this fixture")
        return sum(piece_count(part) for part in PIECES.findall(text))

    return count


def summarize(report, current_skill, fix_skill, count):
    rows = report["trials"]
    tasks = list(dict.fromkeys(row["task"] for row in rows))
    turns = sorted({row["turn"] for row in rows})
    skills = {"No skill": "", "Current": current_skill, "Fix": fix_skill}
    for row in rows:
        if "error" in row:
            raise ValueError("Resolve failed trials before comparing token counts")
        row["command_tokens"] = count(row["command"])
        row["output_tokens"] = count(row["output"])

    metrics = ("files_changed", "edit_ms", "build_ms", "through_build_ms", "command_tokens", "output_tokens")
    totals = {}
    for mode, skill in skills.items():
        samples = [row for row in rows if row["mode"] == mode]
        skill_tokens = count(skill)
        medians = {}
        for task in [*tasks, "all"]:
            subset = [row for row in samples if task == "all" or row["task"] == task]
            rounds = []
            for turn in turns:
                group = [row for row in subset if row["turn"] == turn]
                expected = tasks if task == "all" else [task]
                if sorted(row["task"] for row in group) != sorted(expected):
                    raise ValueError(f"Missing or duplicate trials in round {turn}")
                totals_for_turn = {key: sum(row[key] for row in group) for key in metrics}
                totals_for_turn["skill_tokens"] = skill_tokens
                totals_for_turn["total_tokens"] = (totals_for_turn["command_tokens"]
                                                  + totals_for_turn["output_tokens"] + skill_tokens)
                rounds.append(totals_for_turn)
            medians[task] = {key: round(statistics.median(row[key] for row in rounds), 2) for key in rounds[0]}
        if mode in report.get("examples", {}):
            example = report["examples"][mode]
            extra = count(example["command"]) + count(example["output"])
            medians["all"]["optional_help_tokens"] = extra
            medians["all"]["total_with_help"] = medians["all"]["total_tokens"] + extra
        totals[mode] = medians
        print(mode, medians["all"])
    report["medians"] = totals
    report["skills"] = skills
    report["vocabulary_sha256"] = VOCAB_SHA256


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("comparison", type=Path)
    parser.add_argument("vocabulary", type=Path)
    parser.add_argument("current_skill", type=Path)
    parser.add_argument("fix_skill", type=Path)
    parser.add_argument("--json", type=Path, required=True)
    args = parser.parse_args()
    report = json.loads(args.comparison.read_text(encoding="utf-8"))
    summarize(report, args.current_skill.read_text(encoding="utf-8"), args.fix_skill.read_text(encoding="utf-8"),
              token_counter(args.vocabulary))
    args.json.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")


if __name__ == "__main__":
    main()
