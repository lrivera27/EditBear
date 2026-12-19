# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 5/5 | 425.599 | 1,094,221 | 974,969 | 105,329 | 13,923 |
| Release | 5/5 | 617.941 | 1,749,826 | 1,624,356 | 104,862 | 20,608 |
| Installed | 5/5 | 522.871 | 1,629,476 | 1,518,812 | 94,207 | 16,457 |
| Prepared | 5/5 | 447.222 | 1,143,249 | 1,028,886 | 99,814 | 14,549 |

Of 20 accepted submissions, 0 added tests that ran and failed on the original code. The other 20 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 5 | 0.814× | 0 | 0.672× | 0 |
| Direct / Installed | Both passed | 5 | 0.814× | 0 | 0.672× | 0 |
| Direct / Prepared | All | 5 | 0.952× | 2 | 0.957× | 3 |
| Direct / Prepared | Both passed | 5 | 0.952× | 2 | 0.957× | 3 |
| Release / Installed | All | 5 | 1.182× | 4 | 1.074× | 3 |
| Release / Installed | Both passed | 5 | 1.182× | 4 | 1.074× | 3 |
| Installed / Prepared | All | 5 | 1.169× | 5 | 1.425× | 4 |
| Installed / Prepared | Both passed | 5 | 1.169× | 5 | 1.425× | 4 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 24.046 | 375.557 | 46.859 | 0.000 | 57 | 5 | 223,418 | 0 | 0 |
| Release | 25.839 | 542.346 | 40.538 | 0.000 | 86 | 11 | 494,395 | 5 | 42 |
| Installed | 25.389 | 451.926 | 43.667 | 0.000 | 79 | 7 | 266,922 | 5 | 50 |
| Prepared | 29.313 | 389.790 | 40.649 | 0.597 | 59 | 9 | 240,170 | 5 | 50 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 4.256 seconds and 10,942 tokens. The installed workflow spent 25.389 seconds before first actions and generated 16,457 output tokens. Of 5 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 5 | 0 | 425.599 | 522.871 | 1,094,221 | 1,629,476 |
| Prepared | 5 | 2 | 425.599 | 447.222 | 1,094,221 | 1,143,249 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 57 | 0 | 0.000 | 0.0% |
| Release | 84 | 5 | 17.717 | 2.9% |
| Installed | 78 | 5 | 11.929 | 2.3% |
| Prepared | 55 | 5 | 9.373 | 2.1% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | More | 5 | +97.272 | +535,255 |
| Prepared | Fewer | 3 | -5.689 | -57,009 |
| Prepared | More | 2 | +27.312 | +106,037 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 0 | 0 | 0 | 0 |
| Release | 0 | 0 | 0 | 9 |
| Installed | 0 | 0 | 0 | 0 |
| Prepared | 0 | 0 | 0 | 0 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Direct | 5/5 | 80.271 [79.287, 93.562] | 218,429 [187,579, 255,230] |
|  | Release | 5/5 | 125.736 [93.322, 141.985] | 377,465 [229,567, 414,693] |
|  | Installed | 5/5 | 106.049 [96.416, 112.615] | 311,632 [236,905, 410,939] |
|  | Prepared | 5/5 | 92.031 [83.187, 94.430] | 220,211 [196,818, 284,705] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

Every completed session passed.
