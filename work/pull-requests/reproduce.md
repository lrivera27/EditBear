# Reproduce the pull request comparison

The [session protocol](protocol.md) explains the original experiment. The [follow-up protocol](validation/protocol.md) covers the second version and the clarified GuardClauses request. The [16-PR protocol](confirmation/protocol.md) covers the intended final build. A [further comparison](guidance/protocol.md) tests a skill change prompted by rejected edits. The files below are in the development repository. The portable source ZIP excludes all experiments.

## Check the numbers locally

Run these commands from a full checkout. The audit and tables use the Python standard library. They need no model calls, network access or .NET build. We used Python 3.14. On Windows use UTF-8 output.

~~~powershell
$env:PYTHONUTF8 = '1'
$scripts = 'eng/codex_trials'
foreach ($set in 'primary','validation','repeat','clarified','confirmation','guidance') {
    python -B "$scripts/pr_report.py" --series $set
    if ($LASTEXITCODE -ne 0) { throw "Audit failed for $set" }
    python -B "$scripts/pr_metrics.py" --series $set --check
    if ($LASTEXITCODE -ne 0) { throw "Tables differ for $set" }
}
python -B "$scripts/pr_chart.py" --series primary --check
python -B "$scripts/pr_chart.py" --series validation --check
python -B "$scripts/pr_chart.py" --series confirmation --check
python -B "$scripts/pr_chart.py" --series guidance --check
python -B "$scripts/pr_refusals.py" --series confirmation
python -B "$scripts/pr_refusals.py" --series guidance
~~~

Each series has its own directory. The primary series is in this folder. The others are under `validation`, `repeat`, `clarified`, `confirmation` and `guidance`. Each series uses its own session IDs. For the exact build pair see the commands below.

| File | What you can verify |
|---|---|
| `tasks.json` | Public repository, PR, parent and merge commits, issue text, test command inputs |
| `controls.json` | Original tests, upstream regressions on the original code, merged results and tree hashes |
| `plan.json` | Session order, model, CLI flags, versions and hashes of each managed build and skill |
| `sessions.csv` | Per-turn time, token accounting, action counts, test counts and grade |
| `events.jsonl` | One de-identified summary per attempt, including action intervals, token components, test outcomes and SHA-256 hashes |
| `submissions.jsonl` | Changed lines for each distinct submission, keyed by the patch hash |
| `refusals.csv` | In the last two rounds, recognized rejected edit commands by session, action number and diagnostic |
| `measurements.md` | Generated totals, comparisons, uncertainty intervals, timing components, ranges and failures |

To apply a change, split the parent file into byte lines keeping the terminators. Each entry replaces the zero-based half-open line interval `[start, end)` with the supplied UTF-8 text. Apply the intervals in original line order. The [report script](../../eng/codex_trials/pr_report.py) checks the digest of the resulting tree. Its `--diff` option displays a conventional unified diff.

[The rejection audit](../../eng/codex_trials/pr_refusals.py) checks each recorded position against an EditBear action and prints totals. Re-extracting those labels requires the private output. The private event streams contain shell commands, source excerpts and local paths. The public evidence omits those streams, account identifiers and raw session IDs. A session fingerprint is the SHA-256 hash of the CLI thread ID. Token counts come from the CLI's single completed turn. They include cached input. The evidence lets readers reproduce arithmetic, inspect submissions and repeat grading. It cannot independently authenticate a provider's accounting or reproduce the exact timing of a live service.

## Rebuild and independently grade solutions

Use a disposable Windows development environment. The test projects and source are from public repositories and the submissions were written by a model. Review code before building it. Replaying the original setup uses Git, the Codex CLI for its Windows sandbox, the .NET 10 SDK, the selected test runtimes and the .NET Framework developer tools for the net48 targets. The original machine ran .NET SDK 10.0.102, included .NET 8, 9 and 10 runtimes and used the Windows PowerShell 5.1 shell inside Codex. Network access is required to fetch the pinned public commits and warm a separate NuGet cache. No model is called for this step.

~~~powershell
$set = 'primary'  # Also run independently with validation, repeat, clarified, confirmation and guidance
$scratch = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$store = Join-Path $scratch 'public.git'
$packages = Join-Path $scratch 'packages'
$controls = Join-Path $scratch 'controls'
$common = @('--series', $set, '--repo', $store, '--packages', $packages, '--controls', $controls)
python -B "$scripts/pr_sessions.py" --prepare @common
if ($LASTEXITCODE -ne 0) { throw 'A control failed' }
python -B "$scripts/pr_report.py" --series $set --repo $store --recheck $packages
~~~

