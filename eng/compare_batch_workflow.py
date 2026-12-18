"""Compare complete PowerShell scripts through a checked C# edit and a fresh Release build."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import statistics
import subprocess
import tempfile
import time

from compare_batches import PAIRS, checked_tree, digest, inputs
from refactor_tokens import VOCAB_SHA256, token_counter


# Each script runs once in each position, with each other script as its predecessor once.
ORDERS = (
    ("baseline", "same", "direct", "pattern"),
    ("same", "pattern", "baseline", "direct"),
    ("pattern", "direct", "same", "baseline"),
    ("direct", "baseline", "pattern", "same"),
)
START = """$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
"""
HELP = """Get-Content -Raw -LiteralPath $skill
dotnet $cli --help edit in
"""
DISCOVER = """$hits = @(Select-String -Path *.cs -Pattern '^public class Client$' -CaseSensitive -List)
if ($hits.Count -ne 1) { throw 'Choose one client file' }
$file = $hits[0].Filename
"""
GROUP = r"""$methods = (Select-String -Path $file -Pattern 'string (Get[A-Z]+)\(' -CaseSensitive).Matches
if ($methods.Count -ne N_METHODS) { throw 'Unexpected method count' }
$edits = foreach ($method in $methods) {
    '--in'
    $method.Groups[1].Value
    '--replace'
    '25'
    '100'
}
"""
DIRECT = r"""$text = Get-Content -Raw -LiteralPath $file
$rule = [regex]'(?m)(^    public string Get[A-Z]+\(int rows\)\n    \{\n        // API v25\n        const int pageSize = )25;'
if ($rule.Matches($text).Count -ne N_METHODS) { throw 'Unexpected method count' }
$changed = $rule.Replace($text, '${1}100;')
Set-Content -LiteralPath $file -Value $changed -NoNewline -Encoding utf8NoBOM
if ((Get-Content -Raw -LiteralPath $file) -cne $changed) { throw 'Write failed' }
"""
BUILD = """dotnet build Client.csproj -c Release --artifacts-path ../build --nologo -v:q
"""


def script(mode, size):
    if mode == "direct":
        return START + DISCOVER + DIRECT.replace("N_METHODS", str(size)) + BUILD
    compact = mode == "pattern"
    setup = "" if compact else GROUP.replace("N_METHODS", str(size))
    options = f"--in={size} 'Get*' --replace 25 100" if compact else "@edits"
    edit = "dotnet $cli --summary edit $file " + options
    return START + HELP + DISCOVER + setup + edit + " --preview\n" + edit + " --apply\n" + BUILD


def fixture(size, limit):
    files = inputs("project", PAIRS[:size], limit)
    files["Cache.cs"] = b"public class Cache { public int GetSize() => 25; }\n"
    return files


def measure(mode, code, cli, skill, before, after, count):
    env = {**os.environ, "EDITBEAR_CLI": str(cli), "EDITBEAR_SKILL": str(skill),
           "DOTNET_CLI_UI_LANGUAGE": "en-US", "DOTNET_NOLOGO": "1",
           "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "true"}
    aliases = "" if mode == "direct" else "$cli = $env:EDITBEAR_CLI\n$skill = $env:EDITBEAR_SKILL\n"
    args = ["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", aliases + code]
    with tempfile.TemporaryDirectory(prefix="editbear-workflow-") as folder:
        root = Path(folder) / "src"
        root.mkdir()
        for name, data in before.items():
            (root / name).write_bytes(data)
        start = time.perf_counter_ns()
        result = subprocess.run(args, cwd=root, env=env, capture_output=True, timeout=2400)
        elapsed = (time.perf_counter_ns() - start) / 1_000_000
        output = result.stdout.decode("utf-8").replace("\r\n", "\n")
        if result.returncode or result.stderr:
            raise RuntimeError(result.stderr.decode(errors="replace") or output)
        if mode != "direct" and ("Would change Client.cs" not in output or "Verified 1 file" not in output):
            raise ValueError("Missing preview or write verification")
        if not (root.parent / "build/bin/Client/release/Client.dll").is_file():
            raise ValueError("Missing build output")
        checked_tree(root, after)
        return {"mode": mode, "ms": round(elapsed, 3), "script_tokens": count(code),
                "output_tokens": count(output), "output": output}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("vocabulary", type=Path)
    parser.add_argument("--skills", nargs=2, type=Path, required=True)
    parser.add_argument("--size", type=int, default=len(PAIRS))
    parser.add_argument("--json", type=Path, required=True)
    args = parser.parse_args()
    if not 1 <= args.size <= len(PAIRS):
        parser.error(f"Supply a size between 1 and {len(PAIRS)}")
    builds = [path.resolve(strict=True) for path in (args.baseline, args.candidate)]
    skills = [path.resolve(strict=True) for path in args.skills]
    if any(path.suffix.lower() != ".dll" for path in builds):
        parser.error("Use two managed builds")
    count = token_counter(args.vocabulary)
    before, after = fixture(args.size, 25), fixture(args.size, 100)
    scripts = {mode: script(mode, args.size) for mode in ORDERS[0]}
    report = {"size": args.size, "vocabulary_sha256": VOCAB_SHA256, "before_sha256": digest(before),
              "after_sha256": digest(after), "scripts": scripts, "samples": [],
              "builds_sha256": [hashlib.sha256(path.read_bytes()).hexdigest() for path in builds]}
    for turn, order in enumerate(ORDERS, 1):
        for mode in order:
            index = 0 if mode == "baseline" else 1
            row = measure(mode, scripts[mode], builds[index], skills[index], before, after, count)
            report["samples"].append({"round": turn, **row})
            print(turn, mode, row["ms"], row["script_tokens"] + row["output_tokens"], flush=True)
        args.json.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    for mode in scripts:
        rows = [row for row in report["samples"] if row["mode"] == mode]
        ms = statistics.median(row["ms"] for row in rows)
        tokens = statistics.median(row["script_tokens"] + row["output_tokens"] for row in rows)
        print("Median", mode, ms, tokens)


if __name__ == "__main__":
    main()
