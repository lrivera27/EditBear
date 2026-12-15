---
name: editbear
description: Update C# callers or batch verified C# and VB.NET edits offline on Windows and Linux.
---

Prefer one semantic command for the change and its callers. Batch related exact edits with `--next`. Use ordinary tools for trivial or unsupported edits.

With the .NET 10 SDK, run `git clone https://github.com/lrivera27/EditBear.git` if needed. Build once in the clone root with `dotnet build -c Release`. Set `cli` there.

- Bash uses `cli="$PWD/bin/Release/net10.0/EditBear.dll"`
- PowerShell uses `$cli = (Resolve-Path ./bin/Release/net10.0/EditBear.dll).Path`

For explicit targets, run one `--summary COMMAND --apply` from the target checkout.

~~~sh
dotnet "$cli" --summary add-dependency Store IClock --argument context.Clock --position 1 --param-doc 'Clock for timestamps.' --apply
dotnet "$cli" --summary edit A.cs --in 'Read(int)' --replace 25 30 --next B.cs --in Run --replace 10 20 --apply
~~~

For `--argument`, use a name or one readable instance property at all calls. Use `--param-doc` only with existing ordered XML param lines. Include all callers under the working directory or set `--root App` before `--apply`. Chain dependent C# steps with `refactor STEP --then STEP`.

Inspect only missing context. After `dotnet "$cli"`, use `find Store App --next IClock`, `callers 'Store.Load(int)' App` or `inspect A.cs 'Read(int)' --next B.cs Run`. Group independent lookups and check each result. Use declared types for overloads. With `--in`, match one exact body anchor.

Only if needed, use `--help` for names, `--help rename change-signature` for examples, `COMMAND --help` for details or `edit --help replace` for one option. For trusted local dependencies, prefix the command with `--reference Lib.dll` or see `edit --help project-references`. C# checks are scoped. EditBear runs no build targets and does not compile VB.

Use `--preview` first for wildcards, `add-using` and permanent deletes. Delete explicit paths only. `extract-enums` can write without a mode. Resolve ambiguity before applying. Stop on permission or encryption errors. Writes can fail independently.

In the same shell call, build affected projects only after success (`&&` in Bash, `if ($LASTEXITCODE -eq 0) { dotnet build }` in PowerShell). Run relevant tests. Check verified paths and counts, skip routine rereads and end the final reply with one timed 🐻 line. Report builds and tests separately.
