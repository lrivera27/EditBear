---
name: editbear
description: Search and edit C# and VB.NET in batches, refactor C# callers, and summarize .NET checks.
---

Use ordinary tools for simple patches, custom logic and new tests. Use EditBear when one checked operation saves steps. Favor fewer tokens through validation even if it takes about 10% longer.

Build the source with the .NET 10 SDK before use. In a source checkout run `dotnet build EditBear.csproj -c Release` and set `$cli` to the absolute path of `bin/Release/net10.0/EditBear.dll`. Stop if the build fails. For a Claude skill built into its installation directory, use `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` instead of `dotnet $cli`.

Work from the target project. Try `dotnet $cli focus Name` or `dotnet $cli edit --help rename`. Group lookups and files with --next. Chain dependent C# refactors with --then. Check each result. Resolve overloads by parameter type. Put --reference and the matching nunit.framework.dll before the verb for NUnit edits.

Preview patterns, deletes, add-using, --map-all and totals first. Use --compact only for previews. For explicit targets use --summary and --apply, then build on success in the same call. Check status, paths and verified count. Respect refusals and inspect partial writes before retrying.

```powershell
dotnet $cli edit Client.cs --in 'Fetch*' --replace-total 25 100 --preview
```

If the preview confirms eight methods and twelve matches, apply both counts.

```powershell
dotnet $cli --summary edit Client.cs --in=8 'Fetch*' --replace-total=12 25 100 --apply
if ($LASTEXITCODE -eq 0) { dotnet build }
```

Totals allow matches to move between methods. Use --replace=N for N per method. Use --expect N for C# API patterns.

For a trusted restored VSTest project, run the adjacent test.ps1 or test.sh with the project path. Use fix.ps1 or fix.sh with the project and edit arguments ending in --apply to edit and test. Pass --build-only App for a build. See [commands](references/commands.txt).

Report builds and tests separately. After verified writes, end the final reply with one combined 🐻 EditBear line giving changes, count and measured time.
