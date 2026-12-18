"""Prepare pristine workspaces and check the files, build and behavior outside the timed turn."""

from contextlib import contextmanager
import hashlib
import os
from pathlib import Path
import secrets
import shutil
import subprocess
import tempfile

from tickets import PROJECT


BUILD = "dotnet build -c Release --no-restore --nologo -v:q"
OUTPUT = Path("bin/Release/net10.0/Dispatch.dll")
PROBE_PROJECT = PROJECT.replace("<TargetFramework>", "<OutputType>Exe</OutputType>\n    <TargetFramework>").replace(
    "</Project>", """  <ItemGroup>
    <Reference Include="Dispatch" HintPath="../src/bin/Release/net10.0/Dispatch.dll" />
  </ItemGroup>
</Project>""")
WINDOWS_SANDBOX = ['-c', 'windows.sandbox="unelevated"'] if os.name == 'nt' else []


@contextmanager
def workspace():
    # Use the normal inherited workspace ACL. Python's private temporary directories
    # can prevent the Windows restricted token from opening the synthetic project.
    parent = Path(tempfile.gettempdir()).resolve()
    root = parent / ("codex-case-" + secrets.token_hex(12))
    root.mkdir()
    try:
        yield root
    finally:
        if root.resolve() != root or root.parent != parent or not root.name.startswith("codex-case-"):
            raise ValueError("Unexpected scratch path")
        shutil.rmtree(root)


def environment():
    # A standalone CLI must not inherit a desktop thread or the desktop runner's package identity.
    env = {key: value for key, value in os.environ.items()
           if not key.startswith("CODEX_") or key in ("CODEX_HOME", "CODEX_POWERSHELL_PATH")}
    if os.name == "nt":
        # PowerShell 7.7's native-output pipes fail under the Windows restricted token.
        shell = Path(env["SYSTEMROOT"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
        env["CODEX_POWERSHELL_PATH"] = str(shell)
        env["PATH"] = os.pathsep.join([str(shell.parent), *(p for p in env["PATH"].split(os.pathsep)
                                                           if not (Path(p) / "pwsh.exe").is_file())])
    return dict(env, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
                DOTNET_CLI_UI_LANGUAGE="en-US", DOTNET_NOLOGO="true", PYTHONUTF8="1")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def snapshot(src):
    result = {}
    for file in src.rglob("*"):
        relative = file.relative_to(src)
        if file.is_symlink() or (hasattr(file, "is_junction") and file.is_junction()):
            raise ValueError("Unexpected linked path")
        if relative.parts[0] not in ("bin", "obj") and file.is_file():
            result[relative.as_posix()] = file.read_bytes()
    return result


def digest(files):
    return sha(b"".join(name.encode() + b"\0" + data + b"\0" for name, data in sorted(files.items())))


def encoded(files):
    return {path: text.encode("utf8") for path, text in files.items()}


def populate(root, files):
    root.mkdir()
    for name, data in files.items():
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)


def run_dotnet(root, *args, sandbox=False):
    prefix = ['codex', 'sandbox', *WINDOWS_SANDBOX, '-c', 'sandbox_mode="workspace-write"', '--'] if sandbox else []
    return subprocess.run([*prefix, "dotnet", *args], cwd=root, env=environment(), stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, encoding="utf8", errors="replace", timeout=90)


def prepare(root, files):
    populate(root, files)
    restored = run_dotnet(root, "restore", "--nologo", "-v:q")
    if restored.returncode:
        raise RuntimeError(restored.stdout)
    if snapshot(root) != files:
        raise ValueError("Restore changed the fixture")


def check_examples(ticket, files):
    for index, replacements in enumerate(ticket.mutants, 1):
        driver = """using Dispatch;
try
{
    BillingExamples.Run();
}
catch (System.InvalidOperationException)
{
    System.Console.WriteLine("Regression detected");
}
"""
        with workspace() as root:
            src = root / "mutation"
            project = PROJECT.replace("<TargetFramework>", "<OutputType>Exe</OutputType><TargetFramework>")
            edits = {**replacements, "Dispatch.csproj": project, "TestDriver.cs": driver}
            populate(src, {**files, **encoded(edits)})
            result = run_dotnet(src, "run", "-c", "Release", sandbox=True)
            if result.returncode or "Regression detected" not in result.stdout.splitlines():
                return "examples", f"Missed regression {index}\n" + result.stdout
    return "passed", ""


def check(ticket, files, agent_binary=None):
    """Do not build a changed project file, extra scripts or altered unrelated sources."""
    before = encoded(ticket.before)
    changed = {name for name in files.keys() | before.keys() if files.get(name) != before.get(name)}
    if set(files) != set(ticket.reference) or changed != ticket.changed:
        return "scope", f"Missing {sorted(ticket.changed - changed)}, unexpected {sorted(changed - ticket.changed)}"
    for name in changed & before.keys():
        comments = [line.strip() for line in before[name].splitlines() if line.strip().startswith((b"//", b"'"))]
        if any(line not in files[name] for line in comments):
            return "comments", f"Missing original comment in {name}"

    with workspace() as root:
        src = root / "src"
        populate(src, files)
        rebuilt = run_dotnet(src, "build", "-c", "Release", "--nologo", "-v:q", sandbox=True)
        if rebuilt.returncode:
            return "rebuild", rebuilt.stdout
        if agent_binary is not None and sha((src / OUTPUT).read_bytes()) != agent_binary:
            return "stale-build", "The agent DLL and clean rebuild differ"
        probe = root / "probe"
        populate(probe, encoded({"Verification.csproj": PROBE_PROJECT, "Program.cs": ticket.probe}))
        tests = run_dotnet(probe, "run", "-c", "Release", "--nologo", sandbox=True)
        if tests.returncode:
            return "behavior", tests.stdout
        if files != snapshot(src):
            return "scope", "Checks changed the source tree"
    return check_examples(ticket, files)


def preflight(ticket):
    with workspace() as root:
        src = root / "src"
        prepare(src, encoded(ticket.before))
        built = run_dotnet(src, *BUILD.split()[1:], sandbox=True)
        if built.returncode:
            raise RuntimeError(built.stdout)
    status, log = check(ticket, encoded(ticket.reference))
    if status != "passed":
        raise RuntimeError(status + "\n" + log)
    if check(ticket, encoded(ticket.before))[0] != "scope":
        raise ValueError("An unchanged project passed")
