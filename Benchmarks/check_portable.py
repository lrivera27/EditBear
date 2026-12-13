"""Developer check: split EditBear's own declarations with only the portable exe, then rebuild."""

import json
import os
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory

from compare_extract_types import PROJECT, implementations, project_edits, verify


ROOT = Path(__file__).resolve().parents[1]
SLICES = ("Batch", "BuildDiagnostics", "ChangeSignature", "CreateClasses", "EditSource", "ExtractEnums",
          "ExtractTypes", "FileEdits", "FindSymbol", "ImplementInterface", "Inject", "ProjectMap", "Propagate", "Setup")
CACHE = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))


def snapshot(folder):
    return {path.relative_to(folder): path.read_bytes() for path in folder.rglob("*") if path.is_file()}


def check(folder):
    project = folder / "source"
    project.mkdir()
    exe = folder / "EditBear.exe"
    shutil.copyfile(ROOT / "bin/native/EditBear.exe", exe)
    if b"System.Net.Http.dll" in exe.read_bytes():
        raise RuntimeError("Unexpected HTTP client in offline package")
    for name in ("EditBear.csproj", "Program.cs", "Properties/AGENTS.editbear.md",
                 ".agents/skills/editbear/SKILL.md", ".agents/skills/editbear/agents/openai.yaml",
                 ".agents/skills/editbear/references/commands.txt"):
        (project / name).parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / name, project / name)
    for name in SLICES:
        shutil.copytree(ROOT / name, project / name)

    expected_paths = snapshot(project).keys()
    # Repair two different namespaces in one edit before splitting the declarations.
    paths = []
    edit = ["edit"]
    for host, moved in (("FileEditPlan", "FileEditResult"), ("FileExtractionRequest", "SourceEditContent")):
        path = project / "FileEdits" / (host + ".cs")
        other = path.with_name(moved + ".cs")
        header, body = other.read_bytes().split(b";", 1)
        if not path.read_bytes().startswith(header + b";"):
            raise RuntimeError(f"Different namespaces in {host} and {moved}")
        combined = path.read_bytes().rstrip() + body
        old = f"namespace EditBear.{host};"
        path.write_bytes(combined.replace(b"namespace EditBear.FileEdits;", old.encode()))
        other.unlink()
        if paths:
            edit.append("--next")
        paths.append(str(path.relative_to(project)))
        if len(paths) == 1:
            edit.extend([paths[-1], "--replace", old, "namespace EditBear.FileEdits;"])
        else:
            edit.extend([paths[-1], "--between", "namespace EditBear.", f";\n\ninternal class {host}", "FileEdits"])

    system = os.environ["SystemRoot"]
    env = {"SystemRoot": system, "PATH": str(Path(system) / "System32"),
           "TEMP": str(folder), "TMP": str(folder), "DOTNET_ROOT": str(folder / "absent")}
    check_setup(folder, exe, env)
    # Read and restore a real method using only the candidate executable.
    target = Path("FileEdits/FileContent.cs")
    before = snapshot(project)
    callers = subprocess.check_output([exe, "callers", "Decode"], cwd=project, env=env, text=True)
    if "Call EditSource/InspectSourceUseCase.cs:" not in callers.replace("\\", "/"):
        raise RuntimeError("Missing call to Decode in InspectSourceUseCase")
    method = subprocess.check_output([exe, "inspect", target, "Matches"], cwd=project, env=env, text=True)
    if snapshot(project) != before or not method.startswith("public static bool Matches(") or " Encode(" in method:
        raise RuntimeError("Expected a read-only inspection of Matches alone")
    body = method.split("{", 1)[1].rsplit("}", 1)[0].strip().replace("\n        ", "\n")
    (project / target).write_bytes(before[target].replace(b"return !File.", b"return File."))
    edit.extend(["--next", target, "--body", "Matches", body])
    commands = [
        edit,
        ["extract-types", "--all", *paths],
    ]
    for command in commands:
        before = snapshot(project)
        subprocess.run([exe, *command, "--preview"], cwd=project, check=True, env=env)
        if snapshot(project) != before:
            raise RuntimeError("Preview modified the project")
        subprocess.run([exe, *command, "--apply"], cwd=project, check=True, env=env)

    after = snapshot(project)
    if after.keys() != expected_paths:
        raise RuntimeError("Unexpected files in the rebuilt project")
    for relative, contents in after.items():
        original = (ROOT / relative).read_bytes()
        if contents.replace(b"\r\n", b"\n") != original.replace(b"\r\n", b"\n"):
            raise RuntimeError(f"Source changed: {relative}")
    print(f"Verified {len(after)} project files against the working tree.", flush=True)

    check_skill(folder, project)

    fixture = folder / "implement"
    fixture.mkdir()
    original = implementations.seed(fixture, PROJECT)
    command = [exe, "implement", "Contracts/IStockItem.cs", *sorted(implementations.OUTPUTS)]
    subprocess.run([*command, "--preview"], cwd=fixture, check=True, env=env)
    if implementations.snapshot(fixture) != original:
        raise RuntimeError("Implementation preview modified the project")
    subprocess.run([*command, "--apply"], cwd=fixture, check=True, env=env)
    subprocess.run([*command, "--verify"], cwd=fixture, check=True, env=env)
    subprocess.run(["dotnet", "restore", "--source", str(CACHE), "-p:NuGetAudit=false"], cwd=fixture, check=True)
    implementations.verify(fixture, original)
    print("Verified C# and VB.NET implementations.", flush=True)
    check_members(folder / "members", exe, env)
    check_project(folder / "refactors", exe, env)


