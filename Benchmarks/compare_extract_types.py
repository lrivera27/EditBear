"""Replay equivalent source changes with matched Codex workflows."""

import argparse
from concurrent.futures import ThreadPoolExecutor
from difflib import unified_diff
import json
import os
from pathlib import Path
import re
import shutil
import statistics
import subprocess
import tempfile
import threading
import time

import implementations
import project_edits
import source_edits


# These tasks each have their own fixture and compare only against ordinary editing.
PAIRED_EDITS = ("counted", "next", "between", "members", "callers", "overloads", "signature", "project")
SOURCE_EDITS = ("edit", "patterns", *PAIRED_EDITS, "literal", "method")
HEADER = "using System;\n\nnamespace Inventory;\n\n"
PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
"""
TASK = """Make two mechanical C# edits in the current directory.
- In Small/Models.cs, move OrderLine and OrderTotal to sibling files named after each type.
- In Large/Models.cs, move StockIndex and WarehouseTotals to sibling files named after each type.
Keep other declarations in place. Preserve every declaration, attached comment and attribute,
and carry the original using and namespace into each new file. Whitespace between declarations
may change. Only edit the required C# files, and finish by running
dotnet build --no-restore --nologo. Keep your final response brief.
"""


def source_set(first, second, method_count):
    helpers = "".join(
        f"\n    private static int Adjust{index:03d}(int value, int reserve)\n"
        "    {\n"
        f"        var available = Math.Max(0, value - reserve - {index});\n"
        "        return available;\n"
        "    }\n"
        for index in range(method_count)
    )
    first_type = (
        f"/// <summary>Calculates available inventory using {second}.</summary>\n"
        f"[System.Diagnostics.DebuggerDisplay(\"{{Quantity}}\")]\n"
        f"public sealed class {first}\n{{\n"
        f"    public {first}(int quantity) => Quantity = quantity;\n"
        "    public int Quantity { get; }\n"
        f"    public {second} GetTotals() => new(Math.Max(0, Quantity));\n"
        + helpers
        + "}\n"
    )
    second_type = (
        "/// <summary>Summarizes the calculated inventory.</summary>\n"
        f"public sealed record {second}(int Available);\n"
    )
    kept = f"public static class {first}Rules\n{{\n    public static int Count({first} value) => value.Quantity;\n}}\n"
    before = HEADER + first_type + "\n" + kept + "\n" + second_type
    after = {"Models.cs": HEADER + kept, f"{first}.cs": HEADER + first_type, f"{second}.cs": HEADER + second_type}
    return before, after


def seed_fixture(directory):
    (directory / "Inventory.csproj").write_text(PROJECT, encoding="utf-8")
    expected = {}
    fixtures = {
        "Small": source_set("OrderLine", "OrderTotal", 0),
        "Large": source_set("StockIndex", "WarehouseTotals", 85),
    }
    for folder, (before, after) in fixtures.items():
        (directory / folder).mkdir()
        (directory / folder / "Models.cs").write_text(before, encoding="utf-8", newline="\n")
        expected.update({f"{folder}/{name}": text for name, text in after.items()})
    return expected


METHOD_TASK = """In Inventory/Stock.cs simplify Sellable to one return statement using Math.Clamp.
Keep the subtraction in its current order, use 0 and the existing upper limit as bounds,
and preserve the method signature, braces and surrounding source. Only edit that file.
Finish by running dotnet build --no-restore --nologo. Keep your final response brief.
"""


def seed_method(directory):
    (directory / "Inventory.csproj").write_text(PROJECT, encoding="utf-8")
    (directory / "Inventory").mkdir()
    path = "Inventory/Stock.cs"
    source, _ = source_set("Stock", "Totals", 64)
    old = """        var free = unitsOnHand - allocated;
        if (free < 0)
        {
            return 0;
        }

        if (free > displayLimit)
        {
            return displayLimit;
        }

        return free;"""
    method = "\n    public int Sellable(int unitsOnHand, int allocated, ushort displayLimit)\n    {\n" + old + "\n    }\n"
    position = source.index("    private static int Adjust032")
    source = source[:position] + method + source[position:]
    (directory / path).write_text(source, encoding="utf-8")
    return {path: source.replace(old, "        return Math.Clamp(unitsOnHand - allocated, 0, displayLimit);")}


def normalized(text):
    return "\n".join(line.rstrip() for line in text.strip().splitlines() if line.strip())


def check_files(directory, expected):
    paths = {
        path.relative_to(directory).as_posix(): path
        for folder in {Path(name).parts[0] for name in expected}
        for path in (directory / folder).rglob("*")
        if path.is_file()
    }
    if paths.keys() != expected.keys():
        raise RuntimeError(f"Unexpected fixture files: {sorted(paths)}")
    for relative_path, expected_text in expected.items():
        actual = paths[relative_path].read_text(encoding="utf-8-sig")
        if normalized(actual) != normalized(expected_text):
            diff = unified_diff(expected_text.splitlines(), actual.splitlines(), "expected", "actual", n=1, lineterm="")
            raise RuntimeError(f"Source differs: {relative_path}\n" + "\n".join(diff)[:1000])


def verify(directory, expected, check=check_files):
    check(directory, expected)
    subprocess.run(
        ["dotnet", "build", "--no-restore", "--nologo", "-t:Rebuild"],
        cwd=directory,
        check=True,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
    )


def replay(directory, args, workflow):
    if os.name == "nt" and args.sandbox == "workspace-write":
        # Windows sandbox workers own their new files. The benchmark user must
        # inherit access inside this disposable directory to verify and clean up.
        owner = subprocess.check_output(["whoami"], text=True).strip()
        subprocess.run(["icacls", str(directory), "/grant", f"{owner}:(OI)(CI)M"],
                       check=True, stdout=subprocess.PIPE)
    unhinted = bool(args.discover or args.project_rules)
    use_guidance = unhinted and workflow != "ordinary"
    if use_guidance:
        # Include the same project guidance that ships in the portable package.
        root = Path(__file__).resolve().parents[1]
        skill = Path(".agents/skills/editbear")
        shutil.copytree(root / skill, directory / skill)
        shutil.copyfile(root / "Properties/AGENTS.editbear.md", directory / "AGENTS.md")
    method_task = bool({"literal", "method"} & set(args.compare))
    callers = "callers" in args.compare
    mixed_edits = any(workflow in SOURCE_EDITS for workflow in args.compare)
    implementation_task = bool({"implement", "verified"} & set(args.compare))
    if implementation_task:
        expected = implementations.seed(directory, PROJECT)
        task = implementations.TASK
    elif method_task:
        expected = seed_method(directory)
        task = METHOD_TASK
    elif "project" in args.compare:
        expected = project_edits.seed(directory, PROJECT)
        task = project_edits.TASK
        # Give agents a baseline for git diff without creating a commit.
        subprocess.run(["git", "init", "--quiet"], cwd=directory, check=True)
        subprocess.run(["git", "add", "--", "Inventory", "Shipping", "Models", "Legacy", "Inventory.csproj"],
                       cwd=directory, check=True, stderr=subprocess.PIPE)
    elif "signature" in args.compare:
        expected = source_edits.seed_signature(directory, PROJECT)
        task = source_edits.SIGNATURE_TASK
    elif "overloads" in args.compare:
        expected = source_edits.seed_overloads(directory, PROJECT)
        task = source_edits.OVERLOADS_TASK
    elif callers:
        expected = source_edits.seed(directory, PROJECT, callers=True)
        task = source_edits.CALLERS_TASK
    elif mixed_edits:
        counted = "counted" in args.compare
        separate = "next" in args.compare
        between = "between" in args.compare
        members = "members" in args.compare
        expected = source_edits.seed(directory, PROJECT, counted, separate, between, members)
        task = source_edits.NEXT_TASK if separate else source_edits.TASK
        if members:
            task = source_edits.MEMBERS_TASK
        if between:
            task = source_edits.BETWEEN_TASK
        if counted:
            task += "Each expression occurs exactly twice per file. Change both occurrences of each.\n"
    else:
        expected = seed_fixture(directory)
        task = TASK
    restore = ["dotnet", "restore", "--nologo", "-p:NuGetAudit=false"]
    subprocess.run(restore, cwd=directory, check=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    cli = f'"{args.cli}"'
    if args.cli.suffix == ".dll":
        cli = "dotnet " + cli
    elif os.name == "nt" and workflow != "ordinary":
        # Exercise the portable executable from the same workspace as the edits.
        shutil.copyfile(args.cli, directory / "EditBear.exe")
        cli = r".\EditBear.exe"
    tool = "Use your ordinary shell or editing tools. You may script the split."
    if mixed_edits or implementation_task:
        tool = "Use your ordinary shell or editing tools. You may script the changes."
    if workflow in ("implement", "verified"):
        tool = (
            "Use one EditBear invocation. Read-only properties automatically get a constructor. Syntax:\n"
            f"{cli} implement IModel.cs Model.cs Other.vb --apply"
        )
    if workflow == "signature":
        tool = f"Use {cli} change-signature 'Type.Method(int)' --add 'bool name' --argument false --apply with the requested names."
    if workflow == "overloads":
        tool = (
            f"Use {cli} edit 'Dir/A?.cs' --in 'Read(int)' --replace 'old' 'new' "
            "--next 'Other/B?.vb' --in 'Read(Integer)' --replace 'old' 'new' --apply with the requested edits."
        )
    if workflow == "callers":
        tool = (
            f"Locate call candidates with {cli} callers Name using the unqualified name. "
            f"Then use {cli} edit File.cs Other.vb ... --replace 'old' 'new' --apply."
        )
    if workflow == "edit":
        tool = (
            "Use one EditBear invocation. Each exact match must occur once per file. Syntax:\n"
            f"{cli} edit File.cs File.vb ... --replace 'old' 'new' --replace 'old2' 'new2' --apply"
        )
    if workflow in ("patterns", "counted"):
        replace = "--replace=2" if workflow == "counted" else "--replace"
        count = "twice" if workflow == "counted" else "once"
        tool = (
            f"Use one EditBear invocation with ? filename patterns. Each exact match must occur {count} per file. Syntax:\n"
            f"{cli} edit 'Folder/Name?.cs' 'Other/Name?.vb' {replace} 'old' 'new' {replace} 'old2' 'new2' --apply"
        )
    if workflow == "next":
        tool = (
            "Use one EditBear invocation. Separate independent file groups with --next. Syntax:\n"
            f"{cli} edit 'Folder/Name?.cs' --replace 'old' 'new' --next 'Other/Name?.vb' --replace 'a' 'b' --apply"
        )
    if workflow == "between":
        tool = (
            "Use one EditBear invocation. Replace text between two unique literal anchors, keeping both. Syntax:\n"
            f"{cli} edit 'Folder/Name?.cs' 'Other/Name?.vb' --between 'start' 'end' 'text' --apply"
        )
    if workflow == "members":
        tool = (
            "Use one EditBear invocation. Use C# primitive aliases for both languages. Strings default to empty. Syntax:\n"
            f"{cli} edit 'Folder/A?.cs' 'Other/B?.vb' --properties 'int X' 'string Y' --in Method --replace 'old' 'new' --apply"
        )
    if workflow == "literal":
        tool = (
            f"Inspect with ordinary shell tools. Use {cli} edit File.cs --replace 'old' 'new' --apply "
            "or --between 'start' 'end' 'text' with unique literal anchors that are kept."
        )
    if workflow == "method":
        tool = (
            f"Read the target with {cli} inspect File.cs Name and use "
            f"{cli} edit File.cs --body Name 'statements without braces' --apply."
        )
    if workflow == "inline":
        tool = (
            "Use the prebuilt EditBear command to make the edits. Its syntax is\n"
            f"{cli} extract-types Source.cs FirstType NextType --apply"
        )
    if workflow == "grouped":
        tool = (
            "Use one EditBear invocation for both sources. Its syntax is\n"
            f"{cli} extract-types Source.cs FirstType NextType Other.cs MoreType --apply\n"
            "If the executable fails, report the error and stop."
        )
    if workflow == "interactive":
        tool = (
            f"Use {cli} batch --interactive for both edits. Send YAML on standard input "
            "with one step per source, followed by :apply on its own line. Example:\n"
            "steps:\n"
            "  - extract-types:\n"
            "      from: Source.cs\n"
            "      names: [FirstType, NextType]\n"
            ":apply\n"
            "If the executable fails, report the error and stop."
        )
    uses_yaml = workflow in ("yaml", "yaml-one-call")
    if uses_yaml:
        tool = (
            "Use EditBear's YAML batch workflow to make the edits. In addition to the C# edits, "
            "write edits.yaml in the project directory with one extract-types step per source. "
            "Use this shape and fill in both steps for the requested changes.\n"
            "steps:\n"
            "  - extract-types:\n"
            "      from: Path/Source.cs\n"
            "      names: [FirstType, NextType]\n"
            f"Then run {cli} batch edits.yaml --apply once."
        )
    if workflow == "yaml-one-call":
        tool += (
            "\nThe source paths and names above are exact. In one shell call, write the YAML file, "
            "apply the batch, and run the build after apply succeeds. Use the changed-path report "
            "and the build result as your verification. Inspect source or run additional commands "
            "if the apply or build reports a problem."
        )
    if workflow in SOURCE_EDITS or workflow in ("grouped", "verified"):
        tool += (
            "\nEditBear checks each written file against the planned bytes. Use the reported paths, "
            "verification and successful build as evidence. Inspect source on failure or ambiguity."
        )
    if mixed_edits or set(args.compare) & {"grouped", "verified"}:
        tool += "\nWhen possible, combine editing and the build in one shell call. Only build if editing succeeds."
    command = [
        "codex", "exec", "--json", "--ephemeral", "--ignore-user-config",
        "--skip-git-repo-check", "--color", "never", "-C", str(directory),
        "-s", args.sandbox, "-c", 'approval_policy="never"', "-",
    ]
    if args.model:
        command[2:2] = ["-m", args.model]
    if os.name == "nt" and args.sandbox == "workspace-write":
        command[2:2] = ["-c", 'windows.sandbox="elevated"']
    # The standalone CLI needs its own shell runtime, even when the benchmark starts inside Codex.
    environment = {
        name: value for name, value in os.environ.items()
        if not name.startswith("CODEX_") or name == "CODEX_HOME"
    }

    started = time.perf_counter()
    usage = {}
    final_message = ""
    completed_commands = []
    command_starts = {}
    command_seconds = 0.0
    with tempfile.TemporaryFile() as errors:
        with subprocess.Popen(
            command, cwd=directory, env=environment, stdin=subprocess.PIPE,
            stdout=subprocess.PIPE, stderr=errors, text=True, encoding="utf-8", errors="replace",
        ) as process:
            timeout = threading.Timer(180, process.kill)
            timeout.start()
            try:
                process.stdin.write(task if unhinted else task + "\n" + tool)
                process.stdin.close()
                for line in process.stdout:
                    event = json.loads(line)
                    event_type = event["type"]
                    if event_type == "turn.completed":
                        usage = event["usage"]
                    item = event.get("item", {})
                    if event_type == "item.completed" and item.get("type") == "agent_message":
                        final_message = item.get("text", "")
                    if item.get("type") != "command_execution":
                        continue
                    if event_type == "item.started":
                        command_starts[item["id"]] = time.perf_counter()
                    if event_type == "item.completed":
                        completed_commands.append(item)
                        duration_start = command_starts.pop(item["id"], time.perf_counter())
                        command_seconds += time.perf_counter() - duration_start
                exit_code = process.wait()
            finally:
                timeout.cancel()
        seconds = time.perf_counter() - started
        if exit_code or not usage:
            errors.seek(0)
            error_lines = errors.read().decode("utf-8", errors="replace").splitlines()
            raise RuntimeError(f"Codex did not report a completed turn (exit {exit_code}).\n" + "\n".join(error_lines[-10:]))

    def completed(command_text):
        return any(
            command_text in item.get("command", "") and item.get("exit_code") == 0
            for item in completed_commands
        )

    def failure(message):
        recent_commands = "\n".join(
            f"Exit {item.get('exit_code')}: {item.get('command')}\n{item.get('aggregated_output', '')[-800:]}"
            for item in completed_commands[-4:]
        )
        return RuntimeError(f"{message}\n{recent_commands}\n{final_message}")

    if not completed("dotnet build"):
        raise failure("The agent did not run a successful build.")
    if use_guidance and not any(
        item.get("exit_code") == 0 and "editbear.exe" in item["command"].lower() and "--apply" in item["command"]
        for item in completed_commands
    ):
        raise failure("The agent did not apply the change with the portable EditBear executable.")

    reported_paths = {
        line.strip().replace("\\", "/")
        for item in completed_commands
        if item.get("exit_code") == 0
        for line in item.get("aggregated_output", "").splitlines()
        if line.startswith("Changed ")
    }
    reported_both_sources = {"Changed Small/Models.cs", "Changed Large/Models.cs"} <= reported_paths
    if workflow == "project":
        operations = ("map", "rename", "change-calls", "inject", "propagate", "extract-interface", "edit")
        used = [name for name in operations if any(
            item.get("exit_code") == 0 and re.search(
                rf"""editbear\.exe['"]?\s+['"]?{name}\b""", item["command"], re.I)
            for item in completed_commands)]
    elif workflow != "ordinary" and (mixed_edits or implementation_task):
        outputs = implementations.OUTPUTS if implementation_task else expected
        if callers:
            outputs = source_edits.CALL_SITES
            if not any(completed(f" {command} Min") for command in ("callers", "references", "find")):
                raise failure("No successful lookup of Min.")
        required = {f"Changed {path}" for path in outputs}
        if implementation_task:
            required.add("Exact match for 2 files, 24 properties, 24 constructor assignments. Build and tests not run.")
        else:
            noun = "file" if len(outputs) == 1 else "files"
            required.add(f"Verified {len(outputs)} written {noun} against the plan.")
        applied = [item for item in completed_commands if item.get("exit_code") == 0
                   and required <= set(item.get("aggregated_output", "").replace("\\", "/").splitlines())]
        if not applied:
            raise failure("No single command reported all EditBear changes.")
        operation = "implement" if implementation_task else "edit"
        if workflow == "signature":
            operation = "change-signature"
        if not any(f" {operation} " in item["command"] and "--apply" in item["command"] for item in applied):
            raise failure("Could not verify the implementation command.")
        if not use_guidance and workflow in ("patterns", "counted") and not any(
            "Limit?.cs" in item["command"] and "Limit?.vb" in item["command"] for item in applied
        ):
            raise failure("Could not verify both filename patterns in the apply command.")
        if workflow == "counted" and not any(item["command"].count("--replace=2") == 2 for item in applied):
            raise failure("Could not verify both counted replacements.")
        if workflow == "next" and not any("--next" in item["command"] for item in applied):
            raise failure("Could not verify the grouped edit.")
        if workflow == "overloads" and not any(
            "upper(int)" in item["command"].lower() and "upper(integer)" in item["command"].lower() for item in applied
        ):
            raise failure("Could not verify overload targeting in both languages.")
        if workflow == "between" and not any("--between" in item["command"] for item in applied):
            raise failure("Could not verify the anchored edit.")
        if workflow == "members" and not any("--in " in item["command"] and "--properties" in item["command"] for item in applied):
            raise failure("Could not verify scoped edits and property generation.")
        if workflow == "method" and not (completed(" inspect ") and any("--body" in item["command"] for item in applied)):
            raise failure("Could not verify method inspection and editing.")
        if workflow == "literal" and not any("--replace" in item["command"] or "--between" in item["command"] for item in applied):
            raise failure("Could not verify the literal edit.")
    if workflow in ("inline", "grouped") and not (completed("extract-types") or reported_both_sources):
        raise failure("The agent did not run a successful extraction.")
    if workflow in ("grouped", "interactive"):
        required = {f"Changed {path}" for path in expected}
        required.add(f"Verified {len(expected)} written files against the plan.")
        if workflow == "interactive":
            required.add("Applied")
        if not any(
            required <= set(item.get("aggregated_output", "").replace("\\", "/").splitlines())
            for item in completed_commands if item.get("exit_code") == 0
        ):
            raise failure("The agent did not extract both sources together using the requested workflow.")
    if uses_yaml and (
        not (directory / "edits.yaml").is_file()
        or not (completed(" batch ") or reported_both_sources)
    ):
        raise failure("The agent did not write and apply the YAML batch.")

    if implementation_task:
        implementations.verify(directory, expected)
    elif "project" in args.compare:
        verify(directory, expected, project_edits.check)
    else:
        verify(directory, expected)
    cached_input_tokens = usage.get("cached_input_tokens", 0)
    return {
        "workflow": workflow,
        **({"commands_seen": used, "paths_reported": len(reported_paths)} if workflow == "project" else {}),
        "seconds": round(seconds, 3),
        "command_seconds": round(command_seconds, 3),
        "shell_commands": len(completed_commands),
        "shell_output_chars": sum(len(item.get("aggregated_output", "")) for item in completed_commands),
        "input_tokens": usage["input_tokens"],
        "cached_input_tokens": cached_input_tokens,
        "uncached_input_tokens": usage["input_tokens"] - cached_input_tokens,
        "output_tokens": usage["output_tokens"],
        "total_tokens": usage["input_tokens"] + usage["output_tokens"],
    }


