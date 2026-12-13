---
name: editbear
description: Use EditBear on Windows x64 to inspect .NET projects, refactor C# methods and callers, propagate properties, generate members and apply verified C# and VB.NET edits.
---

# EditBear

## Install in Claude Code

Download **editbear.zip** from the latest GitHub release. Verify its SHA-256 against the release. Extract the single `editbear` folder into `~/.claude/skills/` for personal use or `.claude/skills/` for one project. Keep `SKILL.md` and `EditBear.exe` together. Start a new session and try `/editbear find the callers of GetOrders`.

The CLI runs offline without an installer or .NET download. It is unsigned. Use only an approved copy. If blocked, stop and ask IT for review. Keep restricted data within approved tools and environments.

## Use

From the project root, run the bundled `EditBear.exe` in Claude Code. In Bash use `"${CLAUDE_SKILL_DIR}/EditBear.exe"`. In PowerShell use the example below. If the skill came from project setup instead, use the executable path in the project instructions. In EditBear's own source tree use `.\bin\native\EditBear.exe`.

One personal skill can serve many repos and agents. Run from your own worktree with relative paths. In a shared checkout, split work by file and keep the search scope stable during project refactors. If a write conflicts, inspect the latest source before retrying.

When targets are clear, combine apply and the requested build in one shell call. Stop on failure. Check written paths, verified count and build status. Verification checks bytes. Run relevant behavior tests separately.

~~~powershell
& '${CLAUDE_SKILL_DIR}/EditBear.exe' edit A.cs B.vb --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- `find Name [directory|file]` searches recursively for declarations, calls and uses. `references` excludes declarations and `callers` shows call sites. Matches are by name only. VB uses single-line heuristics.
- `map [directory]` lists C# and VB projects and their declared project and package dependencies without running MSBuild.
- For a non-overloaded C# method, optional direct interface and simple same-namespace calls, use `rename Service.Load Fetch`, `change-calls 'Service.Load(int)' --argument 1 --replace 25 50` (one-based exact literal) or `change-signature 'Service.Load(int)' --add 'bool active' --argument false`. For constructor injection and direct callers use `inject Service IClock --argument clock` when callers have that typed parameter. Append `[--root Directory] --preview|--apply`. Include all affected sources. Review unresolved references. External and implicit calls can escape syntax checks.
- `propagate 'string Title' Model.cs Dto.cs --map Mapper.cs [More.cs ...] --apply` adds a primitive property to both classes and direct object initializers in the listed C# mappings. `extract-interface Model.cs IModel.cs --apply` creates a sibling contract from public primitive auto-properties and attaches it to the class.
- `inspect File.cs [Method]` lists declarations or reads one method. For `inspect`, `--body` and `--in`, select an overload with `'Load(int)'` or `'Stock.Load(Integer)'` using the file's type spelling. Choose the file containing the partial class method. `--body Name Code` takes statements or just the expression for C# `=>`. Preserve needed comments.
- Under `edit` group filenames or one-directory patterns (`*` and `?` only). For a specific range list the paths. Use C# primitive names across languages. Strings default to empty. Put `--properties`, `--inject IClock`, `--add-method Code` and `--body` before `--in Method`. Scope lasts until another `--in` or `--next File ...`.
- Use `--replace[=N] Old New`, `--before Anchor Text`, `--after Anchor Text` or `--between Left Right Text`. Anchors must match once, including in strings and comments. Between keeps the anchors. In simple calculations, `--rename Old New` targets a local and `--extract Helper` moves a single return calculation.
- `extract-types A.cs First Second B.cs Third --apply` splits C# types. `implement IModel.cs Model.cs Other.vb --apply` creates classes from a simple C# property interface.
- `extract-enums A.cs Status` writes immediately. For a preview use a YAML batch. Use `--preview` for uncertain targets. Review recovery files after failed writes. Use ordinary editing for unsupported work or an unavailable tool. Respect explicit user choices.

See `references/commands.txt` in the release for more examples, including YAML batches. Keep the working directory at the project root and substitute the bundled executable path in those examples.
