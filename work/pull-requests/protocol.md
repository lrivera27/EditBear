# Real pull request protocol

**Question.** Can Codex finish a real maintenance request and run the tests in one hundredth of the time, with one hundredth of the tokens, when it has EditBear?

## Source and task selection

Use complete pre-merge Git trees from public .NET repositories. Read the actual merge commit and its first parent. The PR's original branch point can differ. Reconstruct every tracked file from its blob, preserving binary files and line endings. Do not supply history, the PR number, the upstream fix, newly authored tests or a list of affected files to the model. Every workflow gets the same issue description, pre-merge sources, restored packages and final test command. The issue descriptions are written from the public requests and observable expected behavior. They are not transcriptions of contributor prompts.

This is a purposive sample. We sought a range of changes to libraries with self-contained upstream tests that run on the available Windows machine. Exclude PRs requiring unavailable infrastructure or changing only docs or configuration. Focus on the implementation and regression tests in one production library and one test project per request. PRs with release notes or additional documentation changes do not require reproducing those files. These public repositories were specifically requested for this comparison. Do not benchmark private checkouts with this runner.

[Tasks and exact commits](tasks.json) list the selected cases. The selection and controls were inspected before the measured run. Three development tasks informed the design. No model submission from those cases enters the scored sample.

| Role | Public PR | Required behavior |
|---|---|---|
| Development | [FluentValidation #2370](https://github.com/FluentValidation/FluentValidation/pull/2370) | Reject inverted ranges for general comparer results |
| Development | [GuardClauses #406](https://github.com/ardalis/GuardClauses/pull/406) | Support reference types in expression guards |
| Development | [Stateless #655](https://github.com/dotnet-state-machine/stateless/pull/655) | Escape colons in Mermaid labels |
| Study | [Serilog #2247](https://github.com/serilog/serilog/pull/2247) | Handle minimum alignment without overflow |
| Study | [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) | Flatten successful result collections |
| Study | [Ardalis.Result #275](https://github.com/ardalis/Result/pull/275) | Pass through the original result in async binds |
| Study | [Stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) | Evaluate parameterized guard overloads |
| Study | [FluentValidation #2375](https://github.com/FluentValidation/FluentValidation/pull/2375) | Validate flags above the signed 64-bit range |
| Study | [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Thread an optional exception through guard families |
| Study | [Stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657) | Encode Mermaid text, aliases and directions |
| Study | [Ardalis.Result #271](https://github.com/ardalis/Result/pull/271) | Implement generic failure factories, including paged results |

## Workflows and schedule

Use the installed Codex CLI and the same GPT-6.3 Astra model with low reasoning effort in fresh ephemeral processes. No persistent chat, subagents, Git history, web search or access to the grading harness is needed. Run one Codex session at a time. The workspace-write sandbox allows local editing and testing. PowerShell 5.1 runs individual commands. Pin four logical .NET processors, single-node builds and a shared, prefilled NuGet cache. Limit inputs sent to the service to public project content, the task, the skill where applicable and the ordinary context of a Codex session.

- **Direct** uses built-in patches, scripts and shell commands. No EditBear files are installed alongside that checkout.
- **Release** installs the managed CLI and actual skill from [47d4fd8](https://github.com/lrivera27/EditBear/commit/47d4fd8b1181c4bee174e8eb7550dade6663be13), the starting main revision.
- **Installed** uses the same setup with [220fdc5](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848). Include the skill even if the agent elects to patch directly.
- **Prepared** uses the same new build and skill. Before starting Codex, run `focus --task` on the same issue text and pre-merge checkout. Append the resulting excerpts to the input. No manual query selection or hand-written file hints. Count the command's elapsed time and the input tokens. With no match, carry on with the original prompt and account for the failed lookup time.

The primary comparison is **direct versus installed**. Separately compare prepared against direct, installed against release and prepared against installed. Run each of eight tasks five times per workflow for 160 sessions. In each round the four workflows run adjacently on each task. Rotate which workflow goes first and reverse the order for half the tasks. Every workflow occupies each position ten times across the full schedule. [The runner](../../eng/codex_trials/pr_sessions.py) freezes the schedule, build hashes, model and CLI flags in the private run directory before the first turn. The earlier pilot runs have their own data.

## How an attempt is graded

1. Before measurement, verify the original suite passes. Overlay the changed upstream tests alone on the parent and require failing tests or C# compilation errors from the missing feature. Verify the merged suite passes with more passing cases. See [the controls](controls.json).
2. Ask Codex to implement the requested behavior, add regression tests and run the selected test project. Measure until the CLI exits, including discovery, edits, test execution, retries and the final reply. Exclude opening the repository, tool installation, restore and independent grading.
3. Permit additions and modifications to C# files under the library and test roots. Reject deletions and unrelated tracked changes. Ignore generated build and test outputs. Reconstruct a fresh tree for every independent run. Keep all original project files and build settings.
4. Check the submitted production code with the upstream PR tests in place of the agent's tests. Require the same passing count as the merged revision. Independently rebuild and run the agent's submission. Require new passing tests and a matching successful test count in the timed session. Run the submitted tests on the original production code and require them to fail or fail to compile. Compiling against a missing new API is weaker evidence than a failing behavioral assertion. Record which happened.
5. Keep every completed turn, including failures and sessions that did not invoke EditBear. Resume after an infrastructure interruption without repeating completed model work. Preserve incomplete traces separately. Repeated grades of the same submission do not create new model measurements.

[The project runner](../../eng/codex_trials/pr_workspace.py) uses one supported target per test project. GuardClauses #344 targets .NET 7 with its 3.1.0 annotation pack. The machine has the .NET 7 reference assemblies and rolls execution forward to the available .NET 8 runtime. On Stateless #574 only, exclude the 15 tests in `SynchronizationContextFixture`. Before measurement the unmodified parent and merge each failed a different assertion in that unrelated timing-dependent fixture. The other 284 original and all 14 newly added tests remain. All other tasks run the entire selected test project on their selected target, including upstream skips.

## Decision and audit

The [schedule and build fingerprints](plan.json) are fixed before the first scored turn. The same issue text is used in all four prompts. External grading and any later statistical analysis run outside the session. For variation across requests, resample whole tasks with replacement 10,000 times using seed 20261218. Retain all rounds and workflows within each task. Report the 2.5th and 97.5th percentiles of each ratio of sums. If the interval spans 1, treat the direction as uncertain for this sample. This small, deliberately selected task set cannot support a population-wide guarantee.

Sum full wall time and total tokens for each workflow. Use the direct total divided by the assisted total as the factor. Count input and output once from `turn.completed.usage`. Cached tokens are part of input and reasoning tokens are part of output. Report uncached input and output separately. Do not convert token counts into money. Require both factors to reach 100 and the work to pass the checks for a 100× success.

Report attempt counts, pass rates, all-attempt totals and paired comparisons restricted to passing submissions. Include per-task medians and ranges. A small difference within run-to-run variation is inconclusive. Compare the time until the first action, tool intervals and output volume with complete sessions before attributing an effect to the editor. Shell intervals may include several operations and overlap. Neither a fast refusal nor a CLI-only speedup demonstrates faster end-to-end coding.

The source tasks are public and may have appeared in model training. The sample does not estimate every project, model or production workflow. The upstream regressions cannot prove semantic equivalence outside what they exercise. Retain prompts, raw CLI streams and machine paths privately. Publish de-identified measurements, hashes and replayable changes. Hashes support reproducibility and integrity checks. They do not authenticate a provider or invoice.
