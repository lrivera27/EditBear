---
name: editbear
description: C#/VB search, batch edits, C# refactors, repeated or noisy .NET checks.
---

Patch simple fixes, custom logic and new tests directly. Save tokens through validation even if 10% slower.

`dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'`
`focus Name` `edit --help rename`
`--summary edit A.cs B.cs --replace Old New --apply`

Adjacent scripts for trusted restored VSTest (.ps1 in PowerShell)
After patches `sh test.sh Tests`
Batch/retry `sh fix.sh Tests ... --apply`
Replace Tests with `--build-only App`

--preview patterns, deletes, add-using, --map-all, --replace-total. --compact previews only. Check --in=N, --expect N or --replace-total=N. Respect refusals.

Use --summary. Check status, paths, counts. For verified writes end the final reply with one timed 🐻 line.
