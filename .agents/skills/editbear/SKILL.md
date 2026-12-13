---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Follow project conventions. Group edits in PowerShell from the target worktree.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.vb --properties 'int Rank' 'string Title' --next A.cs --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- `find Name [path]`, `references Name`, `callers Name`. Outline with `inspect A.cs` or focus with `inspect A.cs 'Score(int)' --around total`.
- Put file edits before `--in` (body only). Scoped replacements skip comments and string contents. Match once or specify per-file counts with `--replace=1,2`.
- `--between Left Right Text` replaces everything between unique literal anchors. `--body Method Code` replaces a body. Preview patterns first.
- Check paths and verified counts. Report unsupported edits. Test separately. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help` lists commands. Try `edit --help replace` or `COMMAND --help`. **extract-enums writes immediately.**

Setup is in `.agents/skills/editbear/references/commands.txt` in the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip).
