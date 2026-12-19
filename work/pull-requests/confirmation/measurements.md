# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 15/16 | 817.283 | 1,738,247 | 1,592,572 | 122,651 | 23,024 |
| Release | 15/16 | 818.784 | 1,722,462 | 1,581,413 | 117,836 | 23,213 |
| Installed | 15/16 | 922.474 | 1,898,735 | 1,740,283 | 131,726 | 26,726 |
| Prepared | 15/16 | 961.336 | 1,966,391 | 1,808,908 | 130,344 | 27,139 |

Of 60 accepted submissions, 40 added tests that ran and failed on the original code. The other 20 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 16 | 0.886× [0.778, 1.016] | 7 | 0.915× [0.755, 1.129] | 6 |
| Direct / Installed | Both passed | 15 | 0.897× [0.776, 1.040] | 7 | 0.944× [0.760, 1.174] | 6 |
| Direct / Prepared | All | 16 | 0.850× [0.791, 0.914] | 3 | 0.884× [0.791, 0.993] | 5 |
| Direct / Prepared | Both passed | 15 | 0.854× [0.786, 0.926] | 3 | 0.910× [0.808, 1.019] | 5 |
| Release / Installed | All | 16 | 0.888× [0.767, 1.033] | 7 | 0.907× [0.780, 1.062] | 6 |
| Release / Installed | Both passed | 15 | 0.895× [0.761, 1.055] | 7 | 0.918× [0.775, 1.092] | 6 |
| Installed / Prepared | All | 16 | 0.960× [0.855, 1.090] | 7 | 0.966× [0.839, 1.115] | 6 |
| Installed / Prepared | Both passed | 15 | 0.952× [0.839, 1.099] | 6 | 0.964× [0.822, 1.131] | 6 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 76.921 | 651.381 | 149.012 | 0.000 | 105 | 7 | 264,393 | 0 | 0 |
| Release | 73.627 | 650.409 | 142.016 | 0.000 | 101 | 8 | 287,201 | 16 | 12 |
| Installed | 77.628 | 727.243 | 146.617 | 0.000 | 112 | 17 | 257,772 | 16 | 18 |
| Prepared | 89.325 | 757.124 | 158.398 | 2.616 | 110 | 24 | 207,941 | 16 | 21 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 8.173 seconds and 17,382 tokens. The installed workflow spent 77.628 seconds before first actions and generated 26,726 output tokens. Of 15 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 15 | 5 | 735.525 | 819.661 | 1,538,903 | 1,630,984 |
| Prepared | 15 | 2 | 735.525 | 861.428 | 1,538,903 | 1,691,406 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 109 | 0 | 0.000 | 0.0% |
| Release | 106 | 2 | 5.308 | 0.6% |
| Installed | 116 | 6 | 26.546 | 2.9% |
| Prepared | 114 | 8 | 28.568 | 3.0% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | Fewer | 5 | -53.182 | -201,410 |
| Installed | Same | 3 | +0.237 | +2,654 |
| Installed | More | 8 | +158.136 | +359,244 |
| Prepared | Fewer | 5 | +23.004 | -91,510 |
| Prepared | Same | 2 | +1.276 | +9,784 |
| Prepared | More | 9 | +119.773 | +309,870 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 0 | 0 | 0 | 0 |
| Release | 0 | 0 | 0 | 0 |
| Installed | 0 | 0 | 0 | 2 |
| Prepared | 0 | 0 | 0 | 1 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [serilog #2247](https://github.com/serilog/serilog/pull/2247) | Direct | 1/1 | 31.795 [31.795, 31.795] | 66,965 [66,965, 66,965] |
|  | Release | 1/1 | 36.008 [36.008, 36.008] | 84,852 [84,852, 84,852] |
|  | Installed | 1/1 | 44.917 [44.917, 44.917] | 99,266 [99,266, 99,266] |
|  | Prepared | 1/1 | 38.289 [38.289, 38.289] | 89,052 [89,052, 89,052] |
| [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) | Direct | 1/1 | 33.490 [33.490, 33.490] | 57,019 [57,019, 57,019] |
|  | Release | 1/1 | 33.138 [33.138, 33.138] | 60,015 [60,015, 60,015] |
|  | Installed | 1/1 | 33.069 [33.069, 33.069] | 59,037 [59,037, 59,037] |
|  | Prepared | 1/1 | 35.206 [35.206, 35.206] | 59,987 [59,987, 59,987] |
| [Result #275](https://github.com/ardalis/Result/pull/275) | Direct | 1/1 | 37.192 [37.192, 37.192] | 91,796 [91,796, 91,796] |
|  | Release | 1/1 | 37.248 [37.248, 37.248] | 94,681 [94,681, 94,681] |
|  | Installed | 1/1 | 34.756 [34.756, 34.756] | 79,463 [79,463, 79,463] |
|  | Prepared | 1/1 | 38.375 [38.375, 38.375] | 114,292 [114,292, 114,292] |
| [stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) | Direct | 1/1 | 42.803 [42.803, 42.803] | 72,726 [72,726, 72,726] |
|  | Release | 1/1 | 39.304 [39.304, 39.304] | 74,119 [74,119, 74,119] |
|  | Installed | 1/1 | 36.540 [36.540, 36.540] | 60,355 [60,355, 60,355] |
|  | Prepared | 1/1 | 47.021 [47.021, 47.021] | 106,687 [106,687, 106,687] |
| [FluentValidation #2375](https://github.com/FluentValidation/FluentValidation/pull/2375) | Direct | 1/1 | 41.136 [41.136, 41.136] | 81,738 [81,738, 81,738] |
|  | Release | 1/1 | 38.021 [38.021, 38.021] | 87,236 [87,236, 87,236] |
|  | Installed | 1/1 | 54.157 [54.157, 54.157] | 113,094 [113,094, 113,094] |
|  | Prepared | 1/1 | 57.600 [57.600, 57.600] | 109,177 [109,177, 109,177] |
| [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Direct | 0/1 | 81.758 [81.758, 81.758] | 199,344 [199,344, 199,344] |
|  | Release | 0/1 | 85.129 [85.129, 85.129] | 224,461 [224,461, 224,461] |
|  | Installed | 0/1 | 102.813 [102.813, 102.813] | 267,751 [267,751, 267,751] |
|  | Prepared | 0/1 | 99.908 [99.908, 99.908] | 274,985 [274,985, 274,985] |
| [stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657) | Direct | 1/1 | 72.321 [72.321, 72.321] | 161,265 [161,265, 161,265] |
|  | Release | 1/1 | 54.178 [54.178, 54.178] | 83,102 [83,102, 83,102] |
|  | Installed | 1/1 | 53.442 [53.442, 53.442] | 84,049 [84,049, 84,049] |
|  | Prepared | 1/1 | 69.042 [69.042, 69.042] | 126,742 [126,742, 126,742] |
| [Result #271](https://github.com/ardalis/Result/pull/271) | Direct | 1/1 | 67.985 [67.985, 67.985] | 148,382 [148,382, 148,382] |
|  | Release | 1/1 | 80.865 [80.865, 80.865] | 170,992 [170,992, 170,992] |
|  | Installed | 1/1 | 58.104 [58.104, 58.104] | 134,245 [134,245, 134,245] |
|  | Prepared | 1/1 | 79.275 [79.275, 79.275] | 143,032 [143,032, 143,032] |
| [nodatime #1928](https://github.com/nodatime/nodatime/pull/1928) | Direct | 1/1 | 47.551 [47.551, 47.551] | 96,918 [96,918, 96,918] |
|  | Release | 1/1 | 47.606 [47.606, 47.606] | 99,455 [99,455, 99,455] |
|  | Installed | 1/1 | 60.268 [60.268, 60.268] | 134,707 [134,707, 134,707] |
|  | Prepared | 1/1 | 55.708 [55.708, 55.708] | 92,055 [92,055, 92,055] |
| [CsvHelper #2275](https://github.com/JoshClose/CsvHelper/pull/2275) | Direct | 1/1 | 45.028 [45.028, 45.028] | 75,709 [75,709, 75,709] |
|  | Release | 1/1 | 42.263 [42.263, 42.263] | 91,534 [91,534, 91,534] |
|  | Installed | 1/1 | 81.748 [81.748, 81.748] | 113,361 [113,361, 113,361] |
|  | Prepared | 1/1 | 44.588 [44.588, 44.588] | 82,525 [82,525, 82,525] |
| [FluentValidation #2372](https://github.com/FluentValidation/FluentValidation/pull/2372) | Direct | 1/1 | 35.508 [35.508, 35.508] | 71,258 [71,258, 71,258] |
|  | Release | 1/1 | 36.920 [36.920, 36.920] | 71,250 [71,250, 71,250] |
|  | Installed | 1/1 | 57.166 [57.166, 57.166] | 98,685 [98,685, 98,685] |
|  | Prepared | 1/1 | 56.989 [56.989, 56.989] | 101,756 [101,756, 101,756] |
| [RulesEngine #758](https://github.com/microsoft/RulesEngine/pull/758) | Direct | 1/1 | 72.594 [72.594, 72.594] | 199,862 [199,862, 199,862] |
|  | Release | 1/1 | 80.047 [80.047, 80.047] | 179,454 [179,454, 179,454] |
|  | Installed | 1/1 | 56.871 [56.871, 56.871] | 114,509 [114,509, 114,509] |
|  | Prepared | 1/1 | 83.251 [83.251, 83.251] | 163,762 [163,762, 163,762] |
| [stateless #658](https://github.com/dotnet-state-machine/stateless/pull/658) | Direct | 1/1 | 66.914 [66.914, 66.914] | 154,565 [154,565, 154,565] |
|  | Release | 1/1 | 67.050 [67.050, 67.050] | 129,393 [129,393, 129,393] |
|  | Installed | 1/1 | 91.242 [91.242, 91.242] | 169,428 [169,428, 169,428] |
|  | Prepared | 1/1 | 98.311 [98.311, 98.311] | 181,190 [181,190, 181,190] |
| [FluentResults #221](https://github.com/altmann/FluentResults/pull/221) | Direct | 1/1 | 33.369 [33.369, 33.369] | 68,916 [68,916, 68,916] |
|  | Release | 1/1 | 32.360 [32.360, 32.360] | 68,951 [68,951, 68,951] |
|  | Installed | 1/1 | 32.974 [32.974, 32.974] | 69,621 [69,621, 69,621] |
|  | Prepared | 1/1 | 29.548 [29.548, 29.548] | 58,242 [58,242, 58,242] |
| [RulesEngine #760](https://github.com/microsoft/RulesEngine/pull/760) | Direct | 1/1 | 57.472 [57.472, 57.472] | 89,898 [89,898, 89,898] |
|  | Release | 1/1 | 49.401 [49.401, 49.401] | 100,062 [100,062, 100,062] |
|  | Installed | 1/1 | 72.987 [72.987, 72.987] | 199,347 [199,347, 199,347] |
|  | Prepared | 1/1 | 61.125 [61.125, 61.125] | 120,875 [120,875, 120,875] |
| [nodatime #1930](https://github.com/nodatime/nodatime/pull/1930) | Direct | 1/1 | 50.367 [50.367, 50.367] | 101,886 [101,886, 101,886] |
|  | Release | 1/1 | 59.246 [59.246, 59.246] | 102,905 [102,905, 102,905] |
|  | Installed | 1/1 | 51.420 [51.420, 51.420] | 101,817 [101,817, 101,817] |
|  | Prepared | 1/1 | 67.100 [67.100, 67.100] | 142,032 [142,032, 142,032] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

| Submission | Grade | Timed tests | Agent tests | Upstream | Errors |
| --- | --- | ---: | ---: | ---: | ---: |
| guard344-1-release | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-installed | upstream | 813/813 | 813/813 | 953/957 | — |
| guard344-1-prepared | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-direct | upstream | 813/813 | 813/813 | 953/957 | — |

## Sensitivity to GuardClauses #344

This secondary analysis drops the whole ambiguous request from every arm. All other attempts remain, including failures. The original totals above stay unchanged.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 15/15 | 735.525 | 1,538,903 | 1,408,297 | 110,070 | 20,536 |
| Release | 15/15 | 733.655 | 1,498,001 | 1,373,452 | 104,123 | 20,426 |
| Installed | 15/15 | 819.661 | 1,630,984 | 1,492,131 | 115,487 | 23,366 |
| Prepared | 15/15 | 861.428 | 1,691,406 | 1,553,083 | 114,115 | 24,208 |

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 15 | 0.897× [0.776, 1.040] | 7 | 0.944× [0.760, 1.174] | 6 |
| Direct / Installed | Both passed | 15 | 0.897× [0.776, 1.040] | 7 | 0.944× [0.760, 1.174] | 6 |
| Direct / Prepared | All | 15 | 0.854× [0.786, 0.926] | 3 | 0.910× [0.808, 1.019] | 5 |
| Direct / Prepared | Both passed | 15 | 0.854× [0.786, 0.926] | 3 | 0.910× [0.808, 1.019] | 5 |
| Release / Installed | All | 15 | 0.895× [0.761, 1.055] | 7 | 0.918× [0.775, 1.092] | 6 |
| Release / Installed | Both passed | 15 | 0.895× [0.761, 1.055] | 7 | 0.918× [0.775, 1.092] | 6 |
| Installed / Prepared | All | 15 | 0.952× [0.839, 1.099] | 6 | 0.964× [0.822, 1.131] | 6 |
| Installed / Prepared | Both passed | 15 | 0.952× [0.839, 1.099] | 6 | 0.964× [0.822, 1.131] | 6 |
