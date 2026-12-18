"""Compare identical grouped commands and compact selectors on new offline .NET 10 fixtures."""

import argparse
import hashlib
import itertools
import json
import os
import re
import statistics
import subprocess
import tempfile
import time
from pathlib import Path

from refactor_tokens import VOCAB_SHA256, token_counter


CODES = """AUD BRL CAD CHF CNY CZK DKK EUR GBP HKD HUF IDR ILS INR JPY KRW
MXN MYR NOK NZD PHP PLN RON SEK SGD THB TRY TWD USD VND XAF ZAR""".split()
PAIRS = ["".join(pair) for pair in itertools.permutations(CODES, 2)]
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
</Project>
"""
MODES = ("baseline", "same", "pattern")


def client(pairs, vb, limit):
    """Two endpoints per pair. A file-wide literal replacement would also hit the history API."""
    methods = []
    for pair in pairs:
        for prefix, cap in (("Get", limit), ("History", 25)):
            if vb:
                methods.append(f"""
    Public Function {prefix}{pair}(rows As Integer) As String
        ' API v25
        Const pageSize As Integer = {cap}
        If rows < 1 OrElse rows > pageSize Then
            rows = pageSize
        End If

        Return "/v25/{pair}/" & rows.ToString()
    End Function
""")
            else:
                methods.append(f"""
    public string {prefix}{pair}(int rows)
    {{
        // API v25
        const int pageSize = {cap};
        if (rows < 1 || rows > pageSize)
        {{
            rows = pageSize;
        }}

        return "/v25/{pair}/" + rows;
    }}
