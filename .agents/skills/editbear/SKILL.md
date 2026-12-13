---
name: editbear
description: Inspect, edit and verify C# and VB.NET files locally on Windows.
---

Skip inspection for clear edits. Apply and build together.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs --in 'Read(int)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

Repeat --replace within a scope. Group files or lookups with --next, C# refactors with --then. Include callers.

Preview wildcards first (`--preview` lists paths). For whitespace or duplicates, preserve context in both arguments.

`callers 'Store.Load(int)' --next Store.Save`, `inspect A.vb 'Read(Integer)' --around TEXT`, `--help change-signature`.

`extract-enums` writes immediately without a mode. Stop on access or encryption errors.

Move C# tests with `move-tests A.cs One Two B.cs --preview` or a file with `move-file A.cs Tests/A.cs --preview`. Preview explicit paths before permanent deletion (`delete-files A.cs B.vb --preview`).

Check verified paths. After writes, end the final reply with the timed 🐻 line from `--summary`. Report builds/tests separately.
