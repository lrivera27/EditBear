# Comparing two skills on the same build

The [preceding round](../confirmation/README.md) uncovered 15 rejected edit commands in ten sessions with the short skill. Seven reported an unresolved xUnit attribute as the first compiler error. Agents sometimes resubmitted most of a command, then used an ordinary patch anyway. In the same round, the preceding version encountered three rejected edit commands. That comparison changed both code and skill.

This follow-up asks whether **separating custom code from repetitive edits in the instructions** reduces rejection, elapsed time and total tokens while maintaining correctness. It changes only the installed skill. The [new revision](https://github.com/lrivera27/EditBear/commit/a19ce9dce5d7b6420bf46a7e9a25349f08daca12) and [short version](https://github.com/lrivera27/EditBear/commit/4f34b75ea7bde56869919464063e975fba3b1725) have identical production source and command references. The managed DLL hashes differ because the CLI embeds its skill for project setup.

## Fixed comparison

Use the [same 16 requests](tasks.json), [test controls](controls.json), model, per-process skill settings and [balanced order](plan.json) as the [previous round](../confirmation/protocol.md). Start four new processes, each with a clean checkout, for each PR. No earlier timing or model output enters these 64 observations. The two assisted versions receive the same invocation instructions. Only the skill text changes. Prepared also receives automatic source excerpts.

| Workflow | Configuration |
|---|---|
| Direct | Ordinary shell, scripts and patches, without EditBear |
| Release | EditBear with the short skill from 4f34b75 |
| Installed | EditBear with the revised skill |
| Prepared | Installed plus excerpts from `focus --task`, charging for their time and input |

The revised skill starts bug fixes and features with EditBear discovery. It recommends one ordinary patch for handwritten logic and new tests. It reserves checked EditBear writes for mechanical work such as repeated substitutions and signature changes. Both versions retain compiler checks and file protections. Count every scheduled attempt even when no EditBear write occurred. Report calls, sessions with tool use, sessions with verified writes and the [same rejection diagnostics](../../../eng/codex_trials/pr_refusals.py) as before.

## Interpretation

The user-facing comparison is direct versus installed. The short skill versus installed tests the wording change. Prepared versus installed checks the cost of automatically supplying excerpts. Retain the [original grading and timing boundaries](../protocol.md#how-an-attempt-is-graded) and the [same resampling method](../protocol.md#decision-and-audit). Compare total elapsed time and total tokens across all attempts and on pairs that both passed. Report uncertainty across PRs and the fraction of correct solutions separately.

A reduction in rejected commands can come from attempting fewer checked writes. Report both. Fewer rejections alone do not demonstrate faster coding. A 100× claim still requires correct work with at most one hundredth of both the direct time and tokens. This set informed development and uses one attempt per workflow and PR. The result describes these tasks and cannot support a general claim. Keep every earlier result available.
