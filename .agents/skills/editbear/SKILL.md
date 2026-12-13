---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Skip `--preview` for clear, explicit files. Preview wildcards first. `--apply` checks all groups before writing and verifies bytes.

Use two PowerShell calls. Inspect if needed, then apply and build together. Use declared types and a case-sensitive task term for TEXT.

During inspection request examples only for needed commands, e.g. `--help change-calls rename`. Gate each step on success.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs B.cs --in 'Read(int)' --around TEXT --next C.vb --in 'Read(Integer)' --around TEXT
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs B.cs --in 'Read(int)' --replace OLD NEW --next C.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Prefix writes with `--summary`. After all work, report build and test results separately, then end the final reply with one 🐻 EditBear line. Copy the verified summary, naming the actual change if the action is generic. For multiple commands combine their outcomes and sum verified writes and times. Count repeated files once or say “writes”. Exclude previews, failures, retries that wrote nothing and other tools. Never invent timings. Skip the line without verified writes.

- Use the new `--in` signature after `change-signature`. `add-dependency` updates callers. `implement` generates classes. `propagate` before `extract-interface`.
- `definitions Name [path]` lists declarations. `find` includes uses. Bare names give candidates. For C# use `callers 'Type.Method(int)'` or `references Type.Member` for bound uses.
- `rename Type.Member NewName --preview` includes related contracts and overrides. Use a namespace to disambiguate. Include all callers under the root. Check incomplete searches before editing.
- `--in` skips comments and string contents. Match once or set per-file counts `--replace=1,2`.
- `--between Left Right Text` replaces text between unique anchors. `--body Method Code` replaces a body.
- Check paths and verified counts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help` lists commands. Details via `COMMAND --help`. **extract-enums writes immediately.**

Build the extracted [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) with .NET 10 (`dotnet build`). See `install --help`.
