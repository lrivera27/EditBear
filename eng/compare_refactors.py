"""Offline comparison using Python 3, pwsh, the .NET 10 SDK and two EditBear DLLs or executables."""

import argparse
import hashlib
import itertools
import json
import os
import statistics
import subprocess
import tempfile
import time
from pathlib import Path

PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <RestoreSources>$(MSBuildProjectDirectory)</RestoreSources>
    <NuGetAudit>false</NuGetAudit>
  </PropertyGroup>
</Project>
"""

MODES = ["No skill", "Current", "Fix"]
LABELS = ["North", "East", "South", "West", "Central", "Coast", "Retail", "Market",
          "Wholesale", "Premium", "Outlet", "Online"]


def signature(callers=12, named=False):
    before = {
        "IStore.cs": "namespace Shop; public interface IStore { int Load(int id); }",
        "Store.cs": """namespace Shop;
public class Store : IStore
{
    public int Load(int id) => id;
    public int Load(string key) => key.Length;
}""",
        "Archive.cs": "namespace Archive; public class Store { public int Load(int id) => 0; public int Fetch() => 1; }",
    }
    after = dict(before)
    for path in ("IStore.cs", "Store.cs"):
        after[path] = after[path].replace("Load(int id)", "Fetch(int id, bool active)")
    for i in range(callers):
        path = f"View{LABELS[i] if named else i}.cs"
        kind = "IStore" if i % 2 else "Store"
        caller = f"""using Shop;
using static System.Math;
namespace Screens;
class View{i}
{{
    public int Read({kind} source, int amount)
    {{
        var local = new Store();
        // source.Load(id: 25)
        return source.Load(id: 25) + local.Load(Abs(amount)) + local.Load("25") + new Archive.Store().Load(25);
    }}
}}"""
        before[path] = caller
        after[path] = caller.replace("return source.Load(id: 25) + local.Load(Abs(amount))",
                                     "return source.Fetch(id: 50, active: false) + local.Fetch(Abs(amount), false)")
    before["Program.cs"] = after["Program.cs"] = """using Shop;
Console.WriteLine(new Screens.View0().Read(new Store(), -3) + new Screens.View1().Read(new Store(), -3));"""
    commands = [
        """foreach ($f in 'IStore.cs','Store.cs') {
    [IO.File]::WriteAllText($f,[IO.File]::ReadAllText($f).Replace('Load(int id)','Fetch(int id, bool active)'))
}
foreach ($f in [IO.Directory]::GetFiles('.','View*.cs')) {
    $s = [IO.File]::ReadAllText($f).Replace('return source.Load(id: 25)','return source.Fetch(id: 50, active: false)').Replace('local.Load(Abs(amount))','local.Fetch(Abs(amount), false)')
    [IO.File]::WriteAllText($f,$s)
}""",
        """& $tool --summary edit IStore.cs Store.cs --replace 'Load(int id)' 'Fetch(int id, bool active)' --next 'View*.cs' --in Read --replace 'source.Load(id: 25)' 'source.Fetch(id: 50, active: false)' --replace 'local.Load(Abs(amount))' 'local.Fetch(Abs(amount), false)' --apply""",
        """& $tool --summary refactor change-calls 'Shop.Store.Load(int)' --argument 1 --replace 25 50 --then change-signature 'Shop.Store.Load(int)' --add 'bool active' --argument false --then rename 'Shop.Store.Load(int,bool)' Fetch --apply""",
        """& $tool --summary change-signature 'Shop.Store.Load(int)' --add 'bool active' --argument false --replace-argument 1 25 50 --rename-method Fetch --apply""",
    ]
    return before, after, commands, "110"


def dependency(named=False):
    before = {
        "Clock.cs": "namespace Shipping; public interface IClock {} public class Clock : IClock {}",
        "Dispatch.cs": "namespace Shipping; public class Dispatch { public Dispatch(int id) { Id = id; } public int Id { get; } }",
        "Archive.cs": "namespace Archive; class Dispatch { public Dispatch(int id) {} static Dispatch Make() => new Dispatch(7); }",
    }
    after = dict(before)
    after["Dispatch.cs"] = before["Dispatch.cs"].replace("public Dispatch(int id) { ",
        "private readonly IClock _clock; public Dispatch(int id, IClock clock) { _clock = clock; ")
    for style, call, new_call in (("Alias", "new Job(7)", "new Job(7, clock)"),
                                  ("Named", "new Shipping.Dispatch(id: 7)", "new Shipping.Dispatch(id: 7, clock: clock)"),
                                  ("Short", "new(7)", "new(7, clock)")):
        for i in range(4):
            path = f"{style}{LABELS[i] if named else i}.cs"
            code = f"""using Job = Shipping.Dispatch;
