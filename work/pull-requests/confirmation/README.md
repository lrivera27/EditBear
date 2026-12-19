# Why the short skill needed another test

We expected [4f34b75](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) to be the final version. It repaired the Noda Time searches and shortened the installed skill. In the [scheduled 64 sessions](https://github.com/lrivera27/EditBear/commit/96c8445758f98756906bb6340abb00601b306efa), the installed workflow used **12.9% more time and 9.2% more tokens** than direct Codex. With the preceding build the totals were close to direct. A higher number of rejected edit attempts prompted a [separate test of the skill alone](../guidance/protocol.md).

## What happened on the same 16 requests

| Workflow | Passed | Seconds | Total tokens | Tool calls | Sessions with an edit refusal | Commands with a refusal |
|---|---:|---:|---:|---:|---:|---:|
| Direct Codex | 15/16 | 817.283 | 1,738,247 | 109 | 0 | 0 |
| Preceding build, 7f494f5 | 15/16 | 818.784 | 1,722,462 | 106 | 3 | 3 |
| Short skill installed, 4f34b75 | 15/16 | 922.474 | 1,898,735 | 116 | 10 | 15 |
| Short skill with prepared excerpts | 15/16 | 961.336 | 1,966,391 | 114 | 10 | 15 |

In the 15 pairs where both installed and direct passed, installed used 819.661 seconds and 1,630,984 tokens against 735.525 seconds and 1,538,903 tokens. All four workflows missed the same four [GuardClauses assertions](../diagnostics.md#clarifying-guardclauses-344). The total includes those attempts. Every other submission passed. The installed workflow beat direct on both measures in five pairs.

The ratios of direct to installed were 0.886× for time and 0.915× for tokens. The 95% intervals from resampling whole requests spanned 1 for both measures. There was one attempt per PR in each workflow. These data cannot show whether the same pattern would repeat. See the [full measurements](measurements.md) for the intervals, cached input and individual results.

![Changes in time, tokens and pass counts for the short skill on 16 pull requests](by-pr.svg)

## The larger cost was in the retries

| Requests grouped by the installed run | Pairs | Direct seconds | Installed seconds | Direct tokens | Installed tokens |
|---|---:|---:|---:|---:|---:|
| At least one rejected edit | 10 | 547.741 | 680.273 | 1,184,639 | 1,444,393 |
| No rejected edit recorded | 6 | 269.542 | 242.201 | 553,608 | 454,342 |

The ten affected pairs accounted for a difference of 132.532 seconds and 259,754 tokens. The six remaining pairs saved 27.341 seconds and 99,266 tokens. This grouping is retrospective. It is possible that difficult changes were both slower and more likely to encounter a refusal.

Eight of the 15 rejected commands in the installed workflow reported CS0246 first. Seven concerned `FactAttribute` or `TheoryAttribute` in tests. One concerned `ScopedParam`. The compiler check also caught genuine errors such as optional parameters preceding required parameters. Removing that check could leave invalid code on disk. Instead we tested clearer guidance on when to write a custom patch and when to batch repetitive changes.

The search fix itself worked. Both prepared Noda Time sessions received source excerpts. Both installed sessions received search output and the warning about `Era.cs`. The project-wide write in `noda1928-1-installed` still stopped because that project contained an unreadable file. Codex completed the change with a patch. The [isolated search checks](../validation/README.md#a-search-failure-led-to-the-next-revision) confirm the difference between the two builds.

## Counting rejections

[The diagnostic log](refusals.csv) names each session, the one-based position in its [action list](events.jsonl) and the first recognized type of error. We reviewed the private output for shell commands that mentioned `EditBear.dll` and `--apply` or `--preview`. [The extraction script](../../../eng/codex_trials/pr_refusals.py) looks for compiler, project, argument and count messages. A shell command counts at most once. It can contain multiple operations, and a later command can return success after a refusal. Unknown wording and indirect invocations can be missed. These counts differ from the number of failed shell commands.

[Protocol and schedule](protocol.md) · [Session rows](sessions.csv) · [Submissions](submissions.jsonl) · [Reproduce](../reproduce.md)
