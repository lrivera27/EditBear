---
name: editbear
description: Search and edit C# and VB.NET in batches, refactor C# callers, and summarize .NET checks.
---

Use ordinary tools for simple patches, custom logic and new tests. Choose EditBear when a checked batch saves tokens through validation.

Build once from source with `dotnet build EditBear.csproj -c Release` (.NET 10 SDK). Stop on failure. Set `$cli` to the absolute path of `bin/Release/net10.0/EditBear.dll`. In a built Claude skill use `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` for `dotnet $cli`.

From the target project, append one example to `dotnet $cli`.

- `focus SaveOrder OrderStore` or `callers 'Store.Load(int)' --next Store.Save`
- `--summary edit Api/Tax.cs --replace 25 30 --next Tests/TaxTests.cs --replace 25 30 --apply`
- `rename Color.Red Crimson --preview` for a C# member, `edit A.cs --in Read --rename x count --preview` for a local
- `refactor rename Store.Load Fetch --then edit Store.cs --in Fetch --replace 25 30 --preview`

Check each lookup. Specify declared overload types. Ordinary edit resolves restored packages and C# project references. Group library and test edits with --next. Explicit `--reference path/to/nunit.framework.dll` before edit replaces automatic resolution.

Preview patterns, deletes, add-using, --map-all and totals. Use --compact only for previews. Confirm --in=N methods, --replace=N per method, --replace-total=N across matches or --expect N API members. Apply explicit targets with --summary and --apply, then build on success in the same call. Check status, paths and verified count. Respect refusals and inspect partial writes.

For a trusted restored VSTest project use test.ps1 or test.sh with the project path, or fix.ps1 or fix.sh with the project and edit arguments ending in --apply. Use --build-only App for builds.

Batch examples with `--help edit rename`, details with `edit --help in replace`. Consult [commands](references/commands.txt) by section.

Report builds and tests separately. After verified writes, end the final reply with one combined 🐻 EditBear line giving changes, count and measured time.
