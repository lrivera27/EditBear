# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

## How much does EditBear save in Codex?

In [72 actual Codex sessions](work/codex-sessions/README.md) on eight synthetic .NET maintenance tasks, the new EditBear used **20.1% less time and 25.0% fewer tokens** than direct editing. The complete sessions fell well short of 100×. Each workflow ran the same tasks three times, including a build and final reply. Total tokens include cached input.

| Workflow | Time for 24 sessions | Total tokens | Passed including the extra search check |
|---|---:|---:|---:|
| Direct Codex | 588.800 s | 1,413,050 | 24/24 |
| Previous EditBear | 791.948 s | 2,422,957 | 23/24 |
| New EditBear | 470.172 s | 1,060,202 | 23/24 |

All submissions passed the planned checks. An [extra directory test](work/codex-sessions/README.md#what-the-checks-caught) caught two search implementations that included a file they should have skipped. Both runs count in the totals.

The largest gains came from C# refactors such as [passing a value through callers and updating model mappings](design.md#replacing-repeated-edits). Direct editing did better on some custom logic. The current skill includes revised instructions from a [separate 27-session test](work/codex-sessions/guidance/README.md) on the three weaker tasks. On those tasks the revision still took about 3% more time and tokens than direct editing.

[Per-task chart](work/codex-sessions/medians.svg) · [Session records](work/codex-sessions/sessions.csv) · [Rebuild the submissions](work/codex-sessions/README.md#inspect-or-reproduce-the-evidence)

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