using Shipping;
namespace Screens;
class {style}{i} {{ public Job Make(IClock clock) => {call}; }}"""
            before[path] = code
            after[path] = code.replace(call, new_call)
    before["Program.cs"] = after["Program.cs"] = """using Screens;
var clock = new Shipping.Clock();
Console.WriteLine(new Alias0().Make(clock).Id + new Short0().Make(clock).Id + new Named0().Make(clock).Id);"""
    commands = [
        """$f='Dispatch.cs'
$s=[IO.File]::ReadAllText($f).Replace('public Dispatch(int id) {','private readonly IClock _clock; public Dispatch(int id, IClock clock) { _clock = clock;')
[IO.File]::WriteAllText($f,$s)
foreach ($prefix in 'Alias','Named','Short') {
    foreach ($f in [IO.Directory]::GetFiles('.',"$prefix*.cs")) {
        $s=[IO.File]::ReadAllText($f).Replace('(7)','(7, clock)').Replace('(id: 7)','(id: 7, clock: clock)')
        [IO.File]::WriteAllText($f,$s)
    }
}""",
        """& $tool --summary edit Dispatch.cs --add-dependency IClock --next 'Alias*.cs' 'Short*.cs' --replace '(7)' '(7, clock)' --next 'Named*.cs' --replace '(id: 7)' '(id: 7, clock: clock)' --apply""",
        """& $tool --summary add-dependency Shipping.Dispatch IClock --argument clock --apply""",
    ]
    return before, after, commands, "21"


def extraction():
    before = {
        "Totals.cs": """namespace Shop;
public class Totals
{
    public int Score(int[] data)
    {
        var total = 0;
        foreach (var value in data)
        {
            if (value > 0) total += value;
        }
        return total * 2;
    }
}""",
        "Program.cs": "Console.WriteLine(new Shop.Totals().Score([1, -2, 3]));"
    }
    after = dict(before)
    after["Totals.cs"] = """namespace Shop;
public class Totals : ITotals
{
    public int Score(int[] data)
    {
        var total = SumPositive(data);
        return total * 2;
    }

    private int SumPositive(int[] data)
    {
        var total = 0;
        foreach (var value in data)
        {
            if (value > 0) total += value;
        }
        return total;
    }
}"""
    after["ITotals.cs"] = """namespace Shop;

