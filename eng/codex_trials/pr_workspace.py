"""Check out pinned public PR parents. Build and test in separate offline workspaces."""

import io
import json
import os
from pathlib import Path
import re
import subprocess

from verify import WINDOWS_SANDBOX, digest, environment, populate, workspace


ROOT = Path(__file__).resolve().parents[2]
DATA = ROOT / "work/pull-requests"
SERIES = ("primary", "validation", "repeat", "clarified", "confirmation", "guidance")
SANDBOX = ["codex", "sandbox", *WINDOWS_SANDBOX, "-c", 'sandbox_mode="workspace-write"', "--"]
SUMMARY = re.compile(r"Failed:\s+(\d+), Passed:\s+(\d+), Skipped:\s+(\d+), Total:\s+(\d+)")


class Series:
    def __init__(self, name):
        if name not in SERIES:
            raise ValueError("Unknown session series")
        self.path = DATA if name == "primary" else DATA / name
        settings = json.loads((self.path / "tasks.json").read_text(encoding="utf8"))
        self.tasks = settings["tasks"]
        self.names = settings["study"]
        self.rounds = settings.get("rounds", 5)


PRIMARY = Series("primary")


def check(condition, message):
    if not condition:
        raise ValueError(message)


def configure(package_dir):
    # Disable build server reuse and limit MSBuild fan-out inside the Windows sandbox.
    os.environ.update(NUGET_PACKAGES=str(package_dir.resolve()), DOTNET_PROCESSOR_COUNT="4",
                      UseSharedCompilation="false", MSBUILDDISABLENODEREUSE="1",
                      DOTNET_ROLL_FORWARD="Major", DOTNET_CLI_UI_LANGUAGE="en-US")


def git(repo, *args, **options):
    return subprocess.check_output(["git", "-C", repo, *args], **options)


def fetch(repo, tasks):
    if not repo.exists():
        subprocess.run(["git", "init", "--bare", "-q", repo], check=True)
    for item in tasks.values():
        check(re.fullmatch(r"[a-zA-Z0-9_.-]+/[a-zA-Z0-9_.-]+", item["repo"]), "Unexpected repository")
        check(re.fullmatch(r"[a-f0-9]{40}", item["merge"]), "Expected a pinned commit")
        git(repo, "-c", "credential.helper=", "fetch", "-q", "--no-tags", "--depth=2",
            "https://github.com/" + item["repo"] + ".git", item["merge"])


def check_path(path):
    parts = path.split("/")
    check(not Path(path).is_absolute() and not any(c in path for c in "\\:\0")
          and all(p.lower() not in ("", ".", "..", ".git") and p == p.rstrip(". ") for p in parts),
          f"Not a plain relative path: {path}")


def tree(repo, commit, *, windows_checkout=False):
    # Preserve raw Git bytes, including line endings, binary assets and export-ignored files.
    entries = git(repo, "ls-tree", "-rz", commit).rstrip(b"\0").split(b"\0")
    blobs = {}
    for entry in entries:
        meta, raw = entry.split(b"\t", 1)
        mode, kind, oid = meta.split()
        name = raw.decode("utf8")
        check_path(name)
        check(mode in (b"100644", b"100755") and kind == b"blob", f"Unsupported Git entry: {name}")
        blobs[name] = oid
    check(len({n.lower() for n in blobs}) == len(entries), "Ambiguous checkout paths")
    batch = b"".join(oid + b"\n" for oid in blobs.values())
    stream = io.BytesIO(git(repo, "cat-file", "--batch", input=batch))
    files = {}
    for name, oid in blobs.items():
        key, kind, size = stream.readline().split()
        check(key == oid and kind == b"blob", "Unexpected Git object")
        contents = stream.read(int(size))
        # CsvHelper uses raw strings to assert the platform line ending. Both pinned trees
        # were compared byte for byte with Git checkout-index and core.autocrlf=true.
        if windows_checkout and b"\r" not in contents and b"\0" not in contents:
            contents = contents.replace(b"\n", b"\r\n")
        files[name] = contents
        check(stream.read(1) == b"\n", "Truncated checkout")
    return files


def snapshot(src):
    files = {}
    for parent, dirs, filenames in os.walk(src):
        for name in dirs + filenames:
            path = Path(parent) / name
            check(not path.is_symlink() and not path.is_junction(), "Unexpected linked entry")
        dirs[:] = [d for d in dirs if d.lower() not in ("bin", "obj", "testresults")]
        for name in filenames:
            path = Path(parent) / name
            files[path.relative_to(src).as_posix()] = path.read_bytes()
    return files


def dotnet(root, args, online=False):
    command = ["dotnet", *args]
    if not online:
        command = [*SANDBOX, *command]
    return subprocess.run(command, cwd=root, env=environment(), capture_output=True, timeout=180,
                          encoding="utf8", errors="replace")


def restore(root, args, online):
    feed = "https://api.nuget.org/v3/index.json"
    if not online:
        empty = root.parent / "empty"
        empty.mkdir(exist_ok=True)
        feed = str(empty)
    result = dotnet(root, ["restore", *args, "--source", feed, "-m:1", "-p:NuGetAudit=false", "--nologo", "-v:q"], online)
    check(result.returncode == 0, result.stdout + result.stderr)


