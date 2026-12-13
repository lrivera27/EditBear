---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Skip `--preview` for clear, explicit files. Preview wildcards first. `--apply` checks all groups before writing and verifies bytes.

Use two PowerShell calls. Inspect if needed, then apply and build together. Use declared types and a case-sensitive task term for TEXT.

During inspection request examples only for needed commands, e.g. `--help change-calls rename`. Gate each step on success.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs B.cs --in 'Read(int)' --around TEXT --next C.vb --in 'Read(Integer)' --around TEXT
$timer = [Diagnostics.Stopwatch]::StartNew()
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.cs --in 'Read(int)' --replace OLD NEW --next C.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) {
    "EditBear took $($timer.ElapsedMilliseconds) ms"
    dotnet build --no-restore --nologo
}
~~~

Time only the EditBear write command. After verified writes, include one line in your reply like “🐻 EditBear created and verified 3 files in 84 ms.” Use the actual action, count and measured time. Omit missing timing. Report builds and tests separately.

- Use the new `--in` signature after `change-signature`. `add-dependency` updates callers. `implement` generates classes. `propagate` before `extract-interface`.
- `definitions Name [path]` lists declarations. `find` includes uses. See also `references`, `callers` and `inspect A.cs`.
- `--in` skips comments and string contents. Match once or set per-file counts `--replace=1,2`.
- `--between Left Right Text` replaces text between unique anchors. `--body Method Code` replaces a body.
- Check paths and verified counts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of commands and prompts.
- `--help` lists commands. Details via `COMMAND --help`. **extract-enums writes immediately.**

Build the extracted [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) with .NET 10 (`dotnet build`). See `install --help`.