""")
    if vb:
        return "Public Class Client\n" + "".join(methods) + "End Class\n"
    return "public class Client\n{\n" + "".join(methods) + "}\n"


def api(pairs, prefix):
    """A public SDK, two call sites per operation and an unrelated API with identical spellings."""
    contract = ["public interface IApi\n{\n"]
    implementation = ["public class Api : IApi\n{\n"]
    routing = ["public class Router\n{\n    public string Dispatch(IApi api, string pair, int count)\n"
               "    {\n        switch (pair)\n        {\n"]
    clients = ["public class Report\n{\n"]
    cache = ["public class Cache\n{\n"]
    for pair in pairs:
        method = f"{prefix}{pair}"
        contract.append(f"    string {method}(int count);\n")
        implementation.append(f'    public string {method}(int count) => "/rates/{pair}/" + count;\n')
        routing.append(f'            case "{pair}": return api.{method}(count);\n')
        clients.append(f"    public string Show{pair}(Api api) => api.{method}(25);\n")
        cache.append(f'    string Get{pair}(int count) => "Get{pair}";\n'
                     f'    string Cached{pair}() => Get{pair}(25);\n')
    routing.append('            default: throw new System.ArgumentException();\n        }\n    }\n')
    files = {"Api.csproj": PROJECT}
    for name, lines in (("IApi", contract), ("Api", implementation), ("Router", routing),
                        ("Report", clients), ("Cache", cache)):
        files[f"{name}.cs"] = "".join(lines) + "}\n"
    return {name: text.encode("utf-8") for name, text in files.items()}


def symbols_command(task, pairs, pattern):
    if task == "callers":
        if pattern:
            return ["callers", "Api.Get*", "--count"]
        command = ["callers"]
        for index, pair in enumerate(pairs):
            if index:
                command.append("--next")
            command.append(f"Api.Get{pair}")
        return command
    if pattern:
        return ["--summary", "rename", "Api.Get*", "Fetch*", "--expect", str(len(pairs))]
    command = ["--summary", "refactor"]
    for index, pair in enumerate(pairs):
        if index:
            command.append("--then")
        command.extend(("rename", f"Api.Get{pair}", f"Fetch{pair}"))
    return command


def inputs(task, pairs, limit):
    files = {}
    if task in ("cs", "project", "mixed"):
        files["Client.cs"] = client(pairs, False, limit)
        if task != "cs":
            files["Client.csproj"] = PROJECT
    if task in ("vb", "mixed"):
        files["Client.vb"] = client(pairs, True, limit)
        files["Client.vbproj"] = PROJECT
    return {name: text.encode("utf-8") for name, text in files.items()}


def edit_args(names, pairs, pattern):
    paths = [name for name in names if name.endswith((".cs", ".vb"))]
    command = ["--summary", "edit", *paths]
    if pattern:
        return [*command, f"--in={len(pairs)}", "Get*", "--replace", "25", "100"]
    for pair in pairs:
        command.extend(("--in", f"Get{pair}", "--replace", "25", "100"))
    return command


def checked_tree(root, expected):
    actual = {p.relative_to(root).as_posix(): p.read_bytes() for p in root.rglob("*") if p.is_file()}
    if actual != expected:
        different = [key for key in actual.keys() | expected.keys() if actual.get(key) != expected.get(key)]
        raise ValueError(f"Unexpected paths or contents: {different}")


def digest(files):
    result = hashlib.sha256()
    for name, data in sorted(files.items()):
        result.update(name.encode() + b"\0" + data + b"\0")
    return result.hexdigest()


def invoke(root, cli, command, count):
    managed = cli.suffix.lower() == ".dll"
    prefix = ["dotnet", str(cli)] if managed else [str(cli)]
    printable = "dotnet $cli" if managed else "& $cli"
    text = printable + " " + " ".join(f"'{part}'" if "*" in part or "(" in part else part for part in command)
    args = [*prefix, *command]
    if os.name == "nt" and len(subprocess.list2cmdline(args)) >= 32767:
        raise ValueError("Reduce --size so the original command fits in one process.")
    start = time.perf_counter_ns()
    process = subprocess.run(args, cwd=root, capture_output=True, timeout=1200)
    elapsed = (time.perf_counter_ns() - start) / 1_000_000
    if process.returncode or process.stderr:
        raise RuntimeError(process.stderr.decode(errors="replace") or f"Exit {process.returncode}")
    output = process.stdout.decode("utf-8").replace("\r\n", "\n")
    return {"ms": round(elapsed, 3), "command_tokens": count(text), "output_tokens": count(output),
            "output": output}


def build(root, names):
    projects = [name for name in names if name.endswith("proj")]
    # The loose C# case gets its .csproj only after both timed commands.
    if not projects:
        projects = ["Client.csproj"]
        (root / projects[0]).write_text(PROJECT, encoding="utf-8")
    start = time.perf_counter_ns()
    for project in projects:
        result = subprocess.run(["dotnet", "build", project, "-c", "Release", "--nologo", "-v:q",
                                 "--artifacts-path", root / "obj" / project], cwd=root, timeout=120,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if result.returncode:
            raise RuntimeError(result.stdout.decode(errors="replace"))
    return round((time.perf_counter_ns() - start) / 1_000_000, 3)


def trial(cli, command, before, after, count):
    with tempfile.TemporaryDirectory(prefix="editbear-batch-") as directory:
        root = Path(directory)
        for name, data in before.items():
            (root / name).write_bytes(data)
        preview = invoke(root, cli, [*command, "--preview"], count)
        checked_tree(root, before)
        apply = invoke(root, cli, [*command, "--apply"], count)
        checked_tree(root, after)
        writes = sum(before[name] != data for name, data in after.items())
        if "🐻" in preview["output"] or f"Verified {writes} file" not in apply["output"]:
            raise ValueError("Unexpected verification report")
        build_ms = build(root, after)
        return {"preview": preview, "apply": apply, "build_ms": build_ms,
                "cli_ms": round(preview["ms"] + apply["ms"], 3),
                "tokens": sum(row["command_tokens"] + row["output_tokens"] for row in (preview, apply))}


def lookup_trial(cli, command, pairs, before, count):
    with tempfile.TemporaryDirectory(prefix="editbear-lookup-") as directory:
        root = Path(directory)
        for name, data in before.items():
            (root / name).write_bytes(data)
        query = invoke(root, cli, command, count)
        checked_tree(root, before)
        output = query["output"]
        if "--count" in command:
            group = f" across {len(pairs)} members" if len(pairs) > 1 else ""
            if output != f"Api.Get* bound references{group}: {2 * len(pairs)}\n":
                raise ValueError("Incorrect number of bound calls")
        else:
            totals = re.findall(r"^Api\.Get([A-Z]{6}) bound references: (\d+)$", output, re.M)
            if totals != [(pair, "2") for pair in pairs]:
                raise ValueError("Missing, reordered or incorrect caller counts")
        build_ms = build(root, before)
        return {"query": query, "build_ms": build_ms, "cli_ms": query["ms"],
                "tokens": query["command_tokens"] + query["output_tokens"]}


def check_replay(samples):
    """The same arguments must retain the same reports, apart from the built-in timer."""
    before, same = sorted((row for row in samples if row["mode"] != "pattern"), key=lambda r: r["mode"])
    stages = ("query",) if "query" in before else ("preview", "apply")
    for step in stages:
        original = before[step]["output"]
        replay = same[step]["output"]
        if step == "apply":
            timer = r" in (?:<1|\d+) ms\.\n\Z"
            original = re.sub(timer, "", original)
            replay = re.sub(timer, "", replay)
        if original != replay:
            raise ValueError(f"Detailed {step} reports differ between builds")


def shell_control(cli, task, size, command, before, after, count, generate):
    """Check what an agent actually types if the previous CLI's selectors are generated locally."""
    invocation = "dotnet $cli" if cli.suffix.lower() == ".dll" else "& $cli"
    files = [name for name in before if name.endswith((".cs", ".vb"))]
    prefix = invocation + " --summary edit " + " ".join(files)
    setup = ""
    if generate:
        keyword = "Function" if task == "vb" else "string"
        setup = (
            f"$hits = (Select-String -Path {files[0]} -Pattern '{keyword} (Get[A-Z]+)\\(').Matches\n"
            f"if ($hits.Count -ne {size}) {{ throw 'Unexpected method count' }}\n"
            "$edits = foreach ($hit in $hits) {\n"
            "    '--in'\n"
            "    $hit.Groups[1].Value\n"
            "    '--replace'\n"
            "    '25'\n"
            "    '100'\n"
            "}\n"
        )
        call = prefix + " @edits"
    else:
        call = prefix + f" --in={size} 'Get*' --replace 25 100"
    script = setup + call + " --preview\nif ($LASTEXITCODE -eq 0) { " + call + " --apply }\n"
    shell = ["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-Command"]
    with tempfile.TemporaryDirectory(prefix="editbear-shell-") as directory:
        root = Path(directory)
        for name, data in before.items():
            (root / name).write_bytes(data)
        if generate:
            check = subprocess.run([*shell, setup + "$edits | ConvertTo-Json -Compress"], cwd=root,
                                   check=True, capture_output=True, timeout=60)
            if ["--summary", "edit", *files, *json.loads(check.stdout)] != command:
                raise ValueError("Generated arguments differ from the baseline command")
        code = "$ErrorActionPreference = 'Stop'\n$cli = $env:EDITBEAR_BENCH_CLI\n" + script + "exit $LASTEXITCODE"
        env = {**os.environ, "EDITBEAR_BENCH_CLI": str(cli)}
        start = time.perf_counter_ns()
        result = subprocess.run([*shell, code], cwd=root, env=env, capture_output=True, timeout=2400)
        elapsed = (time.perf_counter_ns() - start) / 1_000_000
        output = result.stdout.decode("utf-8").replace("\r\n", "\n")
        if result.returncode or result.stderr or f"Verified {len(files)} file" not in output:
            raise RuntimeError(result.stderr.decode(errors="replace") or output)
        checked_tree(root, after)
        build_ms = build(root, after)
        return {"script": script, "script_tokens": count(script), "output_tokens": count(output),
                "output": output, "shell_ms": round(elapsed, 3), "build_ms": build_ms}


