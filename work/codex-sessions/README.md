# What EditBear saved in actual Codex sessions

**The 100× claim did not hold.** On the same eight tickets, Codex with EditBear finished in **20.1% less time** and used **25.0% fewer total tokens** than direct Codex. EditBear won 17 of 24 comparisons on time and 16 on tokens. The best time ratio in any one pair was 2.81×. The best token ratio was 2.78×.

The study used 72 independent sessions on Windows. Each workflow ran each ticket three times. The task descriptions and starting sources matched across workflows. Direct Codex could patch or script freely. The other workflows received the corresponding release DLL and its installed skill. All 48 assisted sessions invoked the CLI and reported verified writes.

These are real model turns on **synthetic .NET projects**. The tasks include a reimplementation of an actual EditBear search change, two bug fixes and five refactors of varying size. The study does not measure performance on production repositories. The [protocol](protocol.md) and [grader](../../eng/codex_trials/verify.py) were [committed before the scored runs](https://github.com/lrivera27/EditBear/commit/296776e7fcdf9b2baf0e09b68b4e47bfb5a3facc).

## Whole-session totals

The timer includes startup, model work, tools, retries, the requested build and the final answer. Token totals include cached input, uncached input and generated output. The independent grader ran after the timer. All 72 submissions passed the original checks. [The additional search check](#what-the-checks-caught) found a defect the original probes missed.

| Workflow | Original checks | Full session time | Total tokens | Cached input | Uncached input | Output | Shell calls | Patch calls |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Direct | 24/24 | 588.800 s | 1,413,050 | 1,290,491 | 108,872 | 13,687 | 88 | 8 |
| Previous EditBear | 24/24 | 791.948 s | 2,422,957 | 2,264,961 | 140,889 | 17,107 | 161 | 6 |
| New EditBear | 24/24 | 470.172 s | 1,060,202 | 957,600 | 92,459 | 10,143 | 61 | 4 |

The new build used **40.6% less time and 56.2% fewer tokens** than the previous EditBear. It used 15.1% less uncached input and 25.9% less generated output than direct Codex. These usage counts do not measure the cost of a subscription or API bill.

The earlier [single-file CLI benchmark](../batch-results.md) saved repeated parsing and thousands of characters of explicit arguments. Here, agents could write short scripts. A 100× result across the 24 new sessions would require an average of **0.245 seconds and 589 tokens per ticket**. With the new build, even the first shell or patch action started an average of 5.35 seconds after launch. The smallest complete turn with the new tool used 22,762 tokens. This comparison measures this setup and does not set a lower bound on other agent designs.

## Which tasks benefited?

![Median seconds and total tokens by ticket for direct Codex and Codex with the new EditBear](medians.svg)

Each row shows medians of three full turns for the direct and new workflows. Each win compares the new build with direct editing on the same ticket in the same round. The totals above sum all attempts, so their ratios differ from the ratios of medians.

| Ticket | Direct time | New time | Direct tokens | New tokens | Time wins | Token wins |
|---|---:|---:|---:|---:|---:|---:|
| Caller cancellation | 24.312 s | 11.856 s | 58,811 | 22,874 | 3/3 | 3/3 |
| Label options | 30.258 s | 12.151 s | 63,317 | 22,814 | 3/3 | 3/3 |
| Customs mapping | 23.890 s | 19.880 s | 58,170 | 46,942 | 3/3 | 2/3 |
| API rename | 22.277 s | 14.763 s | 58,507 | 34,380 | 3/3 | 3/3 |
| Invoice rounding | 21.836 s | 27.465 s | 56,607 | 60,328 | 1/3 | 1/3 |
| VB retries | 18.693 s | 20.061 s | 45,320 | 58,950 | 1/3 | 0/3 |
| Exclude tests | 31.801 s | 33.292 s | 59,785 | 62,673 | 0/3 | 1/3 |
| Tenant clocks | 25.639 s | 11.930 s | 62,051 | 22,990 | 3/3 | 3/3 |

The four smaller project refactors were faster in all 12 pairs and used fewer tokens in 11. The new CLI can pass an existing cancellation token through multiple layers in one command. It can also locate both directions of a DTO mapping and preserve existing computations. The 56-file clock migration exercised the same parameter forwarding at a larger scale.

Direct Codex had lower medians on invoice rounding, VB retry logic and the search feature. Four of the six bug fixes using the new CLI first tried to edit an overloaded method without specifying the parameter types. The search change also prompted partial edits that failed compiler checks. All retries count. In a [separate follow-up](guidance/README.md) on those three tasks, revised instructions eliminated the observed tool failures. Direct editing still took slightly less time and used fewer tokens. The shipped skill includes that revision. The eight-ticket results above use the instructions at `7031d96`.

## One ticket from start to finish

Take the first three [events](events.jsonl), `cancellation-1-*`. A shipment lookup always passed `CancellationToken.None` to the carrier. The ticket asked Codex to pass the caller's existing token through the interfaces, cache and fallback path. All three solutions changed seven files and produced **byte-identical sources and assemblies**.

| Workflow | Shell calls | Build finished at | Session ended at | Total tokens |
|---|---:|---:|---:|---:|
| Direct | 4 | 21.154 s | 24.558 s | 60,403 |
| Previous EditBear | 7 | 25.785 s | 28.961 s | 102,164 |
| New EditBear | 1 | 8.045 s | 11.856 s | 22,782 |

Direct Codex used three calls to locate and inspect the affected code. Its fourth used a PowerShell replacement script and built the result. With the previous CLI, Codex read the code and help, previewed two replacement lists, applied the second list and built the result.

With the new CLI, Codex issued the following shell call, formatted here for readability.

~~~powershell
dotnet '../tool/EditBear.dll' --summary change-signature 'RemoteTracking.FindAsync(string)' --thread cancellationToken --from CancellationToken.None --apply
if ($LASTEXITCODE -eq 0) {
    dotnet build -c Release --no-restore --nologo -v:q
}
~~~

EditBear itself reported 295 ms for the change. Comparing the complete sessions includes the model's work to choose a command, run the build and explain the result. Most of the time saved came from doing the work in fewer steps.

As a local control, I also ran five rounds of preview and apply with an explicit, precomputed list of replacements for this ticket. Both CLIs got identical arguments and produced the same seven files. Median time was 554 ms on the previous managed build and 555 ms on the new one. Native builds took 229 ms each. Letting `--thread` discover the changes took 665 ms managed and 247 ms native. This extra compiler work let Codex avoid discovering and spelling out every replacement itself. These isolated CLI times are separate from the session totals.

## What the checks caught

Every scored attempt produced an observed successful Release build and a DLL matching the hash from an independent clean rebuild. The grader checked the changed paths, untouched files and original line comments, then ran hidden behavior checks. For the invoice task it also ran the submitted tests against faulty rounding implementations and required detection of all three defects.

Reviewing the submitted implementations exposed a missing case. The reference implementation treats a directory named `tests` as a test directory even when it has a single ordinary project file. When the directory name does not indicate tests, it keeps directories containing both test and production projects. The prompt mentions both rules without an example of which takes priority. The [extra check](../../eng/codex_trials/report.py) adds `tests/Billing.csproj` and queries that directory. It passed on the reference and seven of nine search submissions. Two submissions returned a file that should have been skipped, `exclusions-3-prior` and `exclusions-3-candidate`.

Counting this extra check gives **24/24 direct, 23/24 previous and 23/24 new**. These are failures in the solutions Codex wrote for the benchmark. The totals above retain all attempts. Restricting the comparison to the **23 pairs** where both direct and new passed every check gives **555.772 vs 436.880 seconds** and **1,342,052 vs 997,529 tokens**. That saves 21.4% of time and 25.7% of tokens. The narrower result depends on a check added after seeing the solutions.

## Variation across runs

All three rounds favored the new build in aggregate. Without the generated clock migration, the 21 remaining pairs saved **15.5% of time and 19.3% of tokens**. The tasks were selected for specific maintenance scenarios. The pilot cancellation task informed the implementation, and three repeats cannot predict a particular application's results.

| Round | Direct time | EditBear time | Time saved | Direct tokens | EditBear tokens | Tokens saved |
|---|---:|---:|---:|---:|---:|---:|
| 1 | 197.994 s | 153.765 s | 22.3% | 488,773 | 330,485 | 32.4% |
| 2 | 197.538 s | 169.512 s | 14.2% | 468,100 | 397,706 | 15.0% |
| 3 | 193.268 s | 146.895 s | 24.0% | 456,177 | 332,011 | 27.2% |

## Comparison with the previous release

These medians compare the two assisted workflows. Both include their own skill text. Changes to the software and guidance were measured together. The baseline is [14e40da](https://github.com/lrivera27/EditBear/commit/14e40da330185abb8a08af7714d0b94a9a279cbd) and the new build is [7031d96](https://github.com/lrivera27/EditBear/commit/7031d9684c2ce03cf1dadbe3ad402777aee1b79f).

| Ticket | Previous time | Previous tokens | New time | New tokens |
|---|---:|---:|---:|---:|
| Caller cancellation | 30.722 s | 102,164 | 11.856 s | 22,874 |
| Label options | 22.790 s | 73,349 | 12.151 s | 22,814 |
| Customs mapping | 32.578 s | 99,948 | 19.880 s | 46,942 |
| API rename | 19.696 s | 58,994 | 14.763 s | 34,380 |
| Invoice rounding | 43.778 s | 123,701 | 27.465 s | 60,328 |
| VB retries | 24.514 s | 83,227 | 20.061 s | 58,950 |
| Exclude tests | 43.789 s | 130,659 | 33.292 s | 62,673 |
| Tenant clocks | 42.619 s | 142,759 | 11.930 s | 22,990 |

## Inspect or reproduce the evidence

- [Protocol and task definitions](protocol.md) · [Per-session CSV](sessions.csv) · [Redacted event records](events.jsonl) · [Submitted source changes](solutions.json) · [Frozen schedule](plan.json)
- [Runner](../../eng/codex_trials/run.py) · [Fixtures and probes](../../eng/codex_trials/tickets.py) · [Independent verification](../../eng/codex_trials/verify.py) · [Report checker](../../eng/codex_trials/report.py)

Use a full clone. The public source ZIP contains the offline CLI and skill only. From the clone root, these commands summarize the evidence and show one of the submitted patches without calling a model. Python 3.10 or newer is sufficient.

~~~powershell
python eng/codex_trials/report.py work/codex-sessions
python eng/codex_trials/report.py work/codex-sessions --diff cancellation-1-candidate
~~~

To run the hidden tests again, use a .NET 10 SDK and a local Codex CLI that supports `codex sandbox`. This executes submitted source in disposable workspaces. Review the saved code first. Identical solutions for the same ticket share one check. Use `--same-build` instead of `--recheck` to require the original DLL hashes with the same compiler and SDK.

~~~powershell
python eng/codex_trials/report.py work/codex-sessions --recheck
python eng/codex_trials/report.py work/codex-sessions --audit-search
~~~

The second command lists any search submissions that fail the additional directory check, then reports matched pairs that passed everything. It leaves the original results unchanged.

### Run new Codex sessions

This part uses a signed-in Codex CLI and consumes model usage. The original run used Windows, Codex CLI 0.178.0-alpha.5, GPT-6.3 Astra at low reasoning effort, Windows PowerShell 5.1, Python 3.14.5 and .NET SDK 10.0.102. A different model, host, CLI configuration, system instructions or cache state can change the results. Use the exact versions below for the two builds.

~~~powershell
$dir = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
foreach ($revision in '14e40da', '7031d96') {
    git -c core.autocrlf=false archive --format=zip --output="$dir/$revision.zip" $revision
    if ($LASTEXITCODE -ne 0) { throw 'Export failed' }
    Expand-Archive -LiteralPath "$dir/$revision.zip" -DestinationPath "$dir/$revision"
    dotnet build "$dir/$revision/EditBear.csproj" -c Release -p:RestorePackagesPath="$dir/cache-$revision"
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
}
$prior = "$dir/14e40da/bin/Release/net10.0/EditBear.dll"
$new = "$dir/7031d96/bin/Release/net10.0/EditBear.dll"
python eng/codex_trials/run.py --check
if ($LASTEXITCODE -ne 0) { throw 'Fixture checks failed' }
python eng/codex_trials/run.py --candidate $new --prior $prior --rounds 3 --out "$dir/private"
if ($LASTEXITCODE -ne 0) { throw 'Review the private run log' }
python eng/codex_trials/report.py "$dir/review" --export-from "$dir/private"
~~~

On the same Windows SDK, you can stop after setting the DLL paths and verify the original builds and prompts locally. This command reconstructs all 24 prompt variants and compares their fingerprints without making new model calls.

~~~powershell
python eng/codex_trials/report.py work/codex-sessions --prior $prior --candidate $new
~~~

For one smaller pair, omit `--prior $prior` and pass `--tasks cancellation --rounds 1` instead of `--rounds 3`. Use a new output path for a new study. To continue an interrupted plan use the same arguments with `--resume`. Keep raw logs private. Review generated evidence before sharing it.

### Reading the files

The name of each record combines the ticket, round and workflow. The CSV includes full elapsed milliseconds, the first observed command or patch start, the last successful build command's completion, and token counts. The timeline records completed shell and patch events in milliseconds since launch. Shell failures count nonzero exits. A compound shell command can mask an earlier failure. A CLI invocation may have requested help only. Verified writes count what EditBear reported, which can include the same file more than once.

The redacted events preserve the CLI's usage object, elapsed nanoseconds and SHA-256 fingerprints of the session identifier, raw events, prompts, before and after file trees and built assemblies. File hashes in each change list address the UTF-8 text in `solutions.json`. The audit script checks the schedule, recomputes the source digests, reconciles token counts and compares the CSV to the event records. Fingerprints connect these results to the original local files. They do not independently authenticate a model provider or establish an API bill.
