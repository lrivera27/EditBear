# EditBear on real pull requests

**The current EditBear workflow did not reach 100×.** Across 16 matched PRs it took **4.8% more time and 0.7% more total tokens** than direct Codex. Both passed 15 of 16 requests. Supplying excerpts before launch used **10.6% fewer total tokens** but took **2.7% more time** than direct editing.

These are the last 64 sessions of a 436-session study. Earlier runs used different versions, prompts or projects. Their results are [reported separately](#all-six-comparisons).

[View the session rows](guidance/sessions.csv) · [See the submitted changes](guidance/submissions.jsonl) · [Inspect the test results](guidance/events.jsonl) · [Reproduce the comparison](reproduce.md)

## What the last 64 sessions measured

We reconstructed the original source trees for [16 public PRs](guidance/tasks.json) across nine .NET repositories. Every workflow received the same issue description and test command. The descriptions were written from the public requests. Codex had no Git history, upstream solution or newly added upstream tests. We used a fresh ephemeral Codex CLI process and checkout per attempt, GPT-6.3 Astra with low reasoning effort, and one session at a time.

The [schedule and build hashes](https://github.com/lrivera27/EditBear/commit/6f15902316a2aa35a7cecb4ed9bca63ec5c3d1b8) were committed before these sessions began. The two EditBear source archives differed only in the installed skill. The CLI embeds the skill, so the [binary hashes](guidance/plan.json) differ. The [protocol](guidance/protocol.md) describes the four workflows.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
|---|---:|---:|---:|---:|---:|---:|
| Direct Codex | 15/16 | 798.745 | 1,640,794 | 1,497,684 | 120,648 | 22,462 |
| [Short skill](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) | 15/16 | 867.796 | 1,750,844 | 1,605,873 | 119,927 | 25,044 |
| [Current skill installed](https://github.com/lrivera27/EditBear/commit/a19ce9dce5d7b6420bf46a7e9a25349f08daca12) | 15/16 | 837.187 | 1,652,930 | 1,501,743 | 126,836 | 24,351 |
| Current skill with excerpts prepared | 15/16 | 820.030 | 1,466,778 | 1,286,857 | 155,149 | 24,772 |

Time includes discovery, edits, retries, requested tests and the final response. It excludes checkout, package restore and independent grading. The prepared workflow also includes the time and prompt tokens for running `focus --task` on the unedited project. Totals include unsuccessful attempts. Input includes cached tokens once and output includes reasoning. All token counts come from the completed CLI turn.

The installed workflow was faster on nine requests and used fewer tokens on eight. It did both on five successful pairs. When restricted to the 15 requests that both workflows passed, installed took **3.6% longer** and used **0.5% fewer tokens**. For example, on [FluentResults #221](https://github.com/altmann/FluentResults/pull/221) it saved 13.7% of the time and 26.0% of the tokens. On [RulesEngine #758](https://github.com/microsoft/RulesEngine/pull/758) it cost 20.1% more time and 73.0% more tokens.

![Change in total time and tokens for each public PR with the current EditBear skill installed](guidance/by-pr.svg)

For all 16 requests the direct-to-installed ratios were **0.954×** for elapsed time and **0.993×** for total tokens. The 95% intervals from resampling entire PRs were 0.892–1.022 and 0.870–1.109 respectively. Both span 1. These data do not establish an overall advantage for either workflow. The [full measurements](guidance/measurements.md) include matched successes, per-request results and sensitivity to the ambiguous request.

### What preloading changed

With excerpts prepared automatically, Codex made 82 tool calls compared with 104 for direct editing and 100 for installed EditBear. It used fewer total tokens than direct on 14 of 16 requests. The all-attempt interval for the direct-to-prepared token ratio was 0.999–1.247. Across the 15 matching successes, preloading saved 14.9% of total tokens while taking 1.5% longer.

**The token saving was in cached input.** The prepared workflow consumed 210,827 fewer cached tokens than direct. Uncached input plus output rose from 143,110 to 179,921 tokens. Those figures do not imply a cost saving. Pricing and account credits are outside this study.

## Why a faster edit cannot deliver 100× here

Dividing the direct totals by 100 leaves **7.987 seconds and 16,407 tokens for all 16 requests combined**. No passing pair reached both targets.

- The installed sessions spent 68.945 seconds reaching their first recorded actions. Their test commands occupied 145.458 seconds. Either interval alone exceeded the entire time budget.
- The model generated 24,351 output tokens. Even eliminating all input would leave more tokens than the target.
- Shell commands invoking EditBear accounted for 4.802 of the 837.187 seconds, about 0.6%. Setting those intervals to zero while keeping everything else fixed leaves 832.385 seconds. Those intervals include other work done in the same shell.
- Another 663.178 seconds elapsed outside recorded shell and patch actions. This includes startup, model activity, network waits and reporting. The logs cannot separate all those components.

The intervals overlap and should not be added. A tool can still affect the rest of a session by avoiding a retry, an extra search or a long command. The [action breakdown](guidance/measurements.md#editor-time-and-extra-calls) shows why the time spent inside the editor is a poor proxy for the cost of solving the request.

## Which changes helped

**Fewer retries.** In the [previous comparison](confirmation/README.md), shortening the skill coincided with an increase in rejected writes. The [revised instructions](../../.agents/skills/editbear/SKILL.md) use EditBear to find the implementation and test examples together. They recommend an ordinary patch for handwritten logic and new tests, and a checked batch for repetitive mechanical changes.

| In the last comparison | Short skill | Revised skill | Revised with excerpts |
|---|---:|---:|---:|
| Sessions using EditBear or prepared excerpts | 16 | 16 | 16 |
| Sessions with verified EditBear writes | 6 | 2 | 2 |
| Sessions with a rejected edit | 9 | 2 | 1 |
| Commands reporting a rejected edit | 13 | 2 | 1 |
| Verified file writes including repeats | 29 | 14 | 12 |

Relative to the short skill, the revised skill used 3.5% less time and 5.6% fewer tokens. The intervals include parity. The reduction in [recorded refusals](guidance/refusals.csv) came with fewer attempted compiler-checked writes. All 16 installed sessions ran `focus`. Only two reported verified writes. The remaining two refusals caught a batch that left a file unchanged and a replacement with an ambiguous match. The [diagnostic script](../../eng/codex_trials/pr_refusals.py) counts one recognized rejection per shell action. Its counts can miss indirect calls and unfamiliar messages.

**Checked batches.** [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) exposed repeated counting loops and a refusal on conditional code. [Group totals and conditional checks](../../design.md#uneven-literal-counts-across-files) let the agent preview uneven counts and check up to 16 symbol configurations. In an [isolated replay](guard-replay.md), the managed CLI verified 140 replacements across ten files in 824 ms, compared with 7,957.2 ms for ten launches on the same build. A different invalid proposal still failed before writing. That 9.66× comparison covers one editing step.

**More useful reads.** [Noda Time #1928](https://github.com/nodatime/nodatime/pull/1928) and [#1930](https://github.com/nodatime/nodatime/pull/1930) exposed a failure caused by one unrelated file. [The search replay](validation/README.md#a-search-failure-led-to-the-next-revision) verifies that `focus` now warns about the unsupported encoding and returns useful source and test excerpts. A method pattern lists all 41 matching test signatures. Project edits still require readable source. Other limits include projects with more than four conditional symbols and [unsupported restore configurations](../../design.md#editing-a-restored-test-project).

## What passed and what failed

Before collecting sessions we ran the original tests on the parent, applied only the upstream changes to the tests and required a failure, then ran the merged version and required success. We reused the [same controls](guidance/controls.json) in every workflow. For each submission we ran the PR’s tests against the submitted production code, independently ran the submission with its own tests, and checked that accepted submissions added tests that failed against the original library. In the last round 40 accepted submissions demonstrated failing assertions and 20 failed to compile against the parent. Missing APIs can produce compilation failures without demonstrating the intended behavior.

Every workflow in the last round missed the same four assertions on GuardClauses #344. The original description left unclear whether a supplied exception covered invalid string-length limits. The [clarification experiment](diagnostics.md#clarifying-guardclauses-344) used information from the upstream tests and passed 20 of 20 fresh attempts. Those scores remain separate. Across all six comparisons, 32 failures were on this original request and two were [RulesEngine submissions that removed an existing method](validation/README.md#two-submissions-passed-their-own-tests-and-failed-upstream).

## All six comparisons

| Comparison | Fresh sessions | Passed | What changed |
|---|---:|---:|---|
| [First study](first-study.md) | 160 | 140 | Starting main, first revision and automatic excerpts on eight PRs |
| [Repeat](diagnostics.md#repeating-the-same-eight-requests) | 32 | 28 | Same PRs with workstation skills disabled and a second revision |
| [Clarification](clarified/measurements.md) | 20 | 20 | Explicit exception requirement for GuardClauses |
| [Additional requests](validation/README.md) | 96 | 94 | Three rounds on eight other PRs |
| [Short skill](confirmation/README.md) | 64 | 60 | Search fixes and a shorter skill on all 16 PRs |
| [Revised skill](guidance/measurements.md) | 64 | 60 | Same editor code with revised guidance |
| **Total** | **436** | **402** | **16 distinct public PRs** |

The 15 [development sessions](development.md) used three other PRs and are excluded. Each scored session had a distinct thread fingerprint. The public data preserve changes to the original sources, grades and measurements. The raw timestamps and usage were checked against the original local CLI events. The [offline audit](../../eng/codex_trials/pr_audit.py) checks schedules, reported measurements, overlapping sessions, shared controls and repeated fingerprints. It cannot independently authenticate provider records.

We reconstructed all **436** submissions from the public parents and saved changes. Independent offline rebuilds reproduced every recorded grade, including the failures. There were 415 distinct submitted trees across all studies. Repeating the check separately in each study required 418 regrades because some solutions recurred across studies. Identical trees within one study shared a regrade. The last round used four concurrent workers for the independent checks after all timed sessions had exited.

From a full checkout, run `python -B -X utf8 eng/codex_trials/pr_audit.py` to check the public data without making model calls. [The replay guide](reproduce.md) covers fetching the exact commits and rerunning the tests.

### Limits and reproduction

- The final round contains one attempt per workflow per PR. These tasks informed development and may be present in model training. The results describe this sample and setup.
- We used one supported test target per project. On [Stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) we excluded one unrelated 15-test fixture that failed inconsistently on both the parent and merge before measurement. The [original protocol](protocol.md#how-an-attempt-is-graded) and [follow-up](validation/protocol.md) describe framework, checkout and test choices.
- One short-skill session, `fv2372-1-release`, explicitly referenced an xUnit DLL from the local default package cache during an edit. This was outside the prepared cache. Its time and retries count. Dropping the whole four-way block changes the short-skill and revised totals to 804.214 and 805.850 seconds respectively, with 1,625,573 and 1,596,246 tokens. The direct and revised sessions did not use that lookup.
- We measured the installed skill by including its text in the prompt with the build beside the checkout. The study does not measure automatic skill selection, installation or restore time. Service conditions and local load can vary. See [the earlier study](first-study.md#reproducibility-notes) for the original workstation skill reads and reconnect.

[Reproduce the calculations or replay the submissions](reproduce.md) · [Source attributions and licenses](THIRD-PARTY-NOTICES.txt)
