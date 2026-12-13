# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

![GPT-6.2 Sol extracts 64 C# classes in one session per workflow. Direct editing took 24.041 seconds and 820 output tokens. EditBear Interactive took 16.699 seconds and 493 output tokens. Both projects passed the source checks and rebuild.](work/EditBear-vs-Direct.gif)

**One model, one run per workflow.** Two GPT-6.2 Sol sessions ran concurrently on the same machine. Each started with a fresh copy of a synthetic C# project and moved 64 named classes from eight source files into 64 individual files. The new files contained 2,432 nonblank lines. Both sessions could batch the edits and build. The direct session could use scripts. The EditBear session received a `batch --interactive` example.

Each activity history summarizes recorded session events, shell commands and file observations. Countdowns show the time until the next recorded command. Each icon lights up when the monitor first sees a new file matching its expected contents. Both clocks slow together during bursts of file activity.

Session time includes the agent's build. Output token counts appear at session end. Both projects then passed independent checks of all 72 C# files and a rebuild. In this pair, direct editing used two shell calls and 53,529 total tokens. EditBear used one shell call and 32,607 total tokens. Totals include cached input, uncached input and model output.

[Build from source](design.md#source-workflow) · [Try an interactive batch](design.md#interactive-batches) · [Agent skill](.agents/skills/editbear/SKILL.md)
