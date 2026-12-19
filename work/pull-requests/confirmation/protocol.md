# Final comparison on the 16 public PRs

The [additional PRs](../validation/protocol.md) exposed a search failure on both Noda Time requests. One unrelated file contained bytes that could not be decoded as UTF-8. A read-only lookup for `Between*` also failed even though the test project had 41 matching declarations. Earlier sessions sometimes spent extra calls gathering context, and several edits introduced a type without an import.

The [final revision](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) warns and skips unsupported encodings for `focus` only. Real I/O failures still stop the operation. Edits still require the same checks. The revision supports bounded read-only method patterns and shortens the skill, including advice to combine reads and qualify new types. This study tests the combined workflow. It cannot isolate the effects of individual changes.

## What is fixed before the next model call

Use the [same issue descriptions](tasks.json), [same source trees and regression checks](controls.json), and original order within each eight-request set. The first eight are from the [first study](../protocol.md). The remaining eight come from the [follow-up](../validation/protocol.md). GuardClauses #344 keeps the original description. The [clarification experiment](../diagnostics.md) remains separate.

Run one round of four workflows on every PR for **64 fresh sessions**, each in a new process and checkout. Each workflow occupies each position four times in the [schedule](plan.json). All 16 requests have been used before, including two that exposed the search failure. Treat these results as a check on known tasks. A single round cannot estimate run-to-run variation on any individual request.

| Workflow | What Codex receives |
|---|---|
| Direct | Source, issue and test command with ordinary editing tools |
| Release | The same material plus the [preceding revision](https://github.com/lrivera27/EditBear/commit/7f494f5c2d5d62bfcc3085aeaece7783d214b493) and its skill |
| Installed | The same setup with the [final revision](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) and its skill |
| Prepared | Installed plus automatic `focus --task` excerpts from the unedited checkout, charging for preparation and prompt tokens |

The main comparison is **direct versus installed**. The other two arms show whether the preceding build or preloading the excerpt changes the cost. Keep the same CLI model and reasoning effort, Windows shell, per-process skill settings, control checks, grading rules and time boundaries as the [follow-up](../validation/protocol.md). The model gets neither the upstream solution nor its regression tests.

Report the elapsed time and the sum of cached input, uncached input and output tokens. Include all attempts. Also compare pairs in which both solutions passed. For the 95% intervals, resample the 16 whole requests 10,000 times with the [original procedure](../protocol.md#decision-and-audit). A 100× result requires passing work, elapsed time no more than one hundredth of direct and total tokens no more than one hundredth of direct. Results on any earlier build remain in their own reports.
