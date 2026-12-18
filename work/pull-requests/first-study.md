# First real-PR comparison

Codex with [the first revision](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848) took **6.7% more time and 21.3% more total tokens** than direct Codex. Both passed 35 of 40 attempts. Across just the 35 pairs where both passed, the revision took 1.3% less time and used 3.1% more tokens. Neither comparison shows a clear advantage over direct coding across these PRs.

The revision improved on [the starting main branch](https://github.com/lrivera27/EditBear/commit/47d4fd8b1181c4bee174e8eb7550dade6663be13) by 6.7% on time and 11.7% on tokens. The interval for the time ratio still includes 1. The reduction in total tokens was more consistent across requests.

## Whole turns

The [protocol and schedule](https://github.com/lrivera27/EditBear/commit/a80f544d500c9d459cfcd7208e5d4a65f828f219) were committed before starting the 160 scored sessions. The four workflows ran in adjacent, balanced groups. Each session included the agent’s reads, edits, test runs, retries and reply.

| Workflow | Passed | Total seconds | Total tokens | Uncached input | Output |
|---|---:|---:|---:|---:|---:|
| Direct Codex | 35/40 | 2,131.089 | 4,268,255 | 381,551 | 59,744 |
| Starting EditBear | 35/40 | 2,437.802 | 5,860,234 | 410,565 | 68,938 |
| First revision installed | 35/40 | 2,274.427 | 5,175,708 | 421,495 | 62,728 |
| First revision with excerpts prepared | 35/40 | 2,376.092 | 5,043,194 | 443,314 | 65,900 |

Total tokens include cached input. The CLI reports reasoning within output. The prepared workflow includes automatic excerpt retrieval before launch. The assisted totals keep every turn, including 12 runs where the agent with the starting version never invoked EditBear. All 40 installed runs used it. [Full measurements](measurements.md) include paired ratios, intervals, success counts, per-PR ranges and checks for sensitivity to connection problems and skill reads.

![Changes in whole-turn time and tokens for the first revision against direct editing on eight PRs](by-pr.svg)

All five attempts per workflow passed on seven PRs. The first revision saved both time and tokens on [FluentResults #215](https://github.com/altmann/FluentResults/pull/215), [Stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) and [Stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657). For [Ardalis.Result #271](https://github.com/ardalis/Result/pull/271), it cost 27.1% more time and 26.2% more tokens. A faster editor command did not guarantee a faster solution.

## The expensive miss

[GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) accounts for 806,223 of the 907,453 extra tokens in the installed workflow. Direct Codex took 428.304 seconds on the five attempts, compared with 593.421 seconds for the first revision. This difference exceeded the entire time gap across the eight requests.

All 20 submissions passed their own tests but failed the same four of 957 [upstream checks](https://github.com/ardalis/GuardClauses/pull/344/files). The task described preserving validation of the guard arguments. Agents kept throwing ordinary argument exceptions for invalid string-length limits. Upstream expected the supplied custom exception for nonpositive minimum or maximum lengths and reversed string-length bounds. The [follow-up](validation/protocol.md#clarify-guardclauses-344) makes the distinction explicit and keeps the original failures in these totals.

There was also a genuine tool problem. In `guard344-1-installed`, EditBear refused a batch across ten files because the targets included conditional code. The agent split the edit, retried and read additional files. Another session, `guard344-2-prepared`, had six shell commands containing that same refusal. A subsequent command in each shell returned zero. Counting only nonzero exit codes would miss this cost.

## What would 100× require?

Across these 40 attempts the direct totals imply a budget of **21.311 seconds and 42,682 total tokens**. The installed runs took 209.711 seconds just to reach their first recorded actions and generated 62,728 output tokens. Even ignoring all the input tokens would leave more output tokens than the entire budget.

Of 2,274.427 installed seconds, 1,842.719 elapsed outside the recorded shell and patch intervals. Those seconds include startup, model work, network latency and the final answer. They cannot all be attributed to inference. Removing the entire cost of every recorded action, including tests, while holding the rest fixed would leave 1,842.719 seconds. Changing the workflow could also change how much work happens between actions. These observations are specific to this model and sample.

## Reproducibility notes

- We verified the parent, tests-only overlay and merge on all 11 PRs including the three [development cases](development.md) a second time in a freshly fetched Git store with a new package cache. All controls matched. A shallow-history check stopped the collection between rounds one and two after a later fetch hid a parent link. We restored that link, verified both trees and resumed. No model turn was repeated. The current runner reads the parent from the commit object.
- 14 direct sessions and one prepared session referenced workstation skills in commands. The skills were available in every workflow. The [sensitivity analysis](measurements.md#workstation-skill-sensitivity) drops each affected matched group. The additional comparisons use per-process settings that hide user skills. Their settings are recorded separately.
- The CLI reported reconnection attempts during `result271-2-prepared`. Its 141.779 seconds count in full. [Another comparison](measurements.md#connection-sensitivity) omits that matched group. Development and light local checks continued during collection, and the computer was not a dedicated benchmark host.

[Inspect the 160 session rows](sessions.csv) · [See verified actions and outcomes](events.jsonl) · [Replay the submissions](reproduce.md)
