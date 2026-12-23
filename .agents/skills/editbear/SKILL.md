---
name: editbear
description: C#/VB.NET searches and batch edits, C# refactors, .NET test reports.
---

Favor fewer tokens through validation even if ~10% slower. Patch simple fixes, custom logic and new tests directly.

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with `focus Name` or
`--summary edit A.cs --in 'Read(int)' --replace 25 50 --apply`

`--preview` patterns, deletes, `add-using`, `--map-all`, whole-file `--replace-total`. Check `--in=N`, `--expect N`, `--replace-total=N`. Respect refusals.

Prefix writes with `--summary`. Check status, paths and counts. For verified writes, end the final reply with one timed 🐻 line.

Test separately. For restored VSTest use `test.ps1` or `sh test.sh` beside the CLI after either route.
