# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 35/40 | 2,131.089 | 4,268,255 | 3,826,960 | 381,551 | 59,744 |
| Release | 35/40 | 2,437.802 | 5,860,234 | 5,380,731 | 410,565 | 68,938 |
| Installed | 35/40 | 2,274.427 | 5,175,708 | 4,691,485 | 421,495 | 62,728 |
| Prepared | 35/40 | 2,376.092 | 5,043,194 | 4,533,980 | 443,314 | 65,900 |

Of 140 accepted submissions, 80 added tests that ran and failed on the original code. The other 60 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 40 | 0.937× [0.813, 1.110] | 22 | 0.825× [0.664, 1.055] | 13 |
| Direct / Installed | Both passed | 35 | 1.013× [0.890, 1.139] | 22 | 0.970× [0.864, 1.086] | 13 |
| Direct / Prepared | All | 40 | 0.897× [0.784, 1.060] | 17 | 0.846× [0.700, 1.031] | 17 |
| Direct / Prepared | Both passed | 35 | 0.961× [0.825, 1.078] | 17 | 0.977× [0.905, 1.056] | 17 |
| Release / Installed | All | 40 | 1.072× [0.996, 1.179] | 25 | 1.132× [1.037, 1.298] | 26 |
| Release / Installed | Both passed | 35 | 1.111× [1.022, 1.202] | 23 | 1.194× [1.058, 1.341] | 23 |
| Installed / Prepared | All | 40 | 0.957× [0.919, 1.000] | 17 | 1.026× [0.959, 1.070] | 19 |
| Installed / Prepared | Both passed | 35 | 0.949× [0.911, 1.007] | 14 | 1.007× [0.939, 1.072] | 16 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 215.628 | 1,733.129 | 287.751 | 0.000 | 252 | 12 | 659,147 | 0 | 0 |
| Release | 223.193 | 2,022.151 | 293.882 | 0.000 | 330 | 40 | 689,674 | 28 | 12 |
| Installed | 209.711 | 1,842.719 | 271.385 | 0.000 | 274 | 12 | 809,881 | 40 | 55 |
| Prepared | 252.542 | 1,957.646 | 270.923 | 5.173 | 257 | 11 | 795,463 | 40 | 59 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 21.311 seconds and 42,682 tokens. The installed workflow spent 209.711 seconds before first actions and generated 62,728 output tokens. Of 35 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 35 | 11 | 1,702.785 | 1,681.006 | 3,280,074 | 3,381,304 |
| Prepared | 35 | 12 | 1,702.785 | 1,772.274 | 3,280,074 | 3,356,722 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 242 | 0 | 0.000 | 0.0% |
| Release | 317 | 12 | 80.915 | 3.3% |
| Installed | 275 | 11 | 32.793 | 1.4% |
| Prepared | 250 | 15 | 55.171 | 2.3% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | Fewer | 11 | -85.126 | -197,828 |
| Installed | Same | 14 | -30.984 | +45,379 |
| Installed | More | 15 | +259.448 | +1,059,902 |
| Prepared | Fewer | 19 | -69.603 | -246,359 |
| Prepared | Same | 10 | +88.237 | +90,914 |
| Prepared | More | 11 | +226.369 | +930,384 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 14 | 29 | 0 | 0 |
| Release | 0 | 0 | 0 | 29 |
| Installed | 0 | 0 | 0 | 10 |
| Prepared | 1 | 2 | 11 | 14 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [serilog #2247](https://github.com/serilog/serilog/pull/2247) | Direct | 5/5 | 34.688 [33.348, 37.656] | 69,509 [62,039, 70,908] |
|  | Release | 5/5 | 33.611 [32.353, 57.820] | 73,833 [62,809, 74,442] |
|  | Installed | 5/5 | 33.551 [33.033, 35.356] | 76,133 [75,245, 77,524] |
|  | Prepared | 5/5 | 35.832 [32.488, 39.478] | 84,035 [71,494, 85,780] |
| [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) | Direct | 5/5 | 40.960 [36.209, 49.931] | 75,814 [63,321, 81,501] |
|  | Release | 5/5 | 38.374 [34.863, 39.490] | 78,922 [64,047, 80,515] |
|  | Installed | 5/5 | 35.891 [32.923, 39.223] | 64,863 [64,390, 78,184] |
|  | Prepared | 5/5 | 38.929 [36.934, 47.363] | 67,168 [65,532, 97,865] |
| [Result #275](https://github.com/ardalis/Result/pull/275) | Direct | 5/5 | 37.747 [36.914, 39.547] | 97,010 [80,719, 99,266] |
|  | Release | 5/5 | 49.164 [46.288, 54.847] | 143,051 [136,644, 178,979] |
|  | Installed | 5/5 | 40.868 [34.915, 42.187] | 100,948 [99,799, 101,618] |
|  | Prepared | 5/5 | 39.953 [35.814, 42.257] | 89,759 [86,243, 107,284] |
| [stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) | Direct | 5/5 | 47.268 [41.859, 50.911] | 79,145 [76,716, 99,887] |
|  | Release | 5/5 | 44.234 [42.165, 53.624] | 82,489 [79,690, 108,166] |
|  | Installed | 5/5 | 40.125 [38.718, 46.935] | 78,577 [65,414, 81,219] |
|  | Prepared | 5/5 | 43.937 [40.194, 54.082] | 70,145 [69,150, 83,650] |
| [FluentValidation #2375](https://github.com/FluentValidation/FluentValidation/pull/2375) | Direct | 5/5 | 37.664 [37.029, 43.802] | 74,232 [63,181, 78,479] |
|  | Release | 5/5 | 42.775 [38.464, 63.776] | 95,831 [65,888, 143,489] |
|  | Installed | 5/5 | 40.694 [38.291, 49.096] | 77,198 [65,555, 89,230] |
|  | Prepared | 5/5 | 36.398 [34.812, 41.495] | 67,612 [66,352, 68,780] |
| [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Direct | 0/5 | 87.016 [73.374, 94.170] | 177,695 [170,885, 244,165] |
|  | Release | 0/5 | 110.951 [105.643, 123.786] | 334,908 [323,807, 461,010] |
|  | Installed | 0/5 | 113.583 [105.946, 148.132] | 346,859 [298,775, 447,784] |
|  | Prepared | 0/5 | 121.013 [94.937, 170.082] | 313,963 [238,578, 549,620] |
| [stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657) | Direct | 5/5 | 76.234 [72.606, 80.042] | 138,024 [122,213, 154,572] |
|  | Release | 5/5 | 87.499 [59.701, 92.397] | 155,149 [102,990, 218,244] |
|  | Installed | 5/5 | 64.417 [55.396, 69.974] | 121,549 [109,033, 133,214] |
|  | Prepared | 5/5 | 70.030 [60.113, 76.660] | 114,818 [111,354, 208,005] |
| [Result #271](https://github.com/ardalis/Result/pull/271) | Direct | 5/5 | 61.058 [54.351, 71.203] | 125,790 [101,324, 156,368] |
|  | Release | 5/5 | 73.683 [70.687, 81.856] | 164,306 [143,160, 168,998] |
|  | Installed | 5/5 | 77.170 [71.642, 91.791] | 159,911 [139,640, 177,702] |
|  | Prepared | 5/5 | 77.884 [71.959, 141.779] | 137,068 [136,437, 159,734] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

| Submission | Grade | Timed tests | Agent tests | Upstream | Errors |
| --- | --- | ---: | ---: | ---: | ---: |
| guard344-1-installed | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-1-release | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-direct | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-prepared | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-2-release | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-2-direct | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-2-prepared | upstream | 815/815 | 815/815 | 953/957 | — |
| guard344-2-installed | upstream | 811/811 | 811/811 | 953/957 | — |
| guard344-3-direct | upstream | 814/814 | 814/814 | 953/957 | — |
| guard344-3-prepared | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-3-installed | upstream | 809/809 | 809/809 | 953/957 | — |
| guard344-3-release | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-4-prepared | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-4-installed | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-4-release | upstream | 810/810 | 810/810 | 953/957 | — |
| guard344-4-direct | upstream | 814/814 | 814/814 | 953/957 | — |
| guard344-5-installed | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-5-release | upstream | 811/811 | 811/811 | 953/957 | — |
| guard344-5-direct | upstream | 814/814 | 814/814 | 953/957 | — |
| guard344-5-prepared | upstream | 812/812 | 812/812 | 953/957 | — |

## Sensitivity to GuardClauses #344

This secondary analysis drops the whole ambiguous request from every arm. All other attempts remain, including failures. The original totals above stay unchanged.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 35/35 | 1,702.785 | 3,280,074 | 2,932,293 | 301,716 | 46,065 |
| Release | 35/35 | 1,868.176 | 4,038,119 | 3,677,479 | 309,545 | 51,095 |
| Installed | 35/35 | 1,681.006 | 3,381,304 | 3,014,451 | 321,622 | 45,231 |
| Prepared | 35/35 | 1,772.274 | 3,356,722 | 2,968,119 | 341,108 | 47,495 |

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 35 | 1.013× [0.890, 1.139] | 22 | 0.970× [0.864, 1.086] | 13 |
| Direct / Installed | Both passed | 35 | 1.013× [0.890, 1.139] | 22 | 0.970× [0.864, 1.086] | 13 |
| Direct / Prepared | All | 35 | 0.961× [0.825, 1.078] | 17 | 0.977× [0.905, 1.056] | 17 |
| Direct / Prepared | Both passed | 35 | 0.961× [0.825, 1.078] | 17 | 0.977× [0.905, 1.056] | 17 |
| Release / Installed | All | 35 | 1.111× [1.022, 1.202] | 23 | 1.194× [1.058, 1.341] | 23 |
| Release / Installed | Both passed | 35 | 1.111× [1.022, 1.202] | 23 | 1.194× [1.058, 1.341] | 23 |
| Installed / Prepared | All | 35 | 0.949× [0.911, 1.007] | 14 | 1.007× [0.939, 1.072] | 16 |
| Installed / Prepared | Both passed | 35 | 0.949× [0.911, 1.007] | 14 | 1.007× [0.939, 1.072] | 16 |

## Workstation skill sensitivity

In 14 matched blocks at least one recorded command named a workstation skill. This exploratory comparison removes each entire affected block across all workflows. The same skills were available to every arm. This subset cannot establish their causal effect.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 26 | 0.953× [0.836, 1.099] | 14 | 0.884× [0.752, 1.074] | 7 |
| Direct / Installed | Both passed | 23 | 1.005× [0.872, 1.132] | 14 | 0.977× [0.855, 1.113] | 7 |
| Direct / Prepared | All | 26 | 0.882× [0.747, 1.066] | 11 | 0.850× [0.690, 1.021] | 11 |
| Direct / Prepared | Both passed | 23 | 0.954× [0.798, 1.090] | 11 | 0.988× [0.932, 1.035] | 11 |
| Release / Installed | All | 26 | 1.098× [1.009, 1.189] | 17 | 1.214× [1.069, 1.359] | 16 |
| Release / Installed | Both passed | 23 | 1.110× [0.999, 1.211] | 15 | 1.210× [1.023, 1.395] | 13 |
| Installed / Prepared | All | 26 | 0.925× [0.878, 1.006] | 12 | 0.962× [0.883, 1.102] | 13 |
| Installed / Prepared | Both passed | 23 | 0.949× [0.894, 1.039] | 11 | 1.012× [0.904, 1.145] | 12 |

## Connection sensitivity

The CLI reported reconnection attempts in result271-2-prepared. The main totals include these waits. The exploratory comparison below removes each affected block across all workflows. A reconnection notice does not identify the duration of a service interruption.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 39 | 0.949× [0.821, 1.111] | 22 | 0.830× [0.664, 1.058] | 13 |
| Direct / Installed | Both passed | 34 | 1.033× [0.923, 1.139] | 22 | 0.987× [0.893, 1.087] | 13 |
| Direct / Prepared | All | 39 | 0.927× [0.809, 1.060] | 17 | 0.846× [0.697, 1.034] | 17 |
| Direct / Prepared | Both passed | 34 | 1.007× [0.926, 1.078] | 17 | 0.982× [0.909, 1.056] | 17 |
| Release / Installed | All | 39 | 1.081× [1.007, 1.181] | 25 | 1.139× [1.042, 1.305] | 26 |
| Release / Installed | Both passed | 34 | 1.127× [1.047, 1.202] | 23 | 1.208× [1.073, 1.343] | 23 |
| Installed / Prepared | All | 39 | 0.977× [0.941, 1.015] | 17 | 1.019× [0.955, 1.062] | 18 |
| Installed / Prepared | Both passed | 34 | 0.975× [0.930, 1.025] | 14 | 0.995× [0.937, 1.056] | 15 |
