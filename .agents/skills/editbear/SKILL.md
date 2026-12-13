---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Use actual paths and declared types. Replace TEXT with a case-sensitive term from the task.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs B.cs --in 'Read(int)' --around TEXT --next C.vb --in 'Read(Integer)' --around TEXT
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.cs --in 'Read(int)' --replace OLD NEW --next C.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- End `edit` with `--apply` to write and build in one call. Use `--preview` first for patterns.
- `find Name [path]`, `references Name`, `callers Name`, `inspect A.cs` for an outline.
- `--in` replacements skip comments and string contents in the body. Match once or use per-file counts `--replace=1,2`.
- `--between Left Right Text` replaces everything between unique literal anchors. `--body Method Code` replaces a body.
- Check paths and verified counts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help`, `edit --help replace`. **extract-enums writes immediately.**

Setup is in `.agents/skills/editbear/references/commands.txt` in the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip).
