# Replaying the GuardClauses edits

On [GuardClauses #344](https://github.com/ardalis/GuardClauses/pull/344), the [first revision](https://github.com/lrivera27/EditBear/commit/220fdc5ac9fb382eec73dc87dc4df33360fa7848) refused an entire batch because two target files contained conditional directives. The [next revision](https://github.com/lrivera27/EditBear/commit/7f494f5c2d5d62bfcc3085aeaece7783d214b493) checked the branches and verified all 140 replacements across ten files in **824 ms** with the managed CLI. A different proposal had a real compiler error. EditBear rejected it before changing any files.

This exercise isolates the first edit of a longer solution. The agent still needed to finish forwarding the new argument, add tests and resolve an ambiguous exception requirement. See the [whole-session results](README.md) for the cost of solving the request.

## Identical requests on both revisions

The [replay script](../../eng/codex_trials/pr_retries.py) reconstructs the arguments generated in two sessions from the [original study](first-study.md). It expands the loops from the parent source. It never executes recorded shell text. The first request comes from `guard344-1-installed`. The second comes from `guard344-2-prepared`. The script attempts each as one batch.

Times are milliseconds for three trials on fresh copies of the [original tree](https://github.com/ardalis/GuardClauses/tree/04f04876641f683e468305e28ae0ba0edf0cf033). We reversed the order in the second round. Measurements include process startup through exit and exclude workspace preparation and the independent tree comparison.

| Request | Revision | Result | Managed runs | Median | Windows native runs | Median |
|---|---|---|---|---:|---|---:|
| First | 220fdc5 | Refused conditional code | 170.8, 166.0, 164.8 | 166.0 | 104.5, 98.8, 99.1 | 99.1 |
| First | 7f494f5 | Verified ten files | 824.0, 840.5, 807.2 | 824.0 | 359.1, 356.1, 361.1 | 359.1 |
| Second | 220fdc5 | Refused conditional code | 167.7, 169.9, 162.4 | 167.7 | 102.8, 99.6, 101.2 | 101.2 |
| Second | 7f494f5 | Refused CS0246 | 412.1, 433.6, 415.1 | 415.1 | 173.6, 170.7, 161.9 | 170.7 |

The short times on the first revision measure how quickly it stopped. It left the task for the agent to retry. Every refusal preserved all original bytes.

## Measuring batching separately

The first request produced the same intermediate result three different ways on the new revision. The replay verifies the ten paths, replacement total and digest of the entire resulting tree against a separate replay of the original PowerShell operation. The script checks that preview leaves the tree unchanged.

| Form | Managed runs in ms | Median | Windows native runs in ms | Median |
|---|---|---:|---|---:|
| Ten launches | 7,942.4, 7,983.6, 7,957.2 | 7,957.2 | 3,326.0, 3,297.8, 3,320.2 | 3,320.2 |
| One batch with exact per-file counts | 824.0, 840.5, 807.2 | 824.0 | 359.1, 356.1, 361.1 | 359.1 |
| Grouped preview and apply | 1,635.6, 1,644.1, 1,668.1 | 1,644.1 | 712.7, 700.0, 716.0 | 712.7 |

When the exact counts were already available, a single launch was 9.66× as fast as ten launches on the managed build and 9.25× as fast on Windows native. These factors compare two ways of using the same build. The grouped form discovers uneven counts in a preview. Its apply command takes 46 arguments compared with 127 for the expanded per-file batch. An agent can generate arguments using loops, so argument counts do not measure model tokens.

All three paths produced the intermediate tree digest `5d98375b374a41e4afcd161de52b969e80249a455a30eb5a768a027b036d7765`. The script includes the exact changes for both proposals. [Reproduction instructions](reproduce.md#recreate-the-cli-inputs) include the managed invocation. To repeat the native timings, publish both full development checkouts with the Native profile for win-x64 and pass the executable paths as `--first` and `--final`. The portable download remains source only.

We repeated the same checks once on the [shipping build](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) while the upstream control suites were running. Both managed and native checks again passed. The managed CLI took 999.5 ms for one batch, 9,743.3 ms for ten launches and 1,897.3 ms for grouped preview and apply. Native times were 468.8, 4,662.9 and 1,085.7 ms. These single observations check that the results survived the search changes. They are separate from the three-round timing comparison.
