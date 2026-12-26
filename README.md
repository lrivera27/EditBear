# EditBear

EditBear is an offline command-line tool for coding agents working in C# and VB.NET. Use it for recurring, predictable changes that replace several manual steps. Use ordinary editing for simple patches, custom logic and new tests. The [agent skill](.agents/skills/editbear/SKILL.md) is optional.

## Build and run

With the .NET 10 SDK installed, run these commands from the source folder on Windows or Linux.

```sh
dotnet build EditBear.csproj -c Release
dotnet bin/Release/net10.0/EditBear.dll --help
```

The CLI uses the SDK's Roslyn assemblies. No package restore from the internet, background service or account is required. The separate NUnit test project requires its test packages.

Run from your target source directory with the absolute path to the compiled DLL. Replace the example path below with your own.

```sh
dotnet /path/to/EditBear.dll find Store --next Save --count
dotnet /path/to/EditBear.dll callers 'Store.Load(int)' --count
dotnet /path/to/EditBear.dll edit 'Client*.cs' --in Read --replace 25 30 --preview
dotnet /path/to/EditBear.dll --summary edit Client.cs --in Read --replace 25 30 --apply
```

Bare names return candidates in both languages. Use a qualified C# selector and declared parameter types for bound callers. Group lookups and file edits with `--next`. Chain dependent C# refactorings with `--then`. Ask for focused examples with `--help rename callers`.

## Checks and limits

Preview wildcards first. Inspect errors before retrying. Check the exit status, exact paths and verified file count. Build and test the target separately. Compiler checks depend on available sources and references. Keep project membership stable during a scan.

Existing files are replaced individually after staging and a stale-content check. A late write failure can leave earlier files changed. Review reported paths before retrying. Use separate worktrees for concurrent edits.

Windows refuses encrypted files and custom or protected access rules. Linux supports ordinary single-link files owned by the current user when ownership, group and permissions can be preserved. It refuses special modes, extended attributes including custom ACLs, and unverifiable protection. Existing files keep their mode. New Linux files start private.
