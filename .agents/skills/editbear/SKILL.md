---
name: editbear
description: Inspect, edit and verify C# and VB.NET files locally on Windows.
---

Skip inspection for clear edits. Apply and build together.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs --in 'Read(int)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

Group related edits. Repeat --replace within a scope. Use --next between files, --then between C# refactors. Include callers.

Preview wildcards first (`--preview` lists paths). For whitespace or duplicates, preserve context in both arguments.

Group lookups (`inspect A.vb 'Read(Integer)' --around TEXT`, `callers 'Store.Load(int)'`, `--help change-signature`).

`extract-enums` writes immediately without a mode. Stop on access or encryption errors.

Move C# tests with `move-tests A.cs One Two B.cs --preview` or a file with `move-file A.cs Tests/A.cs --preview`. Preview explicit paths before permanent deletion (`delete-files A.cs B.vb --preview`).

Check verified paths. After writes, end the final reply with the timed 🐻 line from `--summary`. Report builds/tests separately.
