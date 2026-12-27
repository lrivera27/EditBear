---
name: editbear
description: Inspect, edit and refactor C# and VB.NET offline.
---

Set `$root` to the absolute EditBear source folder three levels above this skill folder. Build first with .NET 10.

```powershell
dotnet build "$root/EditBear.csproj" -c Release
if ($LASTEXITCODE) { throw 'EditBear build failed' }
$cli = "$root/bin/Release/net10.0/EditBear.dll"
```

Work in the target project. Use EditBear to batch repeated work. Use ordinary tools for simple edits, custom logic and new tests.

- Group lookups and files with --next, e.g. `dotnet $cli callers 'Store.Load(int)' App --next Store.Save`. Chain dependent refactors with --then. Check each result. Resolve overloads by parameter type.
- Try `dotnet $cli --help rename callers` or `dotnet $cli edit --help in`.
- For NUnit edits pass --reference with the test build's matching nunit.framework.dll before the verb.

Preview wildcards first. Use --replace=N for N per method or --replace-total for uneven counts. A total allows matches to move between methods.

```powershell
dotnet $cli edit Client.vb --in 'Fetch*' --replace-total 25 100 --preview
```

If preview confirms 8 methods and 12 replacements, apply both counts.

```powershell
dotnet $cli --summary edit Client.vb --in=8 'Fetch*' --replace-total=12 25 100 --apply
if ($LASTEXITCODE -eq 0) { dotnet build }
```

For explicit targets start with --apply. Prefix writes with --summary and build on success in the same call. Check paths, status and verified file count. Respect refusals and inspect partial writes before retrying. Run relevant tests. Report builds and tests separately. End verified writes with one combined 🐻 EditBear line giving changes, count and measured time.
