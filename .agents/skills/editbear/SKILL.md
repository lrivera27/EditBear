---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

For explicit files, skip `--preview` once the target is clear. `--apply` checks all groups before writing and verifies written bytes.

Use two PowerShell calls. Inspect if needed, then apply and build together. Use declared types and replace TEXT with a case-sensitive term from the task.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs B.cs --in 'Read(int)' --around TEXT --next C.vb --in 'Read(Integer)' --around TEXT
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.cs --in 'Read(int)' --replace OLD NEW --next C.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- Preview wildcards first. Resolve ambiguous targets before applying.
- `find Name [path]`, `references Name`, `callers Name`, `inspect A.cs` for an outline.
- `--in` replacements skip comments and string contents in the body. Match once or use per-file counts `--replace=1,2`.
- `--between Left Right Text` replaces everything between unique literal anchors. `--body Method Code` replaces a body.
- Check paths and verified counts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help`, `edit --help replace`. **extract-enums writes immediately.**

Setup is in `.agents/skills/editbear/references/commands.txt` in the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip).
