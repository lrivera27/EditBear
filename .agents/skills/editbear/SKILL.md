---
name: editbear
description: Use EditBear on Windows x64 to find C# or VB.NET callers, edit methods, change signatures, generate members and apply verified edits across files.
---

# EditBear

## Install in Claude Code

Download **editbear.zip** from the latest GitHub release. Verify its SHA-256 against the release. Extract the single `editbear` folder into `~/.claude/skills/` for personal use or `.claude/skills/` for one project. Keep `SKILL.md` and `EditBear.exe` together. Start a new session and try `/editbear find the callers of GetOrders`.

The CLI runs offline without an installer or .NET download. It is unsigned. Use only an approved copy. If blocked, stop and ask IT for review. Keep restricted data within approved tools and environments.

## Use

From the project root, run the bundled `EditBear.exe` in Claude Code. In Bash use `"${CLAUDE_SKILL_DIR}/EditBear.exe"`. In PowerShell use the example below. If the skill came from project setup instead, use the executable path in the project instructions. In EditBear's own source tree use `.\bin\native\EditBear.exe`.

When targets are clear, combine one apply and the requested build in one shell call. Inspect on ambiguity or failure. Check written paths, verified count and build status. Verification checks bytes. Run relevant behavior tests separately.

~~~powershell
& '${CLAUDE_SKILL_DIR}/EditBear.exe' edit A.cs B.vb --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- `find Name [directory|file]` searches recursively for declarations, calls and uses. `references` excludes declarations and `callers` shows call sites. Matches are by name only. VB uses single-line heuristics.
- `change-signature 'Service.Load(int)' --add 'bool active' --argument false [--root Directory] --preview|--apply` appends one required C# parameter and a bool, int or string literal to direct calls. Include all affected sources in scope. Check the declaration and call counts, then build. Review ambiguity before using exact edits.
- `inspect File.cs [Method]` lists declarations or reads one method. For `inspect`, `--body` and `--in`, select an overload with `'Load(int)'` or `'Stock.Load(Integer)'` using the file's type spelling. Choose the file containing the partial class method. `--body Name Code` takes statements or just the expression for C# `=>`. Preserve needed comments.
- Under `edit` group filenames or one-directory patterns (`*` and `?` only). For a specific range list the paths. Use C# primitive names across languages. Strings default to empty. Put `--properties`, `--inject IClock`, `--add-method Code` and `--body` before `--in Method`. Scope lasts until another `--in` or `--next File ...`.
- Use `--replace[=N] Old New`, `--before Anchor Text`, `--after Anchor Text` or `--between Left Right Text`. Anchors must match once, including in strings and comments. Between keeps the anchors. In simple calculations, `--rename Old New` targets a local and `--extract Helper` moves a single return calculation.
- `extract-types A.cs First Second B.cs Third --apply` splits C# types. `implement IModel.cs Model.cs Other.vb --apply` creates classes from a simple C# property interface.
- `extract-enums A.cs Status` writes immediately. For a preview use a YAML batch. Use `--preview` for uncertain targets. Review recovery files after failed writes. Use ordinary editing for unsupported work or an unavailable tool. Respect explicit user choices.

See `references/commands.txt` in the release for more examples, including YAML batches. Keep the working directory at the project root and substitute the bundled executable path in those examples.
