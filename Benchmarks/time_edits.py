"""Time actual edit processes on identical, disposable C# files. No model required."""

import argparse
from itertools import chain
from pathlib import Path
from statistics import median
import subprocess
import sys
from tempfile import TemporaryDirectory
from time import perf_counter

from compare_extract_types import PROJECT, check_files, source_set, verify


# A direct edit can exploit the fixture layout without parsing C#.
SCRIPT = """from pathlib import Path
for path in Path('.').glob('*/Models*.cs'):
    header, body = path.read_text().split('///', 1)
    first, kept, last = ('///' + body).rsplit('\\n\\n', 2)
    for text, keyword in [(first, 'class '), (last, 'record ')]:
        name = text.split(keyword)[1].split('(')[0].split()[0]
        path.with_name(name + '.cs').write_text(header + text)
    path.write_text(header + kept)
"""


def fixtures(pairs):
    for index in range(pairs):
        suffix = str(index) if index else ""
        yield "Small" + suffix, "OrderLine" + suffix, "OrderTotal" + suffix, 0
        yield "Large" + suffix, "StockIndex" + suffix, "WarehouseTotals" + suffix, 85


def prepare(pairs, cli, same_folder):
    sources = {}
    expected = {}
    groups = []
    patch = ["*** Begin Patch"]
    for folder, first, second, count in fixtures(pairs):
        file_name = "Models.cs"
        if same_folder:
            file_name = f"Models{folder}.cs"
            folder = "Shared"
        source = f"{folder}/{file_name}"
        before, after = source_set(first, second, count)
        after[file_name] = after.pop("Models.cs")
        sources[source] = before
        expected.update({f"{folder}/{name}": text for name, text in after.items()})
        groups.append([source, first, second])

        # Move the original to avoid emitting the large class twice in a patch.
        patch.extend([f"*** Update File: {source}", f"*** Move to: {folder}/{first}.cs", "@@"])
        tail = before.removeprefix(after[first + ".cs"])
        patch.extend("-" + line for line in tail.splitlines())
        patch.append("*** End of File")
        for name in (file_name, second + ".cs"):
            patch.append(f"*** Add File: {folder}/{name}")
            patch.extend("+" + line for line in after[name].splitlines())
    patch.append("*** End Patch")

    command = ["dotnet", str(cli)] if cli.suffix == ".dll" else [str(cli)]
    commands = {
        "patch": [["codex", "--codex-run-as-apply-patch", "\n".join(patch)]],
        "script": [[sys.executable, "-c", SCRIPT]],
        "inline": [command + ["extract-types", *group, "--apply"] for group in groups],
        "grouped": [command + ["extract-types", *chain.from_iterable(groups), "--apply"]],
        "interactive": [command + ["batch", "--interactive"]],
    }
    session = "".join(
        f"steps:\n  - extract-types:\n      from: {path}\n      names: [{first}, {second}]\n:apply\n"
        for path, first, second in groups
    )
    return sources, expected, commands, session


def run(directory, commands, stdin):
    started = perf_counter()
    for command in commands:
        result = subprocess.run(command, cwd=directory, input=stdin, capture_output=True, text=True)
        if result.returncode:
            raise RuntimeError(result.stdout + result.stderr)
    return (perf_counter() - started) * 1000


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cli", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=11)
    parser.add_argument("--pairs", type=int, default=1, help="Number of small/large source pairs")
    parser.add_argument("--same-folder", action="store_true")
    parser.add_argument("--workflows", nargs="+", default=["patch", "script", "inline", "grouped"],
                        choices=["patch", "script", "inline", "grouped", "interactive"])
    args = parser.parse_args()
    if args.runs < 1 or args.pairs < 1:
        parser.error("Runs and pairs must be positive")
    sources, expected, commands, session = prepare(args.pairs, args.cli.resolve(strict=True), args.same_folder)
    samples = {name: [] for name in args.workflows}
    for index in range(args.runs + 1):
        offset = index % len(samples)
        for name in list(samples)[offset:] + list(samples)[:offset]:
            with TemporaryDirectory(prefix="editbear-timing-") as folder:
                directory = Path(folder)
                for path, text in sources.items():
                    (directory / path).parent.mkdir(exist_ok=True)
                    (directory / path).write_text(text, encoding="utf-8", newline="\n")
                elapsed = run(directory, commands[name], session if name == "interactive" else None)
                if index == 0:
                    (directory / "Inventory.csproj").write_text(PROJECT, encoding="utf-8")
                    subprocess.run(["dotnet", "restore", "-p:NuGetAudit=false"], cwd=directory,
                                   check=True, stdout=subprocess.PIPE)
                    verify(directory, expected)
                else:
                    check_files(directory, expected)
                    samples[name].append(elapsed)
    print(f"{len(sources)} sources, {args.runs} timed runs each, one untimed build per workflow")
    for name, times in samples.items():
        if name == "interactive":
            chars = len("batch --interactive") + len(session)
        elif name in ("patch", "script"):
            chars = len(commands[name][0][-1])
        else:
            chars = sum(len(" ".join(cmd[cmd.index("extract-types"):])) for cmd in commands[name])
        print(f"{name:8} {median(times):7.2f} ms median [{min(times):.2f}, {max(times):.2f}] "
              f"processes={len(commands[name])}, payload characters={chars}")


if __name__ == "__main__":
    main()
