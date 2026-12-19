# Session measurements

All scheduled attempts enter the totals, including unsuccessful submissions. Tokens include cached input once. Reasoning tokens are part of output.

| Workflow | Passed | Seconds | Total tokens | Cached input | Uncached input | Output |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 24/24 | 1,201.006 | 2,432,093 | 2,219,341 | 180,241 | 32,511 |
| Release | 22/24 | 1,270.728 | 2,567,326 | 2,315,492 | 217,437 | 34,397 |
| Installed | 24/24 | 1,311.600 | 2,769,076 | 2,520,684 | 212,780 | 35,612 |
| Prepared | 24/24 | 1,307.595 | 2,736,424 | 2,499,567 | 201,141 | 35,716 |

Of 94 accepted submissions, 71 added tests that ran and failed on the original code. The other 23 produced compilation errors on that code.

## Matched comparisons

A ratio above 1 favors the second workflow. Wins count strictly lower individual values for the second workflow. Intervals show the middle 95% of 10,000 resamples of entire pull requests. All rounds of each selected PR stay together. No interval is shown for a single PR.

| Ratio | Include | Pairs | Time | Time wins | Tokens | Token wins |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Direct / Installed | All | 24 | 0.916× [0.872, 0.971] | 7 | 0.878× [0.813, 0.946] | 6 |
| Direct / Installed | Both passed | 24 | 0.916× [0.872, 0.971] | 7 | 0.878× [0.813, 0.946] | 6 |
| Direct / Prepared | All | 24 | 0.918× [0.857, 0.998] | 12 | 0.889× [0.798, 1.002] | 9 |
| Direct / Prepared | Both passed | 24 | 0.918× [0.857, 0.998] | 12 | 0.889× [0.798, 1.002] | 9 |
| Release / Installed | All | 24 | 0.969× [0.937, 1.003] | 9 | 0.927× [0.884, 0.966] | 6 |
| Release / Installed | Both passed | 22 | 0.952× [0.930, 0.979] | 7 | 0.921× [0.878, 0.964] | 5 |
| Installed / Prepared | All | 24 | 1.003× [0.978, 1.033] | 12 | 1.012× [0.962, 1.081] | 14 |
| Installed / Prepared | Both passed | 24 | 1.003× [0.978, 1.033] | 12 | 1.012× [0.962, 1.081] | 14 |

## Where time went

Values in the first four columns after the workflow are seconds summed over sessions. The first action is the first recorded shell or patch event. That interval overlaps with time outside actions and includes preparation when present. Outside actions excludes preparation and the union of shell and patch intervals. It includes startup, model activity, network waits, and final reporting. Test commands include whole shell intervals mentioning dotnet test, including conditional commands. These columns are diagnostics and must not be added together.

| Workflow | To first action | Outside actions | Test commands | Prep | Actions | Failed | Output chars | Used tool | Verified files |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 114.023 | 927.001 | 245.219 | 0.000 | 147 | 9 | 427,239 | 0 | 0 |
| Release | 110.678 | 978.753 | 246.921 | 0.000 | 157 | 12 | 490,930 | 24 | 10 |
| Installed | 112.942 | 1,015.109 | 248.882 | 0.000 | 162 | 16 | 425,354 | 24 | 10 |
| Prepared | 143.667 | 1,006.320 | 249.022 | 3.397 | 156 | 22 | 328,630 | 24 | 8 |

Actions are recorded shell commands and patches. Failed actions use the reported status and shell exit code. A successful last command can obscure a refused edit in the same shell. Used tool counts sessions with an EditBear command or automatically attached excerpts. Verified files counts reported writes, including repeats.

For the direct totals, the 100× targets were at most 12.010 seconds and 24,320 tokens. The installed workflow spent 112.942 seconds before first actions and generated 35,612 output tokens. Of 24 pairs that passed in both workflows, 0 met both targets on the individual pair.

## Successful pairs

Each row keeps the PR and round only when both direct and the named workflow passed. Won both means the assisted session used less time and fewer total tokens. Different rows can include different pairs.

| Workflow | Pairs | Won both | Direct seconds | Assisted seconds | Direct tokens | Assisted tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Installed | 24 | 4 | 1,201.006 | 1,311.600 | 2,432,093 | 2,769,076 |
| Prepared | 24 | 8 | 1,201.006 | 1,307.595 | 2,432,093 | 2,736,424 |

## Editor time and extra calls

These exploratory diagnostics use the CLI’s `tool_call` events. The command and patch counts above come from separate event types. A single tool call can launch several commands. EditBear seconds include preparation and the union of whole shell intervals mentioning `EditBear.dll`, including other work in those commands. This can overstate time spent inside EditBear. The write column counts sessions with at least one reported verification.

| Workflow | Tool calls | Sessions with verified writes | EditBear seconds | Share of time |
| --- | ---: | ---: | ---: | ---: |
| Direct | 158 | 0 | 0.000 | 0.0% |
| Release | 163 | 5 | 7.941 | 0.6% |
| Installed | 176 | 7 | 7.721 | 0.6% |
| Prepared | 167 | 5 | 10.835 | 0.8% |

For each assisted workflow, group all matched attempts by how many tool calls Codex made relative to direct editing. Positive numbers mean the assisted workflow cost more across the group. Complex solutions, long outputs and retries can all increase calls and token counts together. This comparison cannot estimate the causal effect of removing a call.

| Workflow | Tool calls vs direct | Pairs | Change in seconds | Change in tokens |
| --- | --- | ---: | ---: | ---: |
| Installed | Fewer | 3 | -10.305 | -53,274 |
| Installed | Same | 9 | +22.729 | +12,817 |
| Installed | More | 12 | +98.170 | +377,440 |
| Prepared | Fewer | 9 | -18.056 | -181,446 |
| Prepared | Same | 2 | -1.708 | +15,121 |
| Prepared | More | 13 | +126.353 | +470,656 |

