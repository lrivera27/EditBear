# Eight additional pull requests

On the [eight requests selected for this comparison](protocol.md#eight-additional-pull-requests), the [second EditBear revision](https://github.com/lrivera27/EditBear/commit/7f494f5c2d5d62bfcc3085aeaece7783d214b493) took **9.2% more time and 13.9% more tokens** than direct Codex. Both passed all 24 attempts, including hidden upstream checks. The [first revision](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848) missed two. The result differs from a [prior comparison](../first-study.md) on other tasks. The 96 sessions in this study had their own [schedule and controls](https://github.com/lrivera27/EditBear/commit/8a96ef235badce5d7007a6aafff8e8c01f362959).

| Workflow | Passed | Seconds | Total tokens | Uncached input | Output |
|---|---:|---:|---:|---:|---:|
| Direct Codex | 24/24 | 1,201.006 | 2,432,093 | 180,241 | 32,511 |
| First revision | 22/24 | 1,270.728 | 2,567,326 | 217,437 | 34,397 |
| Second revision installed | 24/24 | 1,311.600 | 2,769,076 | 212,780 | 35,612 |
| Second revision with excerpts prepared | 24/24 | 1,307.595 | 2,736,424 | 201,141 | 35,716 |

Total tokens include cached input. The installed workflow beat direct on both measures in four of 24 pairs. Dividing the direct totals by the installed totals gives **0.916× for time** and **0.878× for tokens**. The 95% intervals from resampling whole PRs were 0.872–0.971 and 0.813–0.946. These are comparisons within a small, deliberately chosen set. The [full tables](measurements.md) show variation across all three rounds and comparisons using only successful pairs.

![Change in elapsed time and total tokens on each of the eight additional requests](by-pr.svg)

## Where the time went

The installed workflow used 176 tool calls, compared with 158 for direct. In 12 pairs the assisted agent used more calls. Those pairs accounted for an extra 98.170 seconds and 377,440 tokens. In the three pairs with fewer calls, the assisted agent saved 10.305 seconds and 53,274 tokens. A solution can take more calls because the agent made an error, because a lookup missed the relevant file or because the approach required more work.

Shell intervals that invoked EditBear accounted for 7.721 seconds, about 0.6% of the installed workflow. That includes any other operations in those commands. The recorded test commands took 248.882 seconds. For 100× the entire workflow would have needed to fit within 12.010 seconds and 24,320 total tokens. Codex spent 112.942 seconds reaching the first actions and produced 35,612 output tokens even before counting input.

## Two submissions passed their own tests and failed upstream

In `endo758-2-release` and `endo758-3-release`, Codex removed `RulesCache.AddOrUpdateGlobalParamsDelegate`. The [original library](https://github.com/microsoft/RulesEngine/blob/d19335b0dffff1d906dbe47c758bc45904f92725/src/RulesEngine/RulesCache.cs) and the [merged PR](https://github.com/microsoft/RulesEngine/pull/758/files) both provide that method. Both submissions passed 200 tests in their own checkout. With the agent's tests replaced by the PR's tests, neither submission compiled. Each had two CS1061 errors. This is why we grade the submitted library with the hidden tests before accepting it.

## A search failure led to the next revision

In both Noda Time checkouts, `src/NodaTime/Calendars/Era.cs` contains a comment that cannot be decoded as UTF-8. One unrelated file stopped a read-only search across the entire project. Every assisted Noda Time session had a failed `focus` command, 18 across three workflows and three rounds. All six attempts to attach excerpts before launch returned no context. They count in full, including the time spent trying to prepare the input.

On [Noda Time #1928](https://github.com/nodatime/nodatime/pull/1928), a separate attempt to inspect `Between*` failed because the lookup interpreted it as an exact name. The [next revision](../confirmation/protocol.md) reports the unsupported file, still finds relevant examples for both requests and supports bounded pattern reads. We kept this comparison frozen to the earlier build and retested the new one separately.

We [replayed the two searches](../../../eng/codex_trials/pr_search.py) on both managed and Windows native builds. For [#1928](https://github.com/nodatime/nodatime/pull/1928) both shipping builds returned `Period.cs` and `PeriodTest.cs`. For [#1930](https://github.com/nodatime/nodatime/pull/1930) they returned `PersianYearMonthDayCalculator.cs` and `PersianCalendarSystemTest.cs`. All four results included the changed production file and a test file from the merge. The pattern lookup listed all 41 matching methods in source order. The replay checks all file bytes after each operation.

The benchmark machine also handled occasional local development work during collection, including short builds and focused tests. We kept full-suite and native build runs outside the timed sessions. No session in this set reported a CLI reconnect or invoked a workstation skill in a recorded command.

[Session rows](sessions.csv) · [Action intervals and grades](events.jsonl) · [Submissions](submissions.jsonl) · [Reproduction instructions](../reproduce.md)