def check_project(project, exe, env):
    project.mkdir()
    expected = project_edits.seed(project, PROJECT)
    before = snapshot(project)
    report = subprocess.check_output([exe, "map"], cwd=project, env=env, text=True)
    if "Inventory.csproj -> Legacy/Legacy.vbproj" not in report or snapshot(project) != before:
        raise RuntimeError("Expected read-only project and dependency inspection")
    for command in (
        ["rename", "StockService.ReadStock", "FetchStock", "--root", "Inventory"],
        ["change-calls", "StockService.FetchStock(int)", "--argument", "1", "--replace", "25", "50", "--root", "Inventory"],
        ["inject", "Dispatch", "IClock", "--argument", "clock", "--root", "Shipping"],
        ["propagate", "int Rank", "Models/Stock.cs", "Models/StockDto.cs", "--map", "Models/Mapper.cs"],
        ["extract-interface", "Models/Stock.cs", "IStock.cs"],
        ["edit", "Legacy/Cost.vb", "--in", "Total", "--rename", "fee", "baseFee", "--extract", "Calculate"],
    ):
        before = snapshot(project)
        subprocess.run([exe, *command, "--preview"], cwd=project, env=env, check=True, stdout=subprocess.PIPE)
        if snapshot(project) != before:
            raise RuntimeError(f"{command[0]} preview modified the project")
        output = subprocess.check_output([exe, *command, "--apply"], cwd=project, env=env, text=True)
        if "Verified " not in output:
            raise RuntimeError(f"Missing write verification for {command[0]}")
    subprocess.run(["dotnet", "restore", "--source", str(CACHE), "-p:NuGetAudit=false"], cwd=project, check=True)
    verify(project, expected, project_edits.check)
    print("Verified project refactors and independently rebuilt both projects.", flush=True)


