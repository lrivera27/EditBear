# Development runs

Before the [scored study](protocol.md), we used three different merged pull requests to find expensive steps. Each cell below covers one fresh Codex session per request. We varied the tool while developing it. These 15 exploratory sessions do not count toward the 160-session schedule.

| Workflow | Total seconds | Total tokens | Shell and patch actions | Passed |
|---|---:|---:|---:|---:|
| Direct Codex | 99.901 | 222,613 | 15 | 3/3 |
| Starting EditBear | 122.752 | 287,660 | 19 | 3/3 |
| Pilot 1, ask for code and tests together | 112.025 | 234,111 | 15 | 3/3 |
| Pilot 2, attach excerpts before the model call | 105.811 | 227,172 | 14 | 3/3 |
| Pilot 3, revise ranking and show exact-count syntax | 102.183 | 186,813 | 11 | 3/3 |

[Per-session measurements](development.csv) include wall time, actual CLI usage, submission and test results, artifact hashes and session fingerprints. The three pilot builds were intermediate worktree builds. The public build used in the scored study includes additional checks and skill wording changes. All development submissions passed the upstream tests, passed their own tests and produced a failure when their added tests ran against the parent library. Some initial control runs for other repositories overlapped the first exploratory sessions. Use the scored schedule for comparisons.

## Why the first attempts cost more

[FluentValidation #2370](https://github.com/FluentValidation/FluentValidation/pull/2370) required a comparer correction in the shared range validator. Direct Codex used two reads, a patch and a test command. The agent with the original tool made two reads, attempted an EditBear write, checked the text, tried EditBear again, patched and ran the tests. Both attempts stopped because an unrelated file had conditional code. The second shell command ended successfully because a subsequent search succeeded. The original source was still unchanged. Shell exit status alone would have missed the second refusal.

The two shell intervals containing those refusals totaled about 0.3 seconds. Direct coding took 33.662 seconds and 58,431 tokens. The original EditBear workflow took 43.580 seconds and 99,078 tokens, including 93,487 cached input tokens. More model turns and context accounted for much more of the observed difference than time spent running the editor. The two runs alone cannot separate network, model and scheduling effects.

[GuardClauses #406](https://github.com/ardalis/GuardClauses/pull/406) hit the same limitation in a different codebase. Retrying a more specific match could not check the missing branch. The [first revision](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848) checks the original and changed code with the same conditional symbols, considering all combinations of up to four symbols in unedited files. It still refuses changes to conditional targets, checks involving uncertain semantic selection and projects above the limit. We replayed both refused edit commands on the original project trees. The old managed and native tools refused both. The first revision wrote verified changes, then passed 877 upstream FluentValidation tests with one skip and 959 GuardClauses tests. [Later changes](guard-replay.md) extended the check to file-wide replacements in conditional targets.

[Stateless #655](https://github.com/dotnet-state-machine/stateless/pull/655) exposed the cost of locating formatting code and test examples across several files. The new `focus` command ranks small excerpts and reserves room for tests. In the third pilot the three tasks needed eleven shell or patch actions compared with nineteen for the starting tool. Individual outcomes still varied. In particular the last GuardClauses pilot took longer than direct editing despite using fewer tokens.

## Time that the editor cannot remove on its own

The three direct runs spent 19.947 seconds inside test shell commands. Their first actions started a combined 13.238 seconds after launch. The entire 100× budget would have been 0.999 seconds and 2,226 tokens across all three requests. The third pilot spent 0.363 seconds preparing excerpts before the model calls. Even a zero-cost editor would leave startup, test execution and model work. These are measurements on this machine, model and workflow.