def run_trial(args, workflow):
    with tempfile.TemporaryDirectory(prefix=f"editbear-{workflow}-") as folder:
        return replay(Path(folder), args, workflow)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", type=Path, required=True)
    parser.add_argument("--model", help="Codex model for every workflow")
    parser.add_argument("--sandbox", choices=["workspace-write", "danger-full-access"], default="workspace-write")
    parser.add_argument("--pairs", type=int, default=5)
    parser.add_argument("--parallel", action="store_true", help="Run up to three independent sessions concurrently for token comparisons")
    parser.add_argument("--project-rules", action="store_true",
                        help="Compare identical unhinted prompts. Only EditBear workspaces receive the portable guidance.")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--discover", choices=["edit", *PAIRED_EDITS, "method", "grouped", "implement"],
                      help="Run one task with project instructions and no tool hint in the prompt")
    mode.add_argument(
        "--compare", nargs="+", choices=["ordinary", "inline", "yaml", "yaml-one-call", "grouped", "interactive",
                                       *SOURCE_EDITS, "implement", "verified"],
        default=["ordinary", "inline"],
    )
    args = parser.parse_args()
    args.cli = args.cli.resolve(strict=True)
    if args.project_rules and (args.discover or len(args.compare) != 2 or "ordinary" not in args.compare):
        parser.error("--project-rules compares ordinary with one EditBear workflow")
    if ("project" in args.compare or args.discover == "project") and not args.project_rules:
        parser.error("Use --project-rules for the mixed project task")
    if (args.discover or args.project_rules) and (os.name != "nt" or args.cli.suffix.lower() != ".exe"):
        parser.error("Project guidance uses the Windows portable executable")
    if args.discover:
        args.compare = [args.discover]
        print(json.dumps({"model": args.model, "discovery": run_trial(args, args.discover)}))
        return
    if args.pairs < 1:
        parser.error("--pairs must be positive")
    if len(args.compare) < 2 or len(set(args.compare)) != len(args.compare):
        parser.error("--compare needs at least two distinct workflows")
    if set(args.compare) & {"implement", "verified"} and not set(args.compare) <= {"ordinary", "implement", "verified"}:
        parser.error("Use ordinary, implement or verified for the interface task")
    if set(args.compare) & {"edit", "patterns"} and not set(args.compare) <= {"ordinary", "edit", "patterns"}:
        parser.error("Use ordinary, edit or patterns for the mixed C# and VB.NET task")
    if set(args.compare) & {"literal", "method"} and not set(args.compare) <= {"ordinary", "literal", "method"}:
        parser.error("Use ordinary, literal or method for the C# method task")
    for task in PAIRED_EDITS:
        if task in args.compare and set(args.compare) != {"ordinary", task}:
            parser.error(f"Use ordinary and {task} for this edit task")

    runs = []
    with ThreadPoolExecutor(max_workers=3 if args.parallel else 1) as pool:
        for index in range(args.pairs):
            offset = index % len(args.compare)
            order = args.compare[offset:] + args.compare[:offset]
            trials = {workflow: pool.submit(run_trial, args, workflow) for workflow in order}
            failures = []
            for workflow, trial in trials.items():
                if trial.exception():
                    failures.append(f"{workflow}: {trial.exception()}")
                    continue
                run = trial.result()
                runs.append(run)
                print(json.dumps({"pair": index + 1, "model": args.model or "Codex CLI default", **run}), flush=True)
            if failures:
                raise RuntimeError("\n".join(failures))

    for workflow in args.compare:
        matching = [run for run in runs if run["workflow"] == workflow]
        summary = {"workflow": workflow, "runs": len(matching), "model": args.model or "Codex CLI default"}
        measurements = (
            "seconds", "command_seconds", "shell_commands", "shell_output_chars",
            "input_tokens", "cached_input_tokens", "uncached_input_tokens", "output_tokens", "total_tokens",
        )
        for metric in measurements:
            values = [run[metric] for run in matching]
            summary[metric] = {"median": statistics.median(values), "min": min(values), "max": max(values)}
        print(json.dumps({"summary": summary}), flush=True)


if __name__ == "__main__":
    main()
