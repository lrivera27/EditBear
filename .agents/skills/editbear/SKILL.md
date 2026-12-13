---
name: editbear
description: Use EditBear on Windows x64 to inspect .NET projects, refactor C# methods and callers, propagate properties, generate members and apply verified C# and VB.NET edits.
---

# EditBear

## Build from source

Download the source ZIP from an approved [release](https://github.com/lrivera27/EditBear/releases) or check out its tag. From the extracted root with the .NET 10 SDK already installed, run `dotnet build`, then `dotnet ./bin/Debug/net10.0/EditBear.dll map`. The CLI uses the SDK's Roslyn assemblies and builds offline with no NuGet packages. Keep the output folder together.

For an offline build, set `DOTNET_CLI_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true` in the build environment to disable SDK telemetry and workload checks. For a personal Claude Code skill, build directly into a fresh skill folder. Move any older installation aside first. Run this only on an explicit install request.

~~~powershell
dotnet build -c Release -o "$HOME/.claude/skills/editbear"
~~~

Start a new session and try `/editbear find the callers of GetOrders`. For a project skill, use the target project's absolute `.claude/skills/editbear` path as the output folder. Follow local software policy and keep restricted data within approved environments.

## Use

Work only in trusted, approved folders. Source text and diagnostics can enter agent transcripts. Keep sensitive data out of commands and worktrees. Stop on permission or encryption errors. Never weaken file protections or retry a blocked write with a different editor.

In Claude Code run `dotnet "${CLAUDE_SKILL_DIR}/EditBear.dll"` from the target project root. If project instructions specify a local command, use that command instead.

One personal skill can serve many repos and agents. Run from your own worktree with relative paths. In a shared checkout, split work by file and keep the search scope stable during project refactors. If a write conflicts, inspect the latest source before retrying.

When targets are clear, combine apply and the requested build in one shell call. Stop on failure. Check written paths, verified count and build status. Verification checks bytes. Run relevant behavior tests separately.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.vb --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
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

See `references/commands.txt` for more examples, including YAML batches.
