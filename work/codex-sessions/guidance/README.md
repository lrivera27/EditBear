# Retest of the three harder tasks

**The revised skill reduced time by 16.6% and tokens by 20.3% compared with the initial skill.** Direct Codex remained slightly ahead. Using the revision took 3.3% more time and 3.1% more tokens than direct editing.

This was a separate 27-session follow-up. We chose invoice rounding, VB retry behavior and the search feature after seeing errors in the [eight-ticket experiment](../README.md). Each workflow ran each ticket three times in fresh Codex sessions with the same model, settings, sources, prompts for the task and independent checks. The [plan](protocol.md) was committed before these 27 runs. These results do not replace or extend the main sample.

The initial skill is from [7031d96](https://github.com/lrivera27/EditBear/commit/7031d9684c2ce03cf1dadbe3ad402777aee1b79f). The [revision](https://github.com/lrivera27/EditBear/commit/e8ec9d5e9b5b7ff8fcfbd912e147ee80d99f5ce1) shows how to specify parameter types on overloaded C# and VB methods. It also recommends an ordinary patch for custom logic and tests when a partial edit would break the build. The CLI source stayed the same.

## Decision

| Workflow | Original checks | Full session time | Total tokens | Cached input | Uncached input | Output | Shell calls | Patch calls |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Direct | 9/9 | 226.174 s | 518,018 | 479,700 | 33,129 | 5,189 | 31 | 5 |
| Initial skill | 9/9 | 280.204 s | 669,372 | 614,654 | 48,239 | 6,479 | 42 | 7 |
| Revised skill | 9/9 | 233.619 s | 533,818 | 489,888 | 38,578 | 5,352 | 29 | 7 |

The revision met all four conditions for keeping it. All nine submissions still passed the original checks. Failed shell or patch operations fell from five to zero. Time and token totals both fell. The revision beat the initial skill in seven of nine pairs on time and seven on tokens.

All 18 assisted sessions invoked EditBear. The initial skill led to verified writes in all nine sessions. With the revision, seven reported verified writes. Two search sessions consulted the CLI and then used ordinary patches. Both count in the revised results.

## Direct comparison

These are medians for direct editing and the revised skill. Wins count paired improvements for the revision on the same task and round.

| Ticket | Direct time | Revised time | Direct tokens | Revised tokens | Time wins | Token wins |
|---|---:|---:|---:|---:|---:|---:|
| Invoice rounding | 25.095 s | 24.538 s | 56,516 | 59,487 | 2/3 | 1/3 |
| VB retries | 18.183 s | 19.617 s | 45,002 | 46,851 | 2/3 | 1/3 |
| Exclude tests | 32.544 s | 34.856 s | 71,119 | 75,362 | 0/3 | 1/3 |

The [additional directory check](../README.md#what-the-checks-caught) found one missed case in `exclusions-2-direct`. Including the new check yields 8/9 passing submissions for direct Codex and 9/9 for each skill. Across the eight pairs where both direct and revised passed, direct took 194.908 seconds and 447,071 tokens. The revision took 197.058 seconds and 456,784 tokens. The extra check was added after reviewing submissions. All reported totals above include that attempt.

## Evidence and reproduction

[Session table](sessions.csv) · [Redacted events](events.jsonl) · [Submitted changes](solutions.json) · [Schedule and hashes](plan.json) · [Protocol](protocol.md)

The [instructions for the main study](../README.md#inspect-or-reproduce-the-evidence) cover the dependencies and how to run the checks locally. Run these from the repository root. Only the second and third commands execute saved code.

~~~powershell
python eng/codex_trials/report.py work/codex-sessions/guidance
python eng/codex_trials/report.py work/codex-sessions/guidance --recheck
python eng/codex_trials/report.py work/codex-sessions/guidance --audit-search
~~~

To repeat the model turns, follow the [new session instructions](../README.md#run-new-codex-sessions) with a fresh directory. Use `7031d96` and `e8ec9d5` in the build loop, then run the following commands. The run consumes model usage. To check only the saved builds and prompts on the same platform, set both DLL paths and run `python eng/codex_trials/report.py work/codex-sessions/guidance --prior $prior --candidate $new`.

~~~powershell
$prior = "$dir/7031d96/bin/Release/net10.0/EditBear.dll"
$new = "$dir/e8ec9d5/bin/Release/net10.0/EditBear.dll"
python eng/codex_trials/run.py --tasks billing retry exclusions --prior $prior --candidate $new --rounds 3 --out "$dir/private"
if ($LASTEXITCODE -ne 0) { throw 'Review the private run log' }
python eng/codex_trials/report.py "$dir/review" --export-from "$dir/private"
~~~
