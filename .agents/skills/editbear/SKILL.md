---
name: editbear
description: Inspect and edit C# and VB.NET across files on Windows with EditBear.
---

Follow project conventions. From the target worktree, group clear edits in one PowerShell call.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.vb --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- Need context? Use `find Name [path]`, `references Name`, `callers Name`, `map` or `inspect A.cs 'Score(int)' B.vb` (omit methods for outlines).
- Use each file once. Put file edits before `--in` (body only). Use `--next File ...` for different edits. Exact matches default to one. Preview filename patterns with `--preview`.
- Use `COMMAND --help` for examples. Commands include edit, rename, change-calls, change-signature, add-dependency, propagate, implement, extract-interface, extract-types, batch and diagnostics. **extract-enums writes immediately.**
- Check paths and verified file count. Build and test separately. Inspect conflicts. Report unsupported edits. Stop on access or encryption errors. Keep sensitive text out of prompts and commands.

## Setup

With .NET 10 SDK, extract the [source ZIP](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) and run `dotnet build`. Use `dotnet ./bin/Debug/net10.0/EditBear.dll`. For offline builds set `DOTNET_CLI_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true`.

Only if installing for Claude, build into a fresh folder with `dotnet build -c Release -o "$HOME/.claude/skills/editbear"`. Start a new session.
