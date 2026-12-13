# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

![Side-by-side replay of six C# refactoring runs. EditBear Interactive finished in 84.07 seconds with 1,699 output tokens. Direct editing took 134.93 seconds and 4,077 output tokens.](work/EditBear-vs-Direct.gif)

Each run moved four C# types into separate files. Both workflows passed all six source checks and rebuilds. The replay uses measured times and model output tokens for each run. It illustrates file creation and token usage between those measurements. [View the benchmark data](https://github.com/lrivera27/EditBear/blob/7e3de8de2e04ea88e945b22973042768219786ce/work/token-trials.csv)

[Build from source](design.md#source-workflow) · [Try an interactive batch](design.md#interactive-batches) · [Agent skill](.agents/skills/editbear/SKILL.md)
