---
name: editbear
description: C#/VB search, batch edits, C# refactors, repeated or noisy .NET checks.
---

Patch simple fixes, custom logic and new tests directly. Prefer fewer tokens through tests even if 10% slower.

`dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'`
`focus Name` or `--summary edit A.cs B.cs --replace 25 50 --apply`

Adjacent scripts for trusted restored VSTest (.ps1 in PowerShell)
`sh test.sh Tests` or `sh test.sh --build-only App`
`sh fix.sh Tests` + batch/retry edits

--preview patterns, deletes, add-using, --map-all, --replace-total. Large previews support edit --compact. Check --in=N, --expect N, --replace-total=N. Respect refusals.

Writes need --summary. Check status, paths, counts. For verified writes end the final reply with one timed 🐻 line.