def check_setup(folder, exe, env):
    project = folder / "Sample project"
    project.mkdir()
    tool = project / "Team's tools" / "EditBear.exe"
    tool.parent.mkdir()
    shutil.copyfile(exe, tool)
    command = [tool, "setup", project]
    before = snapshot(project)
    subprocess.run([*command, "--preview"], cwd=folder, env=env, check=True)
    if snapshot(project) != before:
        raise RuntimeError("Setup preview modified the project")
    subprocess.run([*command, "--apply"], cwd=folder, env=env, check=True)
    installed = snapshot(project)
    rules = installed[Path("AGENTS.md")].decode()
    if r"& '.\Team''s tools\EditBear.exe'" not in rules or str(folder) in rules:
        raise RuntimeError("Expected a portable, quoted PowerShell invocation")
    for name in ("SKILL.md", "agents/openai.yaml"):
        path = Path(".agents/skills/editbear") / name
        if installed[path] != (ROOT / path).read_bytes():
            raise RuntimeError(f"Unexpected skill contents in {path}")
    subprocess.run([tool, "setup", "--apply"], cwd=project, env=env, check=True)
    if snapshot(project) != installed:
        raise RuntimeError("Repeated setup changed project files")


def check_members(project, exe, env):
    vb = project / "Legacy"
    vb.mkdir(parents=True)
    (vb / "Legacy.vbproj").write_text(PROJECT)
    reference = '<ItemGroup><ProjectReference Include="Legacy/Legacy.vbproj" /></ItemGroup>'
    app = PROJECT.replace("<PropertyGroup>", "<PropertyGroup><OutputType>Exe</OutputType>")
    (project / "Probe.csproj").write_text(app.replace("</Project>", reference + "</Project>"))
    calls = project / "Calls"
    calls.mkdir()
    (calls / "IStock.cs").write_text("public interface IStock { int ReadStock(int id); }")
    (calls / "Stock.cs").write_text("public class Stock : IStock { public int ReadStock(int id) => id; }")
    (calls / "Reader.cs").write_text("public class Reader { public static int Run(IStock store, int id) => store.ReadStock(id); }")
    signature = [exe, "change-signature", "Stock.ReadStock(int)", "--add", "bool active",
                 "--argument", "true", "--root", "Calls"]
    before = snapshot(project)
    subprocess.run([*signature, "--preview"], cwd=project, check=True, env=env)
    if snapshot(project) != before:
        raise RuntimeError("Signature preview modified the project")
    subprocess.run([*signature, "--apply"], cwd=project, check=True, env=env)
    # Observe the forwarded value independently of the successful build.
    subprocess.run([exe, "edit", "Calls/Stock.cs", "--body", "ReadStock", "active ? id + 1 : id", "--apply"],
                   cwd=project, check=True, env=env)
    (project / "Item.cs").write_text("""public class Item
{
    public int Total(int x) { var sum = x + 1; return sum * 2; }
    public int Scale(int x) => x * 3;
}
""")
    (vb / "Item.vb").write_text("""Public Class Item
    Public Function Total(x As Integer) As Integer
        Dim sum = x + 1
        Return sum * 2
    End Function
    Public Function Scale(x As Integer) As Integer
        Return x * 3
    End Function
End Class
""")
    (vb / "Clock.vb").write_text("Public Class Clock\nEnd Class\n")
    (project / "Limits.cs").write_text("""public partial class Limits
{
    public static int Cap(int x) => x + 25;
    public static long Cap(long x) => x + 25;
}
""")
    (project / "Limits.Other.cs").write_text("public partial class Limits { public static int Cap() => 25; }")
    (vb / "Limits.vb").write_text("""Partial Public Class Limits
    Public Shared Function Cap(x As Integer) As Integer
        Return x + 25
    End Function
    Public Shared Function Cap(x As Long) As Long
        Return x + 25
    End Function
End Class
""")
    (vb / "Limits.Other.vb").write_text("Partial Public Class Limits\nPublic Shared Function Cap() As Integer\nReturn 25\nEnd Function\nEnd Class\n")
    subprocess.run([exe, "edit", "Limits.cs", "--in", "Limits.Cap(int)", "--replace", "25", "80",
                    "--next", "Legacy/Limits.vb", "--in", "Limits.Cap(Integer)", "--replace", "25", "80",
                    "--apply"], cwd=project, check=True, env=env)
    (project / "Program.cs").write_text("""var current = new Item(new Clock());
var legacy = new Legacy.Item(new Legacy.Clock());
if (!current.Ready() || !legacy.Ready() || current.Name != "" || legacy.Name != "") return 1;
if (Limits.Cap() != 25 || Legacy.Limits.Cap() != 25) return 4;
for (var x = -50; x < 50; x++)
{
    if (current.Total(x) != (x + 1) * 2 || legacy.Total(x) != (x + 1) * 2) return 2;
    if (current.Scale(x) != x * 5 || legacy.Scale(x) != x * 5) return 3;
    if (Limits.Cap(x) != x + 80 || Legacy.Limits.Cap(x) != x + 80) return 5;
    if (Limits.Cap((long)x) != x + 25 || Legacy.Limits.Cap((long)x) != x + 25) return 6;
    if (Reader.Run(new Stock(), x) != x + 1) return 7;
}
return 0;
public class Clock {}
""")
    targets = ["Item.cs", "Legacy/Item.vb"]
    command = ["edit", *targets, "--properties", "int Id", "string Name", "--inject", "Clock",
               "--in", "Total", "--rename", "sum", "subtotal", "--in", "Scale", "--replace", "3", "5", "--extract", "Times"]
    before = snapshot(project)
    subprocess.run([exe, *command, "--preview"], cwd=project, check=True, env=env)
    if snapshot(project) != before:
        raise RuntimeError("Member preview modified the project")
    subprocess.run([exe, *command, "--apply"], cwd=project, check=True, env=env)
    for path in targets:
        text = (project / path).read_text()
        if "subtotal" not in text or text.count("Times(") != 2:
            raise RuntimeError(f"Missing refactoring in {path}")
    subprocess.run([exe, "edit", targets[0], "--add-method", "public bool Ready() => _clock != null;",
                    "--next", targets[1], "--add-method", "Public Function Ready() As Boolean\n    Return _clock IsNot Nothing\nEnd Function",
                    "--apply"], cwd=project, check=True, env=env)
    subprocess.run(["dotnet", "restore", "--source", str(CACHE), "-p:NuGetAudit=false"], cwd=project, check=True)
    subprocess.run(["dotnet", "run", "--no-restore", "-c", "Release"], cwd=project, check=True)
    print("Verified C# parameter forwarding, member generation and partial-class overloads on 100 inputs.", flush=True)


