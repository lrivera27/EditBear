"""Reproduce the read-only Noda Time searches against two managed or two native builds."""

import argparse
from pathlib import Path
import re
import subprocess
import time

from pr_sessions import read
from pr_workspace import PullRequest, Series, changed, check, snapshot
from verify import digest, environment, populate, workspace


def invoke(program, source, request, args, success):
    cmd = ["dotnet", program] if program.suffix.lower() == ".dll" else [program]
    start = time.perf_counter_ns()
    result = subprocess.run([*cmd, *args], input=request.encode("utf8"), cwd=source,
                            env=environment(), capture_output=True, timeout=30)
    ms = (time.perf_counter_ns() - start) / 1e6
    output = result.stdout.decode("utf8").replace("\r\n", "\n")
    error = result.stderr.decode("utf8")
    check(result.returncode == (0 if success else 1), "Unexpected status: " + error[:250])
    check(bool(output) == success, "Unexpected search output")
    print("prior" if not success else "shipping", *args, f"{ms:.1f} ms", len(output), "characters")
    return output, error


def compare(pr, source, prior, shipping):
    args = ["focus", "--task"]
    issue = pr.item["request"]
    _, error = invoke(prior, source, issue, args, False)
    check("Unsupported encoding" in error and "Era.cs" in error, "Expected the previous search to stop")
    check(snapshot(source) == pr.before, "Old search changed the checkout")
    output, warning = invoke(shipping, source, issue, args, True)
    check("Skipped" in warning and "Era.cs" in warning, "Expected a warning for Era.cs")
    check(snapshot(source) == pr.before, "New search changed the checkout")
    paths = {path.replace("\\", "/") for path in re.findall(r"(?m)^(\S+\.cs):\d+", output)}
    modified = paths.intersection(changed(pr.before, pr.merged))
    for root in (pr.library, pr.tests):
        check(any(path.startswith(root) for path in modified), f"No changed file under {root}")
    print("Found", *sorted(modified))

    if pr.name == "noda1928":
        path = "src/NodaTime.Test/PeriodTest.cs"
        args = ["inspect", path, "Between*"]
        _, error = invoke(prior, source, "", args, False)
        check("Between*" in error and snapshot(source) == pr.before, "Unexpected original lookup")
        output, _ = invoke(shipping, source, "", args, True)
        methods = re.findall(r"\bvoid\s+(Between\w+)", pr.before[path].decode("utf-8-sig"))
        actual = re.findall(r"(?m)^L\d+ PeriodTest\.(Between\w+)\(", output)
        check(len(methods) == 41 and actual == methods, "Different declarations")
        check(snapshot(source) == pr.before, "Lookup changed the checkout")
        print("Verified", len(actual), "declarations in source order")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo", type=Path, required=True, help="Bare store for validation or confirmation")
    parser.add_argument("--prior", type=Path, required=True, help="Managed or native 7f494f5")
    parser.add_argument("--shipping", type=Path, required=True, help="Matching build of the shipping revision")
    args = parser.parse_args()
    prior = args.prior.resolve(strict=True)
    shipping = args.shipping.resolve(strict=True)
    check(prior.suffix == shipping.suffix, "Use the same build type")
    series = Series("validation")
    controls = read(series.path / "controls.json")
    for name in ("noda1928", "noda1930"):
        pr = PullRequest(args.repo, name, series)
        ctl = controls[name]
        check(ctl["before"] == digest(pr.before) and ctl["after"] == digest(pr.merged), "Unexpected PR trees")
        print(name)
        with workspace() as root:
            source = root / "src"
            populate(source, pr.before)
            compare(pr, source, prior, shipping)


if __name__ == "__main__":
    main()
