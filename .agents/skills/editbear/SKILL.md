---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Inspect only if needed. Use declared parameter types and a case-sensitive task term for TEXT. Get focused examples with `--help change-calls rename`. Preview wildcards first. Apply explicit files and build together.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' inspect A.cs B.cs --in 'Read(int)' --around TEXT --next C.vb --in 'Read(Integer)' --around TEXT
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs B.cs --in 'Read(int)' --replace OLD NEW --next C.vb --in 'Read(Integer)' --replace OLD NEW --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Prefix writes with `--summary`. Check paths and verified bytes. Report builds and tests separately. After verified writes, end the final reply with one 🐻 EditBear line. Name the actual changes, combine verified writes and sum measured times. Exclude failed attempts and other tools. Omit missing timing.

- `definitions Name [path]` lists declarations. `find` includes uses. For bound C# hits use `callers 'Type.Method(int)'` or `references Type.Member`.
- Combine C# commands with `refactor rename Store.Load Fetch --then change-signature 'Store.Fetch(int)' --add 'bool active' --argument false --apply`. Include all callers under the root. Use updated names.
- `edit --check` checks loose C# files. Under `--in Method` use `--rename old new` or `--extract-lines 8-14 Helper`. Scoped replacements skip comments and string contents. Match once or set counts `--replace=1,2`.
- `add-dependency` updates callers. `implement` generates classes. `propagate` before `extract-interface`.
- See `COMMAND --help`. **extract-enums writes immediately.** Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of prompts.

Build the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) with .NET 10 (`dotnet build`). See `install --help`.