def check_skill(folder, project):
    skill = folder / "Claude skills/editbear"
    cache = folder / "empty-cache"
    env = dict(os.environ, NUGET_PACKAGES=str(cache), DOTNET_CLI_TELEMETRY_OPTOUT="1")
    subprocess.run(["dotnet", "build", "-c", "Release", "-o", skill], cwd=project, env=env, check=True)
    assets = json.loads((project / "obj/project.assets.json").read_text(encoding="utf-8-sig"))
    sources = assets["project"]["restore"]["sources"]
    if assets["libraries"] or list(map(Path, sources)) != [project] or any(cache.rglob("*.nupkg")):
        raise RuntimeError("The skill build must use the installed SDK alone")
    if any(skill.rglob("*.exe")):
        raise RuntimeError("Unexpected executable in the managed skill")
    for name in ("SKILL.md", "references/commands.txt"):
        if (skill / name).read_bytes() != (ROOT / ".agents/skills/editbear" / name).read_bytes():
            raise RuntimeError(f"Unexpected skill contents in {name}")
    command = ["dotnet", skill / "EditBear.dll", "inspect", "FileEdits/FileContent.cs", "Matches"]
    if not subprocess.check_output(command, cwd=project, env=env, text=True).startswith("public static bool Matches("):
        raise RuntimeError("The locally built skill could not inspect a method")
    print("Verified the source-only skill build with an empty NuGet cache.", flush=True)


if __name__ == "__main__":
    with TemporaryDirectory(prefix="editbear-self-") as folder:
        check(Path(folder))
