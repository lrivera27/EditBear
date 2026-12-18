"""Replay read-only queries over the source export of EditBear's previous main commit."""

import argparse
import hashlib
import io
import json
from pathlib import Path
import statistics
import subprocess
import tempfile
import zipfile

from compare_batches import invoke
from refactor_tokens import VOCAB_SHA256, token_counter

SOURCE = "705dd12d1e3550a4f12c90b7f374331d45c44a63"
MODES = ("baseline", "same", "counts")

# These types have more than one Execute overload in that source export.
SIGNATURES = {
    "AddUsingUseCase": ["(string,string,List<string>,bool)", "(string,bool)"],
    "InspectSourceUseCase": ["(string,string?)", "(string,List<string?>,string?,bool)"],
    "PlanSourceChangesUseCase": ["(EditSourceRequest)", "(RefactorProject,List<EditSourceRequest>)"],
}


def commands(root):
    names = sorted({file.stem for file in root.rglob("*.cs")} - {"Program"})
    targets = [name + ".Execute" + signature for name in names if name.endswith("UseCase")
               for signature in SIGNATURES.get(name, [""])]
    for verb in ("find", "definitions", "references", "callers"):
        selectors = targets if verb == "callers" else names
        yield verb, [verb, *" --next ".join(selectors).split()]


def snapshot(root):
    return {file.relative_to(root).as_posix(): hashlib.sha256(file.read_bytes()).hexdigest()
            for file in root.rglob("*") if file.is_file()}


def compare(root, old, new, count, args, rounds):
    samples = []
    examples = {}
    for turn in range(rounds):
        order = MODES if turn % 2 == 0 else reversed(MODES)
        outputs = {}
        for mode in order:
            command = [*args, "--count"] if mode == "counts" else args
            row = invoke(root, old if mode == "baseline" else new, command, count)
            outputs[mode] = row.pop("output")
            digest = hashlib.sha256(outputs[mode].encode("utf-8")).hexdigest()
            samples.append({"round": turn + 1, "mode": mode, "report_sha256": digest, **row})
        if outputs["baseline"] != outputs["same"]:
            raise ValueError(f"Changed {args[0]} report")
        totals = "".join(line for line in outputs["baseline"].splitlines(keepends=True)
                         if " name candidates: " in line or " bound references: " in line)
        if len(totals.splitlines()) != len(args[1::2]) or totals != outputs["counts"]:
            raise ValueError(f"Changed {args[0]} totals")
        if turn == 0:
            examples = {"detailed": outputs["baseline"], "counts": outputs["counts"]}
        elif outputs["baseline"] != examples["detailed"]:
            raise ValueError(f"Unstable {args[0]} output between rounds")
    return {"arguments": args, "reports": examples, "samples": samples}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("vocabulary", type=Path)
    parser.add_argument("--rounds", type=int, default=5)
    parser.add_argument("--json", type=Path, required=True)
    args = parser.parse_args()
    old, new = args.baseline.resolve(strict=True), args.candidate.resolve(strict=True)
    if old.suffix != new.suffix or args.rounds < 1:
        parser.error("Compare like builds and supply at least one round")
    count = token_counter(args.vocabulary)
    repo = Path(__file__).resolve().parents[1]
    archive = subprocess.check_output(["git", "archive", "--format=zip", SOURCE], cwd=repo)
    report = {"source": SOURCE, "managed": old.suffix.lower() == ".dll",
              "baseline_sha256": hashlib.sha256(old.read_bytes()).hexdigest(),
              "candidate_sha256": hashlib.sha256(new.read_bytes()).hexdigest(),
              "vocabulary_sha256": VOCAB_SHA256, "commands": {}}
    with tempfile.TemporaryDirectory(prefix="editbear-self-") as directory:
        root = Path(directory)
        with zipfile.ZipFile(io.BytesIO(archive)) as files:
            files.extractall(root)
        before = snapshot(root)
        for verb, command in commands(root):
            result = compare(root, old, new, count, command, args.rounds)
            report["commands"][verb] = result
            for mode in MODES:
                group = [row for row in result["samples"] if row["mode"] == mode]
                ms = statistics.median(row["ms"] for row in group)
                tokens = statistics.median(row["command_tokens"] + row["output_tokens"] for row in group)
                print(verb, mode, ms, tokens, flush=True)
        if snapshot(root) != before:
            raise ValueError("A search changed the source export")
    args.json.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
