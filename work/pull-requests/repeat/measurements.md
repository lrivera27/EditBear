# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 7/8 | 373.256 | 773,562 | 697,878 | 64,629 | 11,055 |
| Release | 7/8 | 428.783 | 961,956 | 876,601 | 72,681 | 12,674 |
| Installed | 7/8 | 425.912 | 1,013,740 | 928,413 | 73,300 | 12,027 |
| Prepared | 7/8 | 398.400 | 827,337 | 741,369 | 74,350 | 11,618 |

Of 28 accepted submissions, 16 added tests that ran and failed on the original code. The other 12 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 8 | 0.876× [0.786, 0.968] | 1 | 0.763× [0.677, 0.884] | 0 |
| Direct / Installed | Both passed | 7 | 0.897× [0.779, 0.988] | 1 | 0.811× [0.704, 0.918] | 0 |
| Direct / Prepared | All | 8 | 0.937× [0.813, 1.016] | 2 | 0.935× [0.838, 1.017] | 3 |
| Direct / Prepared | Both passed | 7 | 0.912× [0.776, 0.997] | 1 | 0.917× [0.813, 1.023] | 3 |
| Release / Installed | All | 8 | 1.007× [0.903, 1.103] | 5 | 0.949× [0.828, 1.096] | 3 |
| Release / Installed | Both passed | 7 | 1.018× [0.882, 1.127] | 5 | 0.940× [0.799, 1.138] | 3 |
| Installed / Prepared | All | 8 | 1.069× [0.900, 1.237] | 5 | 1.225× [1.001, 1.421] | 6 |
| Installed / Prepared | Both passed | 7 | 1.016× [0.846, 1.207] | 4 | 1.132× [0.949, 1.323] | 5 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 36.355 | 311.270 | 54.097 | 0.000 | 48 | 2 | 112,970 | 0 | 0 |
| Release | 36.196 | 359.393 | 53.873 | 0.000 | 58 | 2 | 145,679 | 8 | 11 |
| Installed | 36.956 | 353.446 | 56.334 | 0.000 | 58 | 4 | 120,229 | 8 | 12 |
| Prepared | 44.885 | 328.247 | 54.472 | 1.084 | 45 | 4 | 91,493 | 8 | 12 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 3.733 seconds and 7,735 tokens. The installed workflow spent 36.956 seconds before first actions and generated 12,027 output tokens. Of 7 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 7 | 0 | 296.577 | 330.602 | 592,310 | 730,678 |
| Prepared | 7 | 1 | 296.577 | 325.335 | 592,310 | 645,739 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 48 | 0 | 0.000 | 0.0% |
| Release | 56 | 3 | 3.334 | 0.8% |
| Installed | 59 | 3 | 4.255 | 1.0% |
| Prepared | 46 | 3 | 5.255 | 1.3% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | Same | 4 | +7.613 | +18,009 |
| Installed | More | 4 | +45.043 | +222,169 |
| Prepared | Fewer | 4 | -3.322 | -18,975 |
| Prepared | Same | 2 | +1.268 | +30,750 |
| Prepared | More | 2 | +27.198 | +42,000 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 0 | 0 | 0 | 0 |
| Release | 0 | 0 | 0 | 1 |
| Installed | 0 | 0 | 0 | 1 |
| Prepared | 0 | 0 | 0 | 1 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [serilog #2247](https://github.com/serilog/serilog/pull/2247) | Direct | 1/1 | 33.068 [33.068, 33.068] | 65,218 [65,218, 65,218] |
|  | Release | 1/1 | 32.658 [32.658, 32.658] | 69,316 [69,316, 69,316] |
|  | Installed | 1/1 | 40.982 [40.982, 40.982] | 94,920 [94,920, 94,920] |
|  | Prepared | 1/1 | 37.285 [37.285, 37.285] | 86,913 [86,913, 86,913] |
| [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) | Direct | 1/1 | 32.542 [32.542, 32.542] | 58,481 [58,481, 58,481] |
|  | Release | 1/1 | 36.620 [36.620, 36.620] | 60,301 [60,301, 60,301] |
|  | Installed | 1/1 | 35.293 [35.293, 35.293] | 60,803 [60,803, 60,803] |
|  | Prepared | 1/1 | 55.523 [55.523, 55.523] | 78,786 [78,786, 78,786] |
| [Result #275](https://github.com/ardalis/Result/pull/275) | Direct | 1/1 | 32.814 [32.814, 32.814] | 75,574 [75,574, 75,574] |
|  | Release | 1/1 | 41.120 [41.120, 41.120] | 96,027 [96,027, 96,027] |
|  | Installed | 1/1 | 53.228 [53.228, 53.228] | 131,430 [131,430, 131,430] |
|  | Prepared | 1/1 | 33.911 [33.911, 33.911] | 81,648 [81,648, 81,648] |
| [stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) | Direct | 1/1 | 40.036 [40.036, 40.036] | 69,814 [69,814, 69,814] |
|  | Release | 1/1 | 43.326 [43.326, 43.326] | 84,545 [84,545, 84,545] |
|  | Installed | 1/1 | 40.527 [40.527, 40.527] | 73,873 [73,873, 73,873] |
|  | Prepared | 1/1 | 41.103 [41.103, 41.103] | 62,959 [62,959, 62,959] |
| [FluentValidation #2375](https://github.com/FluentValidation/FluentValidation/pull/2375) | Direct | 1/1 | 36.456 [36.456, 36.456] | 70,639 [70,639, 70,639] |
|  | Release | 1/1 | 37.765 [37.765, 37.765] | 71,682 [71,682, 71,682] |
|  | Installed | 1/1 | 36.575 [36.575, 36.575] | 71,206 [71,206, 71,206] |
|  | Prepared | 1/1 | 35.526 [35.526, 35.526] | 64,702 [64,702, 64,702] |
| [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Direct | 0/1 | 76.679 [76.679, 76.679] | 181,252 [181,252, 181,252] |
|  | Release | 0/1 | 92.217 [92.217, 92.217] | 275,036 [275,036, 275,036] |
|  | Installed | 0/1 | 95.310 [95.310, 95.310] | 283,062 [283,062, 283,062] |
|  | Prepared | 0/1 | 73.065 [73.065, 73.065] | 181,598 [181,598, 181,598] |
| [stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657) | Direct | 1/1 | 59.012 [59.012, 59.012] | 105,286 [105,286, 105,286] |
|  | Release | 1/1 | 72.891 [72.891, 72.891] | 156,235 [156,235, 156,235] |
|  | Installed | 1/1 | 63.264 [63.264, 63.264] | 116,347 [116,347, 116,347] |
|  | Prepared | 1/1 | 59.183 [59.183, 59.183] | 129,962 [129,962, 129,962] |
| [Result #271](https://github.com/ardalis/Result/pull/271) | Direct | 1/1 | 62.649 [62.649, 62.649] | 147,298 [147,298, 147,298] |
|  | Release | 1/1 | 72.186 [72.186, 72.186] | 148,814 [148,814, 148,814] |
|  | Installed | 1/1 | 60.733 [60.733, 60.733] | 182,099 [182,099, 182,099] |
|  | Prepared | 1/1 | 62.804 [62.804, 62.804] | 140,769 [140,769, 140,769] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

| Submission | Grade | Timed tests | Agent tests | Upstream | Errors |
| --- | --- | ---: | ---: | ---: | ---: |
| guard344-1-installed | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-release | upstream | 811/811 | 811/811 | 953/957 | — |
| guard344-1-direct | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-1-prepared | upstream | 812/812 | 812/812 | 953/957 | — |

## Sensitivity to GuardClauses #344

This secondary analysis drops the whole ambiguous request from every arm. All other attempts remain, including failures. The original totals above stay unchanged.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 7/7 | 296.577 | 592,310 | 532,055 | 51,606 | 8,649 |
| Release | 7/7 | 336.566 | 686,920 | 628,557 | 48,677 | 9,686 |
| Installed | 7/7 | 330.602 | 730,678 | 665,524 | 56,200 | 8,954 |
| Prepared | 7/7 | 325.335 | 645,739 | 575,947 | 60,532 | 9,260 |

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 7 | 0.897× [0.779, 0.988] | 1 | 0.811× [0.704, 0.918] | 0 |
| Direct / Installed | Both passed | 7 | 0.897× [0.779, 0.988] | 1 | 0.811× [0.704, 0.918] | 0 |
| Direct / Prepared | All | 7 | 0.912× [0.776, 0.997] | 1 | 0.917× [0.813, 1.023] | 3 |
| Direct / Prepared | Both passed | 7 | 0.912× [0.776, 0.997] | 1 | 0.917× [0.813, 1.023] | 3 |
| Release / Installed | All | 7 | 1.018× [0.882, 1.127] | 5 | 0.940× [0.799, 1.138] | 3 |
| Release / Installed | Both passed | 7 | 1.018× [0.882, 1.127] | 5 | 0.940× [0.799, 1.138] | 3 |
| Installed / Prepared | All | 7 | 1.016× [0.846, 1.207] | 4 | 1.132× [0.949, 1.323] | 5 |
| Installed / Prepared | Both passed | 7 | 1.016× [0.846, 1.207] | 4 | 1.132× [0.949, 1.323] | 5 |
