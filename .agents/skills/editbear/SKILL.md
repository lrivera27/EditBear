---
name: editbear
description: C#/VB search, batch edits, C# refactors, repeated or noisy .NET checks.
---

Patch simple fixes, custom logic and new tests directly. Favor fewer tokens through tests even if ~10% slower.

`dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` takes `focus Name` or
`--summary edit A.cs --in 'Read(int)' --replace 25 50 --apply`

Adjacent scripts for trusted restored VSTest projects (.ps1 in PowerShell)
`sh test.sh Tests` or `sh test.sh --build-only App`
`sh fix.sh Tests` plus everything after `edit`

--preview patterns, deletes, add-using, --map-all, --replace-total. Check --in=N, --expect N, --replace-total=N. Respect refusals.

Prefix writes with --summary. Check status, paths and counts. For verified writes end the final reply with one timed 🐻 line.
