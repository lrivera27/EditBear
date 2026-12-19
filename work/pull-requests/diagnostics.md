# Repeat runs and the exception requirement

The [protocol](validation/protocol.md) set aside two follow-ups on the original tasks to check possible explanations for the [first study](first-study.md). These results are separate from the [eight additional PRs](validation/README.md). Each session started fresh with the same model settings, a new copy of the source and the same upstream tests as before. We disabled workstation skills for all four workflows. No commands in these runs referenced those skills.

## Repeating the same eight requests

One round with [the original descriptions](repeat/tasks.json) gave the same pass rate in every workflow. Each missed four out of 957 upstream tests on [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344). All other submissions passed. The installed [second revision](https://github.com/lrivera27/EditBear/commit/7f494f5c2d5d62bfcc3085aeaece7783d214b493) required 14.1% more time and 31.0% more tokens than direct coding.

| Workflow | Passed | Seconds | Total tokens | CLI tool calls |
|---|---:|---:|---:|---:|
| Direct Codex | 7/8 | 373.256 | 773,562 | 48 |
| First revision | 7/8 | 428.783 | 961,956 | 56 |
| Second revision installed | 7/8 | 425.912 | 1,013,740 | 59 |
| Second revision with prepared excerpts | 7/8 | 398.400 | 827,337 | 46 |

The installed workflow used more tokens than direct in all eight pairs. Four pairs had more tool calls. Those four accounted for 222,169 of the 240,178 extra tokens. Replaying cached input with each tool call adds to reported tokens. The count alone cannot distinguish a difficult solution from unnecessary work.

Two limitations were visible in the commands. On [Serilog #2247](https://github.com/serilog/serilog/pull/2247) both workflows using the second revision tried a compiler-checked edit in a project using nine conditional symbols. Checking all combinations would require up to 512 configurations. The tool limits this to 16 and refused. On [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) the prepared agent hit unresolved xUnit references. The multi-target .NET Framework project falls outside the [supported restore formats](../../design.md#editing-a-restored-test-project). All three agents recovered with patches. The totals include those attempts.

The first study and this repeat ran at different times with different tool versions. Individual solutions varied. This one round cannot attribute a difference to the change in workstation skill settings.

[All repeat measurements](repeat/measurements.md) · [Session rows](repeat/sessions.csv) · [Action intervals](repeat/events.jsonl) · [Submissions](repeat/submissions.jsonl)

## Clarifying GuardClauses #344

The [original task](repeat/tasks.json) asked Codex to preserve validation of guard arguments. The PR distinguished invalid numeric ranges from ordinary guard failures. Its [tests](https://github.com/ardalis/GuardClauses/pull/344/files) also require the supplied exception when a string-length limit is nonpositive or the string-length bounds are reversed. The agents did not infer this distinction.

Across the first study and repeat, **0 of 24 attempts** passed on this PR. We appended [two sentences](validation/protocol.md#clarify-guardclauses-344) to the task in every workflow. All **20 of 20** fresh attempts then passed. Their new tests failed to compile on the unmodified parent because the API was missing. We also ran all 957 upstream tests on each implementation independently of the submitted tests.

| Workflow | Passed | Seconds | Total tokens | CLI tool calls | Conditional refusals |
|---|---:|---:|---:|---:|---:|
| Direct Codex | 5/5 | 425.599 | 1,094,221 | 57 | 0 |
| First revision | 5/5 | 617.941 | 1,749,826 | 84 | 9 |
| Second revision installed | 5/5 | 522.871 | 1,629,476 | 78 | 0 |
| Second revision with prepared excerpts | 5/5 | 447.222 | 1,143,249 | 55 | 0 |

The new conditional check removed the nine observed conditional refusals on the first revision. It still detected invalid edits such as an unqualified `Exception` in a file without `using System`. The installed workflow used 15.4% less time and 6.9% fewer tokens than the first revision. Preparing excerpts saved a further 14.5% in time and 29.8% in tokens. Relative to direct editing, even the prepared workflow took 5.1% longer and used 4.5% more tokens.

The clarification came from the upstream checks. It helps explain a reproducible failure on one PR. It cannot establish an effect on other requests. Neither this clarification nor any later run replaces a previous failure.

[All clarified measurements](clarified/measurements.md) · [Session rows](clarified/sessions.csv) · [Action intervals](clarified/events.jsonl) · [Submissions](clarified/submissions.jsonl) · [Compare two commands in isolation](guard-replay.md)
