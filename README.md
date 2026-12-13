# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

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
