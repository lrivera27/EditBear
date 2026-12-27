---
name: editbear
description: Search and edit C# and VB.NET in batches, refactor C# callers, and summarize .NET checks.
---

Use checked batches when shorter. Patch simple edits, custom logic and new tests directly.

Build once from source with `dotnet build EditBear.csproj -c Release` (.NET 10 SDK). Stop on failure. `$cli` is the full path to `bin/Release/net10.0/EditBear.dll`. In Claude use `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'`.

From the common root of code and tests, append to `dotnet $cli`. Check each result.

- `focus SaveOrder OrderStore` or `callers 'Store.Load(int)' --next Store.Save`. Specify declared types.
- `--summary edit Api/Tax.cs --replace 25 30 --next Tests/TaxTests.cs --replace 25 30 --apply`
- `rename Color.Red Crimson --preview` for C# members, `edit A.cs --in Read --rename x count --diff` for locals.
- `change-signature 'Store.Load(int)' --add 'bool log' --argument false --diff` updates callers. Chain `refactor ... --then ...` with one mode.

Edit resolves restored packages and C# project references. A leading `--reference path/to/nunit.framework.dll` replaces automatic resolution. --in scopes code to method bodies.

Preview patterns, deletes, add-using, --map-all and totals. Use --preview for paths, --diff for edit or refactor lines. For large previews use `edit --compact`. Confirm --in=N methods, --replace=N per method, --replace-total=N overall or --expect N members. For explicit targets use --summary and --apply, then build on success in one call. Check status, paths and verified count. Respect refusals and inspect partial writes.

For a trusted restored VSTest project use test.ps1 or test.sh with the project path, or fix.ps1 or fix.sh with the project and edit arguments ending in --apply. Use --build-only App for builds.

Batch examples with `--help rename --rename --next --diff`, details with `edit --help in replace` or use the [line index](references/commands.txt).

Report builds and tests separately. After verified writes, end the final reply with one combined 🐻 EditBear line giving changes, count and measured time.