def summarize(rows):
    medians = {}
    for mode in MODES:
        samples = [row for row in rows if row["mode"] == mode]
        values = {key: statistics.median(r[key] for r in samples) for key in ("cli_ms", "build_ms", "tokens")}
        steps = ("query",) if "query" in samples[0] else ("preview", "apply")
        for step in steps:
            for key in ("ms", "command_tokens", "output_tokens"):
                values[f"{step}_{key}"] = statistics.median(r[step][key] for r in samples)
        values["through_build_ms"] = round(statistics.median(r["cli_ms"] + r["build_ms"] for r in samples), 3)
        if "skill_tokens" in samples[0]:
            values["skill_tokens"] = samples[0]["skill_tokens"]
            values["with_skill_tokens"] = values["tokens"] + values["skill_tokens"]
        medians[mode] = values
    return medians


def ratios(medians):
    metrics = ["cli_ms", "through_build_ms", "tokens"]
    if "with_skill_tokens" in medians["baseline"]:
        metrics.append("with_skill_tokens")
    return {mode: {metric: round(medians["baseline"][metric] / medians[mode][metric], 3)
                   for metric in metrics} for mode in ("same", "pattern")}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("vocabulary", type=Path)
    parser.add_argument("--task", choices=("cs", "vb", "mixed", "project", "rename", "callers"), required=True)
    parser.add_argument("--size", type=int)
    parser.add_argument("--rounds", type=int, default=5)
    parser.add_argument("--skills", nargs=2, metavar=("BEFORE", "AFTER"), type=Path,
                        help="Also count one load of the corresponding SKILL.md template.")
    parser.add_argument("--powershell-control", action="store_true",
                        help="For method edits, also run one pair with PowerShell generating the baseline arguments.")
    parser.add_argument("--json", type=Path, required=True)
    args = parser.parse_args()
    symbols = args.task in ("rename", "callers")
    if symbols and args.powershell_control:
        parser.error("--powershell-control applies to cs, vb, mixed and project edits")
    if args.size is None:
        # Keep the full refactor --then command below the Windows command-line limit.
        args.size = 768 if symbols else len(PAIRS)
    if not 1 <= args.size <= len(PAIRS) or args.rounds < 1:
        parser.error(f"Use 1 to {len(PAIRS)} pairs and at least one round")
    old, new = args.baseline.resolve(strict=True), args.candidate.resolve(strict=True)
    if old.suffix != new.suffix:
        parser.error("Compare two DLLs or two executables")
    os.environ.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true")
    count = token_counter(args.vocabulary)
    skills = [count(path.read_text(encoding="utf-8")) for path in args.skills or []]
    pairs = PAIRS[:args.size]
    if symbols:
        before = api(pairs, "Get")
        after = api(pairs, "Fetch") if args.task == "rename" else before
        commands = {mode: symbols_command(args.task, pairs, mode == "pattern") for mode in MODES}
    else:
        before = inputs(args.task, pairs, 25)
        after = inputs(args.task, pairs, 100)
        commands = {mode: edit_args(before, pairs, mode == "pattern") for mode in MODES}
    report = {"task": args.task, "size": args.size, "managed": old.suffix.lower() == ".dll",
              "vocabulary_sha256": VOCAB_SHA256, "before_sha256": digest(before), "after_sha256": digest(after),
              "baseline_sha256": hashlib.sha256(old.read_bytes()).hexdigest(),
              "candidate_sha256": hashlib.sha256(new.read_bytes()).hexdigest(),
              "trials": []}
    for turn in range(args.rounds):
        order = MODES if turn % 2 == 0 else reversed(MODES)
        for mode in order:
            cli = old if mode == "baseline" else new
            if args.task == "callers":
                sample = lookup_trial(cli, commands[mode], pairs, before, count)
            else:
                sample = trial(cli, commands[mode], before, after, count)
            if skills:
                sample["skill_tokens"] = skills[0] if mode == "baseline" else skills[1]
            report["trials"].append({"round": turn + 1, "mode": mode, **sample})
            print(f"{turn + 1} {mode}: {sample['cli_ms']} ms, {sample['tokens']} tokens", flush=True)
        check_replay(report["trials"][-len(MODES):])
        report["medians"] = summarize(report["trials"])
        report["baseline_over_candidate"] = ratios(report["medians"])
        args.json.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report["medians"], indent=2))
    print("Baseline / candidate", json.dumps(report["baseline_over_candidate"], indent=2))
    if args.powershell_control:
        control = {}
        for mode, cli in (("baseline", old), ("pattern", new)):
            control[mode] = shell_control(cli, args.task, args.size, commands[mode], before, after,
                                          count, generate=mode == "baseline")
        report["powershell"] = control
        args.json.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(control, indent=2))


if __name__ == "__main__":
    main()
