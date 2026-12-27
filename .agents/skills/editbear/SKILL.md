---
name: editbear
description: Batch C# and VB edits, search, C# refactoring and .NET checks.
---

Patch simple fixes, custom logic and new tests directly.

Build once with `dotnet build EditBear.csproj -c Release` (.NET 10). Stop on failure. Use `bin/Release/net10.0/EditBear.dll`. In Claude, try

`dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll' --summary edit A.cs B.cs --in Get --rename n count --preview`

Group edits with --next, refactors with --then. See [commands](references/commands.txt).

Preview patterns, deletes, add-using, --map-all and totals. Use --diff for lines, --compact only with --preview.

For trusted restored VSTest projects, use test.ps1 or test.sh after patches. Pass the project and edits ending in --apply to fix.ps1 or fix.sh.

Check status, paths and counts. Respect refusals. Build on success. Report builds and tests separately. After verified writes, end the final reply with one 🐻 EditBear line giving changes, count and time.
