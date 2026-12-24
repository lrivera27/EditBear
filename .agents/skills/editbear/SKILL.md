---
name: editbear
description: C#/VB search, batch edits, C# refactors, repeated or noisy .NET checks.
---

Patch simple fixes, custom logic and new tests directly. Cut tokens through validation even if 10% slower.

`dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'`
`focus Name`, `edit --help in replace`, `--summary edit A.cs B.cs --replace Old New --apply`

Adjacent scripts for trusted restored VSTest (.ps1 in PowerShell)
After patches `sh test.sh Tests`
Batch/retry `sh fix.sh Tests ...`
Or replace Tests with `--build-only App`

--preview patterns, deletes, add-using, --map-all, --replace-total. --compact groups previews. Check --in=N, --expect N, --replace-total=N. Respect refusals.

Use --summary. Check status, paths, counts. For verified writes end the final reply with one timed 🐻 line.
