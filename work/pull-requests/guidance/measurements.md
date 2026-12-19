# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 15/16 | 798.745 | 1,640,794 | 1,497,684 | 120,648 | 22,462 |
| Release | 15/16 | 867.796 | 1,750,844 | 1,605,873 | 119,927 | 25,044 |
| Installed | 15/16 | 837.187 | 1,652,930 | 1,501,743 | 126,836 | 24,351 |
| Prepared | 15/16 | 820.030 | 1,466,778 | 1,286,857 | 155,149 | 24,772 |

Of 60 accepted submissions, 40 added tests that ran and failed on the original code. The other 20 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 16 | 0.954× [0.892, 1.022] | 9 | 0.993× [0.870, 1.109] | 8 |
| Direct / Installed | Both passed | 15 | 0.965× [0.896, 1.036] | 9 | 1.005× [0.866, 1.128] | 8 |
| Direct / Prepared | All | 16 | 0.974× [0.891, 1.062] | 9 | 1.119× [0.999, 1.247] | 14 |
| Direct / Prepared | Both passed | 15 | 0.985× [0.894, 1.077] | 9 | 1.175× [1.081, 1.276] | 14 |
| Release / Installed | All | 16 | 1.037× [0.878, 1.237] | 10 | 1.059× [0.922, 1.228] | 11 |
| Release / Installed | Both passed | 15 | 1.046× [0.868, 1.266] | 10 | 1.051× [0.902, 1.239] | 10 |
| Installed / Prepared | All | 16 | 1.021× [0.943, 1.080] | 10 | 1.127× [1.002, 1.300] | 9 |
| Installed / Prepared | Both passed | 15 | 1.021× [0.937, 1.086] | 9 | 1.169× [1.037, 1.343] | 9 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 77.224 | 640.378 | 139.775 | 0.000 | 101 | 6 | 258,877 | 0 | 0 |
| Release | 78.241 | 686.229 | 139.468 | 0.000 | 106 | 16 | 251,399 | 16 | 29 |
| Installed | 68.945 | 663.178 | 145.458 | 0.000 | 95 | 5 | 255,471 | 16 | 14 |
| Prepared | 88.976 | 647.546 | 141.200 | 2.527 | 80 | 4 | 191,988 | 16 | 12 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 7.987 seconds and 16,407 tokens. The installed workflow spent 68.945 seconds before first actions and generated 24,351 output tokens. Of 15 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 15 | 5 | 722.823 | 748.993 | 1,474,123 | 1,466,588 |
| Prepared | 15 | 9 | 722.823 | 733.905 | 1,474,123 | 1,254,713 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 104 | 0 | 0.000 | 0.0% |
| Release | 108 | 6 | 22.872 | 2.6% |
| Installed | 100 | 2 | 4.802 | 0.6% |
| Prepared | 82 | 2 | 6.735 | 0.8% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | Fewer | 7 | +16.568 | -131,377 |
| Installed | Same | 6 | -6.229 | +19,610 |
| Installed | More | 3 | +28.103 | +123,903 |
| Prepared | Fewer | 14 | +9.834 | -242,173 |
| Prepared | More | 2 | +11.451 | +68,157 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 0 | 0 | 0 | 0 |
| Release | 0 | 0 | 0 | 1 |
| Installed | 0 | 0 | 0 | 0 |
| Prepared | 0 | 0 | 1 | 0 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [serilog #2247](https://github.com/serilog/serilog/pull/2247) | Direct | 1/1 | 33.085 [33.085, 33.085] | 66,612 [66,612, 66,612] |
|  | Release | 1/1 | 36.804 [36.804, 36.804] | 83,105 [83,105, 83,105] |
|  | Installed | 1/1 | 30.803 [30.803, 30.803] | 71,527 [71,527, 71,527] |
|  | Prepared | 1/1 | 27.622 [27.622, 27.622] | 48,211 [48,211, 48,211] |
| [FluentResults #215](https://github.com/altmann/FluentResults/pull/215) | Direct | 1/1 | 34.997 [34.997, 34.997] | 70,040 [70,040, 70,040] |
|  | Release | 1/1 | 50.076 [50.076, 50.076] | 89,439 [89,439, 89,439] |
|  | Installed | 1/1 | 33.255 [33.255, 33.255] | 61,098 [61,098, 61,098] |
|  | Prepared | 1/1 | 33.431 [33.431, 33.431] | 48,420 [48,420, 48,420] |
| [Result #275](https://github.com/ardalis/Result/pull/275) | Direct | 1/1 | 33.597 [33.597, 33.597] | 75,420 [75,420, 75,420] |
|  | Release | 1/1 | 41.478 [41.478, 41.478] | 118,044 [118,044, 118,044] |
|  | Installed | 1/1 | 33.778 [33.778, 33.778] | 94,630 [94,630, 94,630] |
|  | Prepared | 1/1 | 34.845 [34.845, 34.845] | 98,183 [98,183, 98,183] |
| [stateless #574](https://github.com/dotnet-state-machine/stateless/pull/574) | Direct | 1/1 | 38.322 [38.322, 38.322] | 70,706 [70,706, 70,706] |
|  | Release | 1/1 | 44.651 [44.651, 44.651] | 73,415 [73,415, 73,415] |
|  | Installed | 1/1 | 37.118 [37.118, 37.118] | 61,536 [61,536, 61,536] |
|  | Prepared | 1/1 | 59.875 [59.875, 59.875] | 67,475 [67,475, 67,475] |
| [FluentValidation #2375](https://github.com/FluentValidation/FluentValidation/pull/2375) | Direct | 1/1 | 36.570 [36.570, 36.570] | 69,404 [69,404, 69,404] |
|  | Release | 1/1 | 57.059 [57.059, 57.059] | 105,831 [105,831, 105,831] |
|  | Installed | 1/1 | 35.021 [35.021, 35.021] | 73,779 [73,779, 73,779] |
|  | Prepared | 1/1 | 30.560 [30.560, 30.560] | 50,580 [50,580, 50,580] |
| [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344) | Direct | 0/1 | 75.922 [75.922, 75.922] | 166,671 [166,671, 166,671] |
|  | Release | 0/1 | 84.717 [84.717, 84.717] | 210,120 [210,120, 210,120] |
|  | Installed | 0/1 | 88.194 [88.194, 88.194] | 186,342 [186,342, 186,342] |
|  | Prepared | 0/1 | 86.125 [86.125, 86.125] | 212,065 [212,065, 212,065] |
| [stateless #657](https://github.com/dotnet-state-machine/stateless/pull/657) | Direct | 1/1 | 62.822 [62.822, 62.822] | 129,729 [129,729, 129,729] |
|  | Release | 1/1 | 50.112 [50.112, 50.112] | 79,772 [79,772, 79,772] |
|  | Installed | 1/1 | 60.306 [60.306, 60.306] | 116,324 [116,324, 116,324] |
|  | Prepared | 1/1 | 56.163 [56.163, 56.163] | 81,926 [81,926, 81,926] |
| [Result #271](https://github.com/ardalis/Result/pull/271) | Direct | 1/1 | 68.576 [68.576, 68.576] | 171,022 [171,022, 171,022] |
|  | Release | 1/1 | 53.908 [53.908, 53.908] | 116,576 [116,576, 116,576] |
|  | Installed | 1/1 | 93.300 [93.300, 93.300] | 137,777 [137,777, 137,777] |
|  | Prepared | 1/1 | 92.600 [92.600, 92.600] | 141,823 [141,823, 141,823] |
| [nodatime #1928](https://github.com/nodatime/nodatime/pull/1928) | Direct | 1/1 | 48.536 [48.536, 48.536] | 95,666 [95,666, 95,666] |
|  | Release | 1/1 | 46.358 [46.358, 46.358] | 87,975 [87,975, 87,975] |
|  | Installed | 1/1 | 45.039 [45.039, 45.039] | 97,698 [97,698, 97,698] |
|  | Prepared | 1/1 | 42.129 [42.129, 42.129] | 77,002 [77,002, 77,002] |
| [CsvHelper #2275](https://github.com/JoshClose/CsvHelper/pull/2275) | Direct | 1/1 | 39.147 [39.147, 39.147] | 62,446 [62,446, 62,446] |
|  | Release | 1/1 | 40.092 [40.092, 40.092] | 75,728 [75,728, 75,728] |
|  | Installed | 1/1 | 39.024 [39.024, 39.024] | 62,804 [62,804, 62,804] |
|  | Prepared | 1/1 | 35.163 [35.163, 35.163] | 52,255 [52,255, 52,255] |
| [FluentValidation #2372](https://github.com/FluentValidation/FluentValidation/pull/2372) | Direct | 1/1 | 32.892 [32.892, 32.892] | 56,880 [56,880, 56,880] |
|  | Release | 1/1 | 63.582 [63.582, 63.582] | 125,271 [125,271, 125,271] |
|  | Installed | 1/1 | 31.337 [31.337, 31.337] | 56,684 [56,684, 56,684] |
|  | Prepared | 1/1 | 30.653 [30.653, 30.653] | 46,678 [46,678, 46,678] |
| [RulesEngine #758](https://github.com/microsoft/RulesEngine/pull/758) | Direct | 1/1 | 77.673 [77.673, 77.673] | 116,450 [116,450, 116,450] |
|  | Release | 1/1 | 64.190 [64.190, 64.190] | 138,880 [138,880, 138,880] |
|  | Installed | 1/1 | 93.323 [93.323, 93.323] | 201,472 [201,472, 201,472] |
|  | Prepared | 1/1 | 80.342 [80.342, 80.342] | 111,166 [111,166, 111,166] |
| [stateless #658](https://github.com/dotnet-state-machine/stateless/pull/658) | Direct | 1/1 | 66.368 [66.368, 66.368] | 168,952 [168,952, 168,952] |
|  | Release | 1/1 | 63.236 [63.236, 63.236] | 143,139 [143,139, 143,139] |
|  | Installed | 1/1 | 68.112 [68.112, 68.112] | 139,067 [139,067, 139,067] |
|  | Prepared | 1/1 | 68.286 [68.286, 68.286] | 146,931 [146,931, 146,931] |
| [FluentResults #221](https://github.com/altmann/FluentResults/pull/221) | Direct | 1/1 | 35.310 [35.310, 35.310] | 76,842 [76,842, 76,842] |
|  | Release | 1/1 | 30.633 [30.633, 30.633] | 56,997 [56,997, 56,997] |
|  | Installed | 1/1 | 30.458 [30.458, 30.458] | 56,838 [56,838, 56,838] |
|  | Prepared | 1/1 | 31.531 [31.531, 31.531] | 60,798 [60,798, 60,798] |
| [RulesEngine #760](https://github.com/microsoft/RulesEngine/pull/760) | Direct | 1/1 | 60.284 [60.284, 60.284] | 131,212 [131,212, 131,212] |
|  | Release | 1/1 | 91.429 [91.429, 91.429] | 146,822 [146,822, 146,822] |
|  | Installed | 1/1 | 60.698 [60.698, 60.698] | 114,486 [114,486, 114,486] |
|  | Prepared | 1/1 | 60.795 [60.795, 60.795] | 125,532 [125,532, 125,532] |
| [nodatime #1930](https://github.com/nodatime/nodatime/pull/1930) | Direct | 1/1 | 54.644 [54.644, 54.644] | 112,742 [112,742, 112,742] |
|  | Release | 1/1 | 49.471 [49.471, 49.471] | 99,730 [99,730, 99,730] |
|  | Installed | 1/1 | 57.421 [57.421, 57.421] | 120,868 [120,868, 120,868] |
|  | Prepared | 1/1 | 49.910 [49.910, 49.910] | 97,733 [97,733, 97,733] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

| Submission | Grade | Timed tests | Agent tests | Upstream | Errors |
| --- | --- | ---: | ---: | ---: | ---: |
| guard344-1-release | upstream | 812/812 | 812/812 | 953/957 | — |
| guard344-1-installed | upstream | 814/814 | 814/814 | 953/957 | — |
| guard344-1-prepared | upstream | 811/811 | 811/811 | 953/957 | — |
| guard344-1-direct | upstream | 812/812 | 812/812 | 953/957 | — |

## Sensitivity to GuardClauses #344

This secondary analysis drops the whole ambiguous request from every arm. All other attempts remain, including failures. The original totals above stay unchanged.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 15/15 | 722.823 | 1,474,123 | 1,346,545 | 107,573 | 20,005 |
| Release | 15/15 | 783.079 | 1,540,724 | 1,411,709 | 106,679 | 22,336 |
| Installed | 15/15 | 748.993 | 1,466,588 | 1,331,547 | 113,628 | 21,413 |
| Prepared | 15/15 | 733.905 | 1,254,713 | 1,091,672 | 141,128 | 21,913 |

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 15 | 0.965× [0.896, 1.036] | 9 | 1.005× [0.866, 1.128] | 8 |
| Direct / Installed | Both passed | 15 | 0.965× [0.896, 1.036] | 9 | 1.005× [0.866, 1.128] | 8 |
| Direct / Prepared | All | 15 | 0.985× [0.894, 1.077] | 9 | 1.175× [1.081, 1.276] | 14 |
| Direct / Prepared | Both passed | 15 | 0.985× [0.894, 1.077] | 9 | 1.175× [1.081, 1.276] | 14 |
| Release / Installed | All | 15 | 1.046× [0.868, 1.266] | 10 | 1.051× [0.902, 1.239] | 10 |
| Release / Installed | Both passed | 15 | 1.046× [0.868, 1.266] | 10 | 1.051× [0.902, 1.239] | 10 |
| Installed / Prepared | All | 15 | 1.021× [0.937, 1.086] | 9 | 1.169× [1.037, 1.343] | 9 |
| Installed / Prepared | Both passed | 15 | 1.021× [0.937, 1.086] | 9 | 1.169× [1.037, 1.343] | 9 |
