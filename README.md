# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. An agent can name the types to move, preview the changes, and apply them in one batch. EditBear verifies each file it writes.

![Six paired runs of the same four-type extraction. Direct editing totaled 134.93 seconds, 4,077 output tokens and 367,210 total tokens. EditBear Interactive totaled 84.07 seconds, 1,699 output tokens and 336,444 total tokens.](work/EditBear-vs-Direct.gif)

Each session started with a fresh copy of the same two synthetic C# files. The agent moved four existing types into four new files containing 453 nonblank lines and built the project. Both prompts supplied the type names. Direct editing allowed scripts. The interactive prompt included an example of `batch --interactive`.

The benchmark ran direct editing, grouped extraction and interactive extraction concurrently in each round. The replay compares direct and interactive sessions across three rounds each on GPT-6.1 Terra and GPT-6.2 Sol. It shows files and token counts at session end. The timer includes the agent's build. All runs passed the subsequent source checks and independent rebuild.

Across these six pairs, interactive sessions used **37.7% less time, 58.3% fewer output tokens and 8.4% fewer total tokens**. Total tokens include cached and uncached input plus output. These results describe this one task. [Trial data](https://github.com/lrivera27/EditBear/blob/e72cc16353ef194953bfb2b95c96039cf659969d/work/token-trials.csv) · [Benchmark runner](https://github.com/lrivera27/EditBear/blob/e72cc16353ef194953bfb2b95c96039cf659969d/Benchmarks/compare_extract_types.py) · [Method and limitations](https://github.com/lrivera27/EditBear/blob/e72cc16353ef194953bfb2b95c96039cf659969d/design.md#token-comparisons-across-models)

[Build from source](design.md#source-workflow) · [Try an interactive batch](design.md#interactive-batches) · [Agent skill](.agents/skills/editbear/SKILL.md)