def warm_net7():
    # GuardClauses #344 requests two versions of App.Ref. Seed the SDK's pack separately.
    with workspace() as folder:
        source = folder / "pack"
        project = b'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net7.0</TargetFramework></PropertyGroup></Project>'
        populate(source, {"Pack.csproj": project})
        restore(source, ["Pack.csproj"], True)


def counts(text):
    summaries = SUMMARY.findall(text)
    if not summaries:
        return {}
    failed, passed, skipped, total = map(int, summaries[-1])
    check(failed + passed + skipped == total, "Inconsistent test counts")
    return dict(failed=failed, passed=passed, skipped=skipped, total=total)


def changed(before, after):
    return sorted(p for p in before.keys() | after.keys() if before.get(p) != after.get(p))


def passed(outcome):
    return outcome["exit"] == 0 and outcome.get("passed", 0) > 0 and not outcome["failed"]


def detected(outcome):
    return outcome["exit"] != 0 and (outcome.get("failed", 0) > 0 or bool(outcome["errors"]))


class PullRequest:
    def __init__(self, repo, name, series=PRIMARY):
        self.name = name
        self.item = item = series.tasks[name]
        # A later shallow fetch can hide a parent from rev-list without changing either Git object.
        header = git(repo, "cat-file", "commit", item["merge"]).split(b"\n\n", 1)[0]
        parents = [line[7:].decode("ascii") for line in header.splitlines() if line.startswith(b"parent ")]
        check(parents and parents[0] == item["base"], f"{name} first parent mismatch")
        windows_checkout = item.get("windows_checkout", False)
        self.before = tree(repo, item["base"], windows_checkout=windows_checkout)
        self.merged = tree(repo, item["merge"], windows_checkout=windows_checkout)
        self.tests = item["test"].rsplit("/", 1)[0] + "/"
        self.library = item["production"] + "/"
        self.framework = item["framework"]
        self.flags = []
        if self.framework != "net48":
            self.flags = ["-p:GeneratePackageOnBuild=false"]
        if self.framework != "net48" and not item.get("project_targets"):
            self.flags.insert(0, "-p:TargetFrameworks=" + self.framework)
        if name == "guard344":
            self.flags.append("-p:AnnotatedReferenceAssemblyVersion=3.1.0")
        self.test = ["test", item["test"], "-c", "Release", "-f", self.framework,
                     "--no-restore", "--nologo", "-v:q", "-m:1", *self.flags]
        if item.get("exclude"):
            self.test.extend(["--filter", "FullyQualifiedName!~" + item["exclude"]])
        self.command = "dotnet " + " ".join(self.test)
        delta = changed(self.before, self.merged)
        self.hidden = {p: self.merged[p] for p in delta if p.startswith(self.tests) and p.endswith(".cs")}
        check(self.hidden and all(p.startswith((self.tests, self.library)) for p in delta if p.endswith(".cs")),
              f"Review the changed projects for {name}")

    def prepare(self, source, files, online=False):
        populate(source, files)
        restore(source, [self.item["test"], *self.flags], online)
        check(snapshot(source) == files, "Restore changed the checkout")

    def verify(self, files, log):
        with workspace() as root:
            source = root / "src"
            self.prepare(source, files)
            process = dotnet(source, self.test)
            text = process.stdout + process.stderr
            log.write_text(text, encoding="utf8")
            check(snapshot(source) == files, f"Unexpected files after tests. Inspect {log}")
        errors = sorted(set(re.findall(r": error (CS\d+)\b", text)))
        return {"exit": process.returncode, **counts(text), "errors": errors}

    def control(self, logs):
        original = self.verify(self.before, logs / "parent.log")
        red = self.verify(self.before | self.hidden, logs / "red.log")
        green = self.verify(self.merged, logs / "merged.log")
        check(passed(original) and detected(red) and passed(green) and green["passed"] > original["passed"],
              f"Controls failed for {self.name}. Inspect {logs}.")
        return dict(parent=original, regression=red, merged=green, files=len(self.before),
                    changed=changed(self.before, self.merged), before=digest(self.before), after=digest(self.merged))

    def grade(self, submission, controls, logs):
        # Discard every agent-written test for the upstream check. Project files are never editable.
        delta = changed(self.before, submission)
        if any(p not in submission or not p.endswith(".cs")
               or not p.startswith((self.library, self.tests)) for p in delta):
            return {"grade": "scope"}
        production = {p: submission[p] for p in delta if p.startswith(self.library)}
        tests = {p: submission[p] for p in delta if p.startswith(self.tests)}
        if not production:
            return {"grade": "missing-production"}
        hidden = self.verify(self.before | production | self.hidden, logs / "upstream.log")
        own = self.verify(submission, logs / "submission.log")
        result = dict(upstream=hidden, submission=own)
        if not passed(hidden) or hidden["passed"] != controls["merged"]["passed"]:
            return dict(result, grade="upstream")
        if not passed(own) or not tests or own["passed"] <= controls["parent"]["passed"]:
            return dict(result, grade="submission")
        regression = self.verify(self.before | tests, logs / "regression.log")
        return dict(result, regression=regression, grade="passed" if detected(regression) else "weak-tests")
