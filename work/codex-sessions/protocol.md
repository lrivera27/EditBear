# Paired Codex session protocol

The question is whether EditBear makes **complete Codex coding sessions** 100× faster and reduces total tokens by 100× on the same work. This plan fixes the tasks, versions and comparisons before the scored run. The earlier CLI timings are a different measurement.

## Workflows

1. **Direct** uses the normal shell, scripts and patches. There is no EditBear installation in that workspace.
2. **Prior** has the [previous main revision](https://github.com/lrivera27/EditBear/commit/14e40da330185abb8a08af7714d0b94a9a279cbd).
3. **Candidate** has [the revised CLI and skill](https://github.com/lrivera27/EditBear/commit/7031d9684c2ce03cf1dadbe3ad402777aee1b79f).

Both EditBear variants receive their built DLL and their actual shipped skill text with the invocation path expanded. They can use ordinary tools for the rest. They get no per-ticket list of commands. The skill includes examples, so this measures the installed workflow, including the cost of instructions. Record whether the CLI was invoked and reported verified writes. Keep runs where the agent chooses other tools.

Use fresh, ephemeral `codex exec --json` processes, GPT-6.3 Astra at low effort, with the same CLI version, Windows PowerShell 5.1, workspace-write sandbox, no web search, no subagents and no persisted benchmark chats. Run the sessions serially. Every task runs three times per workflow. In each round for a task, all three workflows run next to one another. Rotate the order so each workflow occupies every position once per task. Reverse the rotation direction on alternating tasks. The [runner](../../eng/codex_trials/run.py) records the complete schedule, hashes and prompts locally.

## Work to verify

The [ticket definitions](../../eng/codex_trials/tickets.py) use synthetic projects to keep workstation code out of online sessions, in accordance with the repository's deployment rules. The first five tasks each start from a fresh copy of the same 32-file C# dispatch library.

| Ticket | Required outcome | Files to change |
|---|---|---:|
| cancellation | Forward caller cancellation through decorated services, interfaces and fallback lookups. Preserve cache hits, token identity and other overloads. | 7 |
| options | Move trailing label-print settings into an options class, retaining defaults, named argument evaluation order and validation. | 4 |
| customs | Add three fields to two models and four mapping paths. Convert major and minor units in both directions, keeping transformations and nulls. | 6 |
| reader | Rename six interface methods through two implementations, direct calls, delegates and name references. Leave the legacy API and wire strings alone. | 6 |
| billing | Fix settlement rounding and add regression tests. Run those tests against three deliberately faulty implementations. | 2 |
| retry | Fix VB.NET throttling, including missing retry hints and extreme attempt counts. Keep the string overload and webhook policy. | 1 |
| exclusions | Reimplement the search policy in [EditBear change 705dd12](https://github.com/lrivera27/EditBear/commit/705dd12d1e3550a4f12c90b7f374331d45c44a63) on an independent search library. Exercise the four verbs, shared projects, batches and explicit files. | 2 |
| clocks | Scale check on a generated 58-file dispatch integration project. Thread a tenant clock through 18 independent job paths. Check the resulting times against a frozen clock. | 56 |

The cancellation workflow was piloted during development. Its early failures informed the new forwarding operation. The mapper restriction surfaced during an offline check. The clock case exercises the same new operation at greater scale. Report the seven smaller tickets separately too. Three shell setup failures, the subsequent environment checks and development pilots are excluded from the schedule. PowerShell 7.7 failed to pipe native output inside the Windows restricted token. PowerShell 5.1 passed the calibration on the same machine.

## Checks and measurements

- Restore a fresh project before starting the timer. Verify identical source bytes by SHA-256. Supply the same task text, shell information, build command and scope rules for each workflow. Do not supply the hidden tests.
- Measure elapsed time from process launch through exit, including discovery, model latency, shell calls, errors, retries, build and final answer. Also record the last observed successful build command. Exclude fixture creation, initial restore, tool installation and independent grading.
- Read `turn.completed.usage` from the CLI. Count input plus output once. Cached input is part of input. Reasoning output is part of output. Record those components separately. Report token counts, with no conversion to prices or subscription charges.
- [Grade each attempt](../../eng/codex_trials/verify.py) against its task. Check the changed paths, unchanged files and existing line comments, the observed build and the SHA-256 of a fresh rebuild of the submitted source. Run hidden probes against that DLL. On billing, require the agent's examples to detect both rounding-direction defects and per-line rounding.
- Keep failed attempts and their time and tokens visible. If Codex cannot complete a turn, retain the incomplete record, investigate and resume the schedule. Never repeat a completed turn to improve its score. Keep original event streams, local paths, prompts and diagnostics outside Git.
- The primary comparison uses the sum of full session times and the sum of all input and output tokens for direct versus candidate. Require verified solutions in both workflows and **both** ratios to reach 100 for a 100× result. Report pass rates, task medians, matched successful comparisons, the previous release and results without the scale case. A speedup on one operation does not establish a general speedup. Three trials per task do not estimate every project's workload.
