---
name: editbear
description: Inspect and edit C# and VB.NET on Windows.
---

Skip inspection for clear edits. Apply and build in one call.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs --in 'Read(int)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

Group wildcard `--preview` and lookups in one call (`inspect A.cs 'Read(int)' --around TEXT`, `--help change-signature`).

For whitespace edits with `--replace`, include nearby code in both arguments.

Batch edits with `--next`, C# refactors with `--then`. Include callers. `extract-enums` writes immediately. Stop on access or encryption errors.

Use `move-tests A.cs One Two B.cs --preview` for C# tests or `move-file A.cs Tests/A.cs --preview` for a whole file. Preview `delete-files A.cs B.vb --preview` before permanent removal. Use explicit paths.

Check verified paths. After writes, end the final reply with the timed 🐻 line. Report builds/tests separately.
