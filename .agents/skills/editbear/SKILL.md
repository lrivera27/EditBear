---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Follow project conventions. Group files in PowerShell. Use declared types, real paths and a case-sensitive search term from the task for TEXT.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs 'Read(int)' --around TEXT B.vb 'Read(Integer)' --around TEXT
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs --in 'Read(int)' --replace OLD NEW --next B.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- Every edit needs `--apply` or `--preview`. Apply clear edits and build in one call. Preview patterns first. Group paths before shared flags.
- `find Name [path]`, `references Name`, `callers Name`, `inspect A.cs` for an outline.
- `--in` scopes to the body. Scoped replacements skip comments and string contents. Match once or use per-file counts `--replace=1,2`.
- `--between Left Right Text` replaces everything between unique literal anchors. `--body Method Code` replaces a body.
- Check paths and verified counts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help` lists commands. Try `edit --help replace`. **extract-enums writes immediately.**

Setup is in `.agents/skills/editbear/references/commands.txt` in the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip).