The second command reconstructs every submission from the public Git objects, checks the tree hashes and reruns each distinct solution in a fresh workspace. It compares the complete grade including regression failures and compiler error codes. Offline tests use an empty package feed. An independent run can take hours. Test platform, operating system, compiler version and timing-sensitive tests may affect reproducibility.

With the primary Git store, inspect a single solution without building it.

~~~powershell
python -B "$scripts/pr_report.py" --repo $store --diff fluent215-1-direct
~~~

## Recreate the CLI inputs

The following builds use the source archives at the measured commits. Avoid line ending conversion when extracting them. Use the original SDK for exact artifact hashes. Each directory contains the managed build, its dependencies and the skill. The trial runner copies that output into an isolated sibling of each assisted workspace. In the follow-ups, the runner adds [per-skill configuration](https://developers.openai.com/codex/skills/) for that invocation. It disables the bundled skills and local `SKILL.md` files discovered one level below the two user skill directories. Published flags use a placeholder for those local paths. The skill under test still comes from the pinned build.

~~~powershell
function Build-TrialEditBear([string]$Revision, [string]$Name) {
    $dest = Join-Path $scratch $Name
    git -c core.autocrlf=false archive --format=zip -o "$dest.zip" $Revision
    if ($LASTEXITCODE -ne 0) { throw "Archive failed for $Revision" }
    Expand-Archive -LiteralPath "$dest.zip" -DestinationPath $dest
    dotnet build "$dest/EditBear.csproj" -c Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $Revision" }
    return Join-Path $dest 'bin/Release/net10.0/EditBear.dll'
}
$starting = Build-TrialEditBear 47d4fd8 starting
$first = Build-TrialEditBear 220fdc5 first
$second = Build-TrialEditBear 7f494f5c2 second
$short = Build-TrialEditBear 4f34b75ea short
$shipping = Build-TrialEditBear a19ce9dce shipping
$builds = @('--release', $starting, '--candidate', $first)
if ($set -ne 'primary') {
    $builds = @('--release', $first, '--candidate', $second)
}
if ($set -eq 'confirmation') {
    $builds = @('--release', $second, '--candidate', $short)
}
if ($set -eq 'guidance') {
    $builds = @('--release', $short, '--candidate', $shipping)
}
python -B "$scripts/pr_report.py" --series $set --repo $store @builds
~~~

This verifies the two builds, regenerates the prompts from the issue descriptions and skills, regenerates the prepared excerpts from the parent source, and checks all prompt digests. To check the GuardClauses edit commands in isolation, use the primary store and package cache.

~~~powershell
python -B "$scripts/pr_retries.py" --repo $store --packages $packages --first $first --final $second
~~~

The isolated check expands the original replacement loops without executing a recorded shell command. It checks the byte-identical intermediate result, refusal of an invalid batch, one launch versus ten, and an equivalent grouped preview and apply using `--replace-total`. It reports separate elapsed times and verifies that both paths produce the same intermediate tree. These are editor timings. The rest of the implementation and its tests still require work.

To check the two searches that failed on Noda Time, use the validation, confirmation or guidance Git store. The [search script](../../eng/codex_trials/pr_search.py) checks the source hashes, replays both task lookups, verifies the unsupported file warning and compares every returned method name with the source. It checks the complete working tree after each command. To repeat with Windows native builds, pass the corresponding executables for both flags.

~~~powershell
python -B "$scripts/pr_search.py" --repo $store --prior $second --shipping $short
~~~

## Collect new sessions

This last step sends public source context to the model and consumes real Codex usage. Use only the supplied public tasks. It needs an authenticated Codex CLI with access to the model and flags in the plan. Keep the raw output outside the repository. Start with the matching `$common`, `$builds` and prepared controls from above.

~~~powershell
$raw = Join-Path $scratch 'raw'
$review = Join-Path $scratch 'review'
python -B "$scripts/pr_sessions.py" @common @builds --out $raw
if ($LASTEXITCODE -ne 0) { throw 'Inspect the private logs before resuming' }
python -B "$scripts/pr_report.py" --series $set --repo $store @builds --export $raw --directory $review
if ($LASTEXITCODE -ne 0) { throw 'Export failed' }
if ($set -in 'confirmation','guidance') {
    python -B "$scripts/pr_refusals.py" --series $set --raw $raw --directory $review
}
~~~

After an interrupted run, review the private logs and add `--resume` to the same collection command. Completed turns are never repeated for a grading failure. A new run will produce different session IDs, patches, times and token counts. Exporting against a published plan requires matching the original build hashes, flags, tool versions and schedule.
