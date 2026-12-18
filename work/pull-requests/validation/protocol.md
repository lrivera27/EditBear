# Follow-up protocol

The [first study](../protocol.md) compares the initial main branch, a tool revision and two ways of using it. These follow-ups evaluate changes prompted by the first study. Their sessions are separate and their results will be reported separately. No earlier session is reused.

## Why repeat the comparison

Three problems surfaced during the earlier runs.

- An agent attempted to thread a new argument through ten files. Two contained `#if` directives, so the first tool revision refused a file-wide replacement. The subsequent revision can compare the original and updated code in each configuration, while continuing to refuse invalid edits. Several agents also generated per-file counting loops. The new `--replace-total` preview computes counts across an entire group and requires those totals at apply time.
- A lookup sometimes returned the entry point without the implementation it called. Method names with multiple overloads also forced follow-up reads. The subsequent revision ranks generic type matches and uncommon terms, and supports `inspect File.cs --overloads Method`.
- The CLI flag to ignore the user config still left workstation skills available. Several direct sessions read local style guides. This may change time and token use in either direction. The original measurements keep those reads. The new runs use the same per-process [skill settings](https://developers.openai.com/codex/skills/) in every arm. They disable bundled skills and individual user skill files. The trial skill still comes directly from each measured build.

## Comparison

Keep the initial grading, timing, model, reasoning effort, and session order rules. In these three series the workflows are as follows.

| Workflow | Material given to Codex |
|---|---|
| Direct | Public pre-merge source, task and test command. No EditBear. |
| Release | The same material plus the [first revision](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848) and its skill. This is the Installed build from the first study. |
| Installed | The same setup with the [subsequent revision](https://github.com/lrivera27/EditBear/commit/7f494f5c2d5d62bfcc3085aeaece7783d214b493) and its skill. |
| Prepared | Installed, plus `focus --task` output on the unedited tree. Count the elapsed time and the prompt tokens. |

Record the exact version, flags, hashes, task manifest and order in each plan before sampling. The flags replace workstation-specific skill paths with a placeholder. The comparison of direct and installed Codex on the new PRs is the primary follow-up. The other comparisons are diagnostic. Use all attempts, also report matched successes and resample by whole request using the first study's method. Keep data for errors, refusals and any observed workstation skill commands.

### Eight additional pull requests

Run three rounds with four workflows per request for **96 new sessions**. These requests were reviewed for feasibility and to write the task descriptions. They did not inform the tool's ranking rules. The sample includes new projects and further changes to projects already used. [Tasks](tasks.json), [control runs](controls.json) and [schedule](plan.json) fix the inputs.

| Pull request | Required change | Parent passes | New checks on parent | Merged passes |
|---|---|---:|---:|---:|
| [Noda Time #1928](https://github.com/nodatime/nodatime/pull/1928) | Preserve requested fractional period units across long intervals | 21,652 | 2 failed | 21,655 |
| [CsvHelper #2275](https://github.com/JoshClose/CsvHelper/pull/2275) | Respect nullable defaults after conversion failures | 1,056 | 4 failed | 1,062 |
| [FluentValidation #2372](https://github.com/FluentValidation/FluentValidation/pull/2372) | Distinguish sibling property names from descendants | 877 | 2 failed | 880 |
| [RulesEngine #758](https://github.com/microsoft/RulesEngine/pull/758) | Fix workflow cache collisions and stale parameters | 196 | CS1501 | 200 |
| [Stateless #658](https://github.com/dotnet-state-machine/stateless/pull/658) | Resolve mixed sync and async guards and preserve diagnostics | 432 | 7 failed | 443 |
| [FluentResults #221](https://github.com/altmann/FluentResults/pull/221) | Chain failure checks on an existing result | 225 | CS1061 | 228 |
| [RulesEngine #760](https://github.com/microsoft/RulesEngine/pull/760) | Pass inputs correctly between workflows with global parameters | 188 | 5 failed | 196 |
| [Noda Time #1930](https://github.com/nodatime/nodatime/pull/1930) | Correct early arithmetic Persian leap years and year starts | 22,987 | 8 failed | 22,995 |

Each request uses one test target and the full test project. The counts omit one upstream skip in FluentValidation. For both Noda Time PRs, restore with the projects' own frameworks and test on .NET 10. Forcing a shared target on the helper library prevented the original project from building.

CsvHelper embeds multiline C# strings in two pre-existing tests that compare them with the writer's Windows line endings. The raw LF Git blobs caused both tests to fail on both revisions, independent of the PR. For this request only, use a Windows checkout with CRLF for LF text files. We compared all 773 original files and all 774 merged files to Git's own `checkout-index` with `core.autocrlf=true`. Every byte matched. The controls, prompts, all four arms and independent checks use the same checkout policy, with no tests excluded.

As in the original study, timing includes the requested test run. Large suites can dominate elapsed time. Interpret the ratio of summed times alongside the per-request results. For sensitivity, show paired comparisons after dropping complete task-round blocks affected by CLI reconnect notices or workstation skill commands.

### Repeat the original requests

Use [the same eight issue descriptions](../repeat/tasks.json) and [unchanged test controls](../repeat/controls.json). Run one [balanced round](../repeat/plan.json) across all four workflows for **32 new sessions**. This check includes the original GuardClauses description with its ambiguity. Because these requests informed development, keep them outside the independent eight-PR comparison. One observation per workflow on each PR gives limited precision. Comparison with the earlier series cannot isolate the effect of guide availability from service variation or time of day.

### Clarify GuardClauses #344

The [PR description](https://github.com/ardalis/GuardClauses/pull/344) distinguishes guard failures from invalid arguments to a guard, giving inverted numeric ranges as an example. The [merged tests](https://github.com/ardalis/GuardClauses/pull/344/files) expect the caller's exception for nonpositive string-length limits and reversed string-length bounds. Several agents passed their own tests while failing those upstream checks.

Append the following two sentences to [the earlier issue](../clarified/tasks.json) for every workflow.

> For string length guards, use the supplied exception also for nonpositive minimum or maximum length and for reversed string-length bounds. Keep the original argument exception for reversed numeric ranges.

Run five rounds on that one request across all four workflows for **20 new sessions**. Keep the [original source and checks](../clarified/controls.json), the [fixed schedule](../clarified/plan.json) and every result. The clarification uses information from the upstream tests. It is a diagnostic of whether clearer requirements help reproduce the requested behavior. It does not replace the original scores or establish an effect transferable to other tasks. No task-level uncertainty interval can be estimated from one PR.
