---
name: editbear
description: Use EditBear on Windows x64 to inspect .NET projects and apply verified C# and VB.NET edits across files.
---

# EditBear

Run the command below from the target worktree. Follow the target project's coding conventions. Share one build across worktrees. In a shared checkout split work by file.

With clear targets, group changes and apply once. Gate the requested build on success.

~~~powershell
dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' edit A.cs B.vb --properties 'int Rank' 'string Title' --in Score --replace '10' '20' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Check paths, verified count and build status. Verification checks bytes. Run relevant tests separately. Inspect ambiguity or conflicts before retrying. Use ordinary editing for unsupported work. Stop on permission or encryption errors. Keep sensitive text out of commands and agent transcripts.

## Commands

- Locate names with `find Name [path]`, `references Name` or `callers Name`. Check matches before editing. Use `map [directory]` for declared project dependencies.
- Read an outline or method with `inspect File.cs [Method]`. Disambiguate overloads using declared types, e.g. `'Load(int)'` or `'Stock.Load(Integer)'`.
- `edit` accepts paths or filename patterns with `*` and `?`. Put `--properties`, `--add-method Code`, `--add-dependency IClock` and `--body Method Code` before `--in Method`. Start another file group with `--next File ...`.
- Properties have no initializer unless supplied. Use `'string Name'` for a bare property or `'string Name = ""'` for an empty string. Check the project's nullable settings.
- Use `--replace[=N] Old New`, `--before Anchor Text`, `--after Anchor Text` or `--between Left Right Text`. Anchors must match once. Between keeps both anchors. For simple calculations use `--rename Old New` or `--extract Helper`.
- For simple C# projects use `rename Service.Load Fetch`, `change-calls 'Service.Load(int)' --argument 1 --replace 25 50`, `change-signature 'Service.Load(int)' --add 'bool active' --argument false` or `add-dependency Service IClock --argument clock`. Include all callers with `--root Directory` if needed. Check external and implicit calls separately.
- `propagate 'int Rank' Model.cs Dto.cs --map Mapper.cs`, `extract-interface Model.cs IModel.cs`, `implement IModel.cs Model.cs Legacy.vb` and `extract-types A.cs First Second` handle related files.

Append `--preview` or `--apply` for edits. **`extract-enums A.cs Status` writes immediately.** See the build folder's `references/commands.txt` for more examples and YAML batches.

## Build from source

Download and extract the [source ZIP from main](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip). With the .NET 10 SDK installed, run `dotnet build` then `dotnet ./bin/Debug/net10.0/EditBear.dll map` in the extracted folder. No NuGet packages are required. For offline builds set `DOTNET_CLI_TELEMETRY_OPTOUT=1` and `DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true` in the environment.

Only when asked to install the skill, build into a fresh folder with `dotnet build -c Release -o "$HOME/.claude/skills/editbear"`. For one project use its absolute `.claude/skills/editbear` path instead. Start a fresh session and try `/editbear find callers of GetOrders`.
