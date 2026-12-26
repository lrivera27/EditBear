---
name: editbear
description: Inspect, edit and refactor C# and VB.NET from the command line with offline verification.
---

Build from source before use with the installed .NET 10 SDK. Locate EditBear.csproj in the EditBear source root, three levels above this skill folder. Set $root to that absolute source root. Run in PowerShell from the target project directory.

```powershell
dotnet build "$root/EditBear.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw 'EditBear build failed' }
$cli = "$root/bin/Release/net10.0/EditBear.dll"
dotnet $cli --help
```

Use ordinary tools for straightforward changes, custom logic and new tests. Use EditBear when one operation replaces several manual steps.

- Group discovery in one scope with `dotnet $cli callers 'Store.Load(int)' App --next Store.Save`. Check each result and resolve ambiguous overloads with declared types.
- For compact examples use `dotnet $cli --help rename callers`. Request specific details with `dotnet $cli edit --help in replace`.
- Preview wildcard selections with --preview. For explicit targets start with --apply and build the target project in the same shell call on success.
- Prefix writes with --summary. Group files with --next and dependent refactors with --then.
- For existing NUnit tests, pass the test build's matching assembly before the verb, for example `dotnet $cli --summary --reference EditBear.Tests/bin/Release/net10.0/nunit.framework.dll edit ...`.

```powershell
dotnet $cli --summary edit A.cs --in Read --replace 25 50 --apply
if ($LASTEXITCODE -eq 0) { dotnet build }
```

Check reported paths, verified file count and build status. On failure, check the reported paths before retrying. An earlier file may already have been written or deleted. Respect refusals. Run relevant tests separately. After verified writes, end the final reply with one combined 🐻 EditBear line giving the changes, verified count and measured time. Keep builds and tests separate.