public interface ITotals
{
    int Score(int[] data);
}"""
    contract = """[IO.File]::WriteAllText('ITotals.cs', @'
namespace Shop;

public interface ITotals
{
    int Score(int[] data);
}
'@)"""
    commands = [
        """$f='Totals.cs'
$s=[IO.File]::ReadAllText($f).Replace('class Totals','class Totals : ITotals')
$i=$s.IndexOf('        var total')
$j=$s.IndexOf('        return total')
$body=$s.Substring($i,$j-$i)
$s=$s.Remove($i,$j-$i).Insert($i,"        var total = SumPositive(data);\x60n")
$s=$s.Insert($s.LastIndexOf('}'),"\x60n    private int SumPositive(int[] data)\x60n    {\x60n$body        return total;\x60n    }\x60n")
[IO.File]::WriteAllText($f,$s)
""" + contract,
        """$helper=@'
private int SumPositive(int[] data)
{
    var total = 0;
    foreach (var value in data)
    {
        if (value > 0) total += value;
    }
    return total;
}
'@
& $tool --summary edit Totals.cs --replace 'class Totals' 'class Totals : ITotals' --add-method $helper --body Score "var total = SumPositive(data);\x60nreturn total * 2;" --apply
if ($LASTEXITCODE -ne 0) { exit 1 }
""" + contract,
        """& $tool --summary refactor edit Totals.cs --in Score --extract-lines 6-10 SumPositive --then extract-interface Totals.cs ITotals.cs --apply""",
    ]
    return before, after, commands, "8"

def project(tasks):
    """Use one project and one invocation per approach, with all three runtime checks."""
    before, after = {}, {}
    program = ["using Shop;", "using Screens;"]
    direct, current, fix, answers = [], [], [], []
    for index, (sources, expected, commands, answer) in enumerate(tasks):
        for path, content in expected.items():
            if path == "Program.cs":
                program.extend(line for line in content.splitlines() if not line.startswith("using "))
                continue
            # Two fixtures have unrelated classes in Archive.cs
            destination = f"Archive{index}.cs" if path == "Archive.cs" else path
            if destination in after:
                raise ValueError(f"Repeated fixture path {destination}")
            if path in sources:
                before[destination] = sources[path]
            after[destination] = content

        direct.append(commands[0])
        for parts, script in [(current, commands[1]), (fix, commands[2])]:
            step = script.removeprefix("& $tool --summary ").removeprefix("refactor ").removesuffix(" --apply")
            parts.append(step)
        answers.append(answer)
    before["Program.cs"] = after["Program.cs"] = "\n".join(program)

    def refactor(parts):
        return "& $tool --summary refactor " + " --then ".join(parts) + " --apply"

    commands = ["\n".join(direct), refactor(current), refactor(fix)]
    return before, after, commands, "\n".join(answers)


def run(directory, *args):
    result = subprocess.run(args, cwd=directory, capture_output=True, text=True, encoding="utf-8", timeout=90)
    if result.returncode:
        raise RuntimeError(f"{args[0]} failed ({result.returncode})\n{result.stdout}\n{result.stderr}")
    return result.stdout


def invocation(tool):
    return ["dotnet", tool] if tool.suffix.lower() == ".dll" else [tool]


def script_for(tool, script):
    return script.replace("& $tool ", "dotnet $tool ") if tool.suffix.lower() == ".dll" else script


def trial(fixture, mode, tool):
    before, after, commands, answer = fixture
    command = script_for(tool, commands[mode]) if mode else commands[mode]
    with tempfile.TemporaryDirectory(prefix="editbear-trial-") as directory:
        root = Path(directory)
        (root / "Demo.csproj").write_text(PROJECT, encoding="utf-8")
        for path, text in before.items():
            (root / path).write_text(text, encoding="utf-8", newline="\n")

        run(root, "dotnet", "restore", "--nologo", "-v:q")
        # PowerShell is already running when timing starts. Include EditBear process startup.
        driver = """$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$tool = $args[0]
[IO.Directory]::SetCurrentDirectory((Get-Location).Path)
$timer = [Diagnostics.Stopwatch]::StartNew()
""" + command + """
$timer.Stop()
[Console]::WriteLine($timer.ElapsedTicks * 1000.0 / [Diagnostics.Stopwatch]::Frequency)
"""
        (root / "driver.ps1").write_text(driver, encoding="utf-8", newline="\n")
        output = run(root, "pwsh", "-NoProfile", "-NonInteractive", "-File", "driver.ps1", tool)
        lines = output.strip().splitlines()
        millis = float(lines[-1].replace(",", "."))
        found = {str(p.relative_to(root)) for p in root.rglob("*.cs") if "obj" not in p.parts}
        if found != set(after):
            raise AssertionError(f"unexpected files: {found ^ set(after)}")
        for name, expected in after.items():
            actual = (root / name).read_text(encoding="utf-8-sig")
            # The old method inserter omits a separator before a second class member.
            if actual.rstrip().replace("\n\n", "\n") != expected.rstrip().replace("\n\n", "\n"):
                raise AssertionError(f"{name}\nexpected:\n{expected}\nactual:\n{actual}")

        start = time.perf_counter()
        run(root, "dotnet", "build", "--nologo", "--no-restore", "-c", "Release", "-v:q", "-m:1")
        build_ms = 1000 * (time.perf_counter() - start)
        value = run(root, "dotnet", "bin/Release/net10.0/Demo.dll").strip()
        if value != answer:
            raise AssertionError(f"incorrect result {value}, expected {answer}")
        return dict(edit_ms=millis, build_ms=build_ms, through_build_ms=millis+build_ms,
                    command_chars=len(command), output_chars=len("\n".join(lines[:-1])),
                    files_changed=sum(before.get(k) != v for k,v in after.items()),
                    command=command, output="\n".join(lines[:-1]))


def invalid_edit(mode, tool):
    """Measure whether a syntactically valid, unbound identifier reaches disk."""
    with tempfile.TemporaryDirectory(prefix="editbear-guard-") as directory:
        root = Path(directory)
        project = root / "Demo.csproj"
        project.write_text(PROJECT, encoding="utf-8")
        (root / "Program.cs").write_text("Console.WriteLine(new Order().Get());", encoding="utf-8")
        source = root / "Order.cs"
        original = b"class Order { public int Get() => 25; }"
        source.write_bytes(original)
        run(root, "dotnet", "build", "--nologo", "-v:q")
        if mode == 0:
            run(root, "pwsh", "-NoProfile", "-Command",
                "Set-Content Order.cs ((Get-Content Order.cs -Raw).Replace('25','missingTax')) -NoNewline")
            edit_status = 0
        else:
            edit = subprocess.run([*invocation(tool), "--summary", "edit", "Order.cs", "--in", "Get",
                                   "--replace", "25", "missingTax", "--apply"],
                                  cwd=root, capture_output=True, timeout=30)
            edit_status = edit.returncode
            if edit_status and b"CS0103" not in edit.stderr:
                raise RuntimeError("unexpected failure in the invalid-edit probe")
        changed = source.read_bytes() != original
        build = subprocess.run(["dotnet", "build", "--no-restore", "--nologo", "-v:q"],
                               cwd=root, capture_output=True, timeout=90)
        if changed and (b"missingTax" not in source.read_bytes() or b"CS0103" not in build.stdout):
            raise AssertionError("The invalid edit did not produce the expected compiler error")
        if not changed and (build.returncode or not edit_status):
            raise AssertionError("The edit did not report a refusal and leave a passing build")
        return dict(mode=MODES[mode], changed=changed, exit_code=edit_status, build_passed=build.returncode == 0)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("current", type=Path)
    parser.add_argument("fix", type=Path)
    parser.add_argument("--rounds", type=int, default=6)
    comparison = parser.add_mutually_exclusive_group()
    comparison.add_argument("--combined", action="store_true",
                            help="Compare the original semantic commands against the single-pass method update.")
    comparison.add_argument("--matched", action="store_true",
                            help="Run the same single-pass commands on both builds to isolate implementation changes.")
    parser.add_argument("--callers", type=int, default=12, help="Number of caller files for the signature task.")
    parser.add_argument("--task", choices=["signature", "dependency", "extraction", "project"],
                        help="Run one task, or use project to combine all three under one root.")
    parser.add_argument("--named", action="store_true", help="Give caller files descriptive suffixes instead of numbers.")
    parser.add_argument("--json", type=Path, required=True)
    args = parser.parse_args()
    if args.rounds < 1 or args.callers < 2:
        parser.error("Use at least one round and two caller files.")
    if args.named and args.callers > len(LABELS):
        parser.error(f"Choose at most {len(LABELS)} callers with --named.")
    if args.task == "project" and not (args.combined or args.matched):
        parser.error("Use --combined or --matched for the single-project comparison.")
    tools = ["none", args.current.resolve(strict=True), args.fix.resolve(strict=True)]
    os.environ.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true")
    rows = []
    fixtures = dict(signature=signature(args.callers, args.named), dependency=dependency(args.named), extraction=extraction())
    if args.combined or args.matched:
        for _, _, commands, _ in fixtures.values():
            current = commands[-1] if args.matched else commands[2]
            commands[:] = [commands[0], current, commands[-1]]
    if args.task == "project":
        fixtures = {"project": project(fixtures.values())}
    tasks = [args.task] if args.task else list(fixtures)
    orders = list(itertools.permutations(range(len(MODES))))
    for turn in range(args.rounds):
        for offset in range(len(tasks)):
            task_index = (turn + offset) % len(tasks)
            task = tasks[task_index]
            order = orders[(turn + 2 * task_index) % len(orders)]
            for position, mode in enumerate(order):
                row = dict(turn=turn+1, task=task, position=position+1, mode=MODES[mode])
                try:
                    row.update(trial(fixtures[task], mode, tools[mode]))
                    print(row["turn"], row["task"], row["mode"], round(row["edit_ms"], 1), "ms verified", flush=True)
                except (AssertionError, RuntimeError, subprocess.TimeoutExpired) as error:
                    row["error"] = str(error)
                    print(row["task"], row["mode"], str(error)[:900], flush=True)
                rows.append(row)
                args.json.write_text(json.dumps(rows, indent=2, ensure_ascii=False), encoding="utf-8")

    for mode in MODES:
        valid = [r for r in rows if r["mode"] == mode and "error" not in r]
        print(mode, len(valid), "/", len(tasks)*args.rounds, "verified")
        for task in tasks:
            matches = [r for r in valid if r["task"] == task]
            if matches:
                print(" ", task, "median ms editing / through build, script characters",
                      *(round(statistics.median(r[k] for r in matches), 1)
                        for k in ("edit_ms", "through_build_ms", "command_chars")))
        if len(valid) == len(tasks) * args.rounds:
            totals = [[r for r in valid if r["turn"] == turn] for turn in range(1, args.rounds + 1)]
            print("  all tasks, median ms editing / through build",
                  *(round(statistics.median(sum(r[k] for r in group) for group in totals), 2)
                    for k in ("edit_ms", "through_build_ms")))
    guard = [invalid_edit(mode, tool) for mode, tool in enumerate(tools)]
    print("Invalid edit, outside the timed trials", guard)
    binaries = {mode: hashlib.sha256(tool.read_bytes()).hexdigest() for mode, tool in zip(MODES[1:], tools[1:])}
    report = dict(combined=args.combined, matched=args.matched, callers=args.callers, named=args.named,
                  sha256=binaries, trials=rows, guard=guard)
    if (args.combined or args.matched) and not args.task:
        # Keep optional help separate from the timed, prewritten scripts.
        topics = ["--help", "change-signature", "refactor", "add-dependency"]
        report["examples"] = {
            mode: dict(command=script_for(tool, "& $tool " + " ".join(topics)),
                       output=run(Path.cwd(), *invocation(tool), *topics).rstrip())
            for mode, tool in zip(MODES[1:], tools[1:])
        }
    args.json.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    if any("error" in row for row in rows):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
