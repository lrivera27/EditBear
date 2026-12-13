---
name: editbear
description: Inspect and edit C# and VB.NET on Windows.
---

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs B.vb --in Read --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

Use `inspect A.cs Read --around TEXT` for context, `--help change-signature refactor` for examples. Group edits with `--next` and refactors with `--then`. Include callers. Preview wildcards. `extract-enums` writes immediately. Stop on access or encryption errors.

Prefix writes with `--summary`. Check paths. After verified writes, end the final reply with one 🐻 EditBear line naming changes, total writes and summed times. Report builds and tests separately.