## Repeated lookups and refusals

These counts come from command text and output, independent of the final shell exit code. The host skill columns count references to workstation skill files in recorded commands. Ambiguities count EditBear commands reporting more than one candidate. Conditional refusals count commands reporting a conditional compilation diagnostic. Raw command text stays private.

| Workflow | Host skill sessions | Host skill commands | Ambiguities | Conditional refusals |
| --- | ---: | ---: | ---: | ---: |
| Direct | 0 | 0 | 0 | 0 |
| Release | 0 | 0 | 0 | 0 |
| Installed | 0 | 0 | 0 | 0 |
| Prepared | 0 | 0 | 1 | 0 |

## Per-request variation

| Pull request | Workflow | Passed | Median seconds [range] | Median tokens [range] |
| --- | --- | ---: | ---: | ---: |
| [nodatime #1928](https://github.com/nodatime/nodatime/pull/1928) | Direct | 3/3 | 48.396 [46.416, 48.402] | 84,980 [82,589, 101,448] |
|  | Release | 3/3 | 49.603 [48.981, 50.666] | 97,314 [71,117, 98,698] |
|  | Installed | 3/3 | 51.706 [49.118, 52.285] | 106,250 [83,836, 110,958] |
|  | Prepared | 3/3 | 49.569 [49.158, 52.619] | 109,827 [99,584, 125,653] |
| [CsvHelper #2275](https://github.com/JoshClose/CsvHelper/pull/2275) | Direct | 3/3 | 44.557 [37.999, 45.662] | 78,342 [59,845, 86,402] |
|  | Release | 3/3 | 44.456 [40.665, 44.901] | 78,814 [77,424, 92,599] |
|  | Installed | 3/3 | 49.693 [40.552, 51.329] | 103,259 [65,015, 108,907] |
|  | Prepared | 3/3 | 41.109 [37.379, 66.654] | 64,746 [54,143, 163,544] |
| [FluentValidation #2372](https://github.com/FluentValidation/FluentValidation/pull/2372) | Direct | 3/3 | 34.790 [32.717, 35.855] | 70,998 [56,956, 71,494] |
|  | Release | 3/3 | 35.604 [32.576, 36.737] | 68,682 [56,851, 70,604] |
|  | Installed | 3/3 | 33.786 [33.381, 34.820] | 57,835 [57,403, 69,186] |
|  | Prepared | 3/3 | 30.281 [28.839, 34.368] | 46,092 [34,404, 59,282] |
| [RulesEngine #758](https://github.com/microsoft/RulesEngine/pull/758) | Direct | 3/3 | 63.437 [55.016, 64.886] | 115,823 [115,792, 127,889] |
|  | Release | 1/3 | 75.138 [73.529, 77.072] | 157,193 [156,440, 159,062] |
|  | Installed | 3/3 | 74.921 [60.547, 81.527] | 161,371 [156,310, 168,177] |
|  | Prepared | 3/3 | 80.854 [62.103, 84.627] | 173,330 [127,795, 211,982] |
| [stateless #658](https://github.com/dotnet-state-machine/stateless/pull/658) | Direct | 3/3 | 65.879 [62.360, 66.763] | 171,512 [162,694, 176,987] |
|  | Release | 3/3 | 69.546 [66.340, 82.123] | 163,798 [140,128, 197,426] |
|  | Installed | 3/3 | 78.490 [73.753, 81.536] | 171,602 [170,966, 194,500] |
|  | Prepared | 3/3 | 80.218 [77.396, 81.268] | 180,861 [164,429, 195,738] |
| [FluentResults #221](https://github.com/altmann/FluentResults/pull/221) | Direct | 3/3 | 33.400 [33.399, 34.858] | 67,845 [67,589, 68,257] |
|  | Release | 3/3 | 30.014 [29.413, 31.709] | 57,045 [57,035, 57,310] |
|  | Installed | 3/3 | 32.728 [32.369, 32.734] | 70,478 [69,303, 71,381] |
|  | Prepared | 3/3 | 33.025 [31.052, 35.276] | 71,375 [59,322, 83,737] |
| [RulesEngine #760](https://github.com/microsoft/RulesEngine/pull/760) | Direct | 3/3 | 60.747 [59.151, 65.437] | 90,647 [83,333, 155,102] |
|  | Release | 3/3 | 60.139 [54.318, 69.780] | 123,993 [93,461, 178,758] |
|  | Installed | 3/3 | 60.625 [60.546, 63.929] | 128,750 [127,973, 148,329] |
|  | Prepared | 3/3 | 58.720 [57.525, 62.461] | 124,687 [118,355, 125,258] |
| [nodatime #1930](https://github.com/nodatime/nodatime/pull/1930) | Direct | 3/3 | 52.000 [51.182, 57.697] | 104,633 [103,211, 127,725] |
|  | Release | 3/3 | 56.511 [53.072, 57.835] | 112,518 [88,063, 112,993] |
|  | Installed | 3/3 | 59.498 [52.674, 69.053] | 127,282 [112,308, 127,697] |
|  | Prepared | 3/3 | 57.046 [55.937, 60.111] | 111,469 [102,729, 128,082] |

## Submissions that missed at least one check

Test counts are passes divided by non-skipped tests. A dash means no applicable count or compiler error code was recorded. The two independent runs use the submitted tests and the upstream tests respectively.

| Submission | Grade | Timed tests | Agent tests | Upstream | Errors |
| --- | --- | ---: | ---: | ---: | ---: |
| endo758-2-release | upstream | 200/200 | 200/200 | — | CS1061 |
| endo758-3-release | upstream | 200/200 | 200/200 | — | CS1061 |
