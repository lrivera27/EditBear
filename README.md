# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

## How much does EditBear save in Codex?

We ran [436 fresh Codex sessions on 16 merged PRs](work/pull-requests/README.md) from nine public .NET projects. In the last 64 sessions, **installed EditBear took 4.8% longer and used 0.7% more total tokens** than direct Codex. Both passed 15 of 16 requests. The results do not support a 100× improvement in complete coding sessions.

| Workflow | Time for 16 sessions | Total tokens | Passed |
|---|---:|---:|---:|
| Direct Codex | 798.745 s | 1,640,794 | 15/16 |
| EditBear with the preceding skill | 867.796 s | 1,750,844 | 15/16 |
| EditBear with the current skill | 837.187 s | 1,652,930 | 15/16 |
| Current skill with excerpts prepared | 820.030 s | 1,466,778 | 15/16 |

The current skill cut [rejected edit commands](work/pull-requests/guidance/refusals.csv) from 13 to two. Codex used EditBear for discovery on all 16 installed runs and for verified writes on two. Preparing `focus --task` excerpts before launch used 10.6% fewer total tokens than direct coding, with 2.7% more time. That token reduction came from cached input. Uncached input and output both increased.

These totals include failed attempts, tests and the final reply. The [per-PR results](work/pull-requests/guidance/by-pr.svg) vary, and the [uncertainty intervals](work/pull-requests/guidance/measurements.md#matched-comparisons) for both comparisons with direct editing include parity. The [earlier synthetic benchmark](work/codex-sessions/README.md) covered a different mix of tasks.

[Inspect the session records](work/pull-requests/guidance/sessions.csv) · [Rebuild the submissions](work/pull-requests/reproduce.md) · [Try focus and grouped edits](design.md#find-a-starting-point-for-a-bug-fix)

## Change a family of methods

To change one code occurrence in each of eight methods, preview the selection, then apply it with the expected count. Here `$cli` points to the built EditBear DLL.

~~~powershell
dotnet $cli edit --details Client.cs --in 'Get*' --replace 25 100 --preview
dotnet $cli --summary edit Client.cs --in=8 'Get*' --replace 25 100 --apply
~~~

Use `--in GetOrders` for a single method. C# and VB.NET support the same patterns. For C# project-wide changes, `callers 'Api.Get*' --count` gives a total and `rename 'Api.Get*' 'Fetch*' --preview` checks a rename across declarations, interfaces and callers.

**On a generated, standalone C# file with 992 matching methods**, preview and apply fell from 52.459 s to 0.261 s in a [five-round comparison](work/batch-results.md) with the previous CLI. Replaying the identical long command on the new build took 0.270 s. The pattern cut explicit command and output text from 24,200 to 88 tokens. Generating the old arguments with PowerShell narrowed that to 149 versus 101.

The [complete C# project workflow](work/batch-results.md#what-changes-in-a-complete-script) included discovery, skill, help, compiler checks and a build. It was 16.3× faster with 40.9% fewer text tokens. A direct PowerShell script tailored to the fixture was fastest. These measurements cover local scripts and CLI output. Agent token usage depends on the session.

## Agent comparison with direct editing

![GPT-6.2 Sol creates 32 files and edits eight across C# and VB.NET. Direct editing took 38.445 seconds and 1,333 output tokens. EditBear took 16.885 seconds and 357 output tokens. Both builds passed.](work/EditBear-vs-Direct.gif)

**32 files created and eight edited.** Each agent implemented two interfaces in 16 C# and VB.NET classes, extracted 16 C# types from four files and changed the limit in four methods. Direct editing allowed scripts. The EditBear prompt included examples of `implement`, `extract-types` and `edit`.

The clocks share a variable playback speed. Activity rows summarize recorded commands and file observations. Countdowns point to the next command. Each icon lights up when the monitor first observed that file's final contents. Session time includes the agent's build. Independent checks then rebuilt each project and verified file scope, extracted code, method edits and constructor assignments.

<details>
<summary>How we selected the replay</summary>

We tried three synthetic tasks with GPT-6.2 Sol at low reasoning effort. Each pair ran concurrently on the same machine with fresh copies of the project. We reran both cross-language tasks after build permissions affected the initial trials. Both sides used prepared output directories, serial builds and separate compilers for the reruns.

We required three verified pairs and a shorter EditBear session in every pair. We ranked qualifying tasks by the median percentage of session time saved. The mixed task led at 56.1%, followed by interface implementation at 53.7%. The extraction-only task completed two of three pairs. In the other pair, EditBear produced no output files.

| Mixed task | Direct time | EditBear time | Direct output tokens | EditBear output tokens |
| --- | ---: | ---: | ---: | ---: |
| Pair 1 | 49.384 s | 17.226 s | 1,666 | 372 |
| Pair 2 | 37.356 s | 16.959 s | 1,323 | 354 |
| Pair 3 (shown) | 38.445 s | 16.885 s | 1,333 | 357 |

Pair 3 had the middle percentage saving. It used two shell calls and 54,659 total tokens for direct editing, and one shell call and 32,361 total tokens for EditBear. Totals include cached input, uncached input and output. Results depend on the task and session.

</details>

[Build from source](design.md#source-workflow) · [Create and extract files](design.md#create-and-extract-files) · [Agent skill](.agents/skills/editbear/SKILL.md) · [Local comparison with direct edits](design.md#single-pass-refactor-comparison)
