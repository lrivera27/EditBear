# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. Give it a method pattern or a C# signature and it can update a whole set of methods or their callers. It checks the plan before writing and verifies the bytes of every file it writes.

## Build and run

Download the [source ZIP from main](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) or use a checkout. From the source directory, build with the installed .NET 10 SDK on Windows or Linux.

~~~sh
dotnet build EditBear.csproj -c Release
dotnet bin/Release/net10.0/EditBear.dll --help
~~~

The CLI uses the SDK’s Roslyn assemblies and builds offline. Keep the output directory together. The [developer tests](design.md#developer-verification) use separate NUnit packages. The [architecture guide](design.md#architecture) follows a command from dispatch to reporting.

## Use EditBear in Claude Code

Choose a fresh skill directory. For a personal skill, run this from the source root.

~~~powershell
dotnet build -c Release -o "$HOME/.claude/skills/editbear"
~~~

Start a fresh session in the target project. Claude can select the [skill](.agents/skills/editbear/SKILL.md) automatically, or you can invoke it with `/editbear`. For example, try `/editbear Preview renaming the pageSize local to maxRows in every Get method in Client.cs`. A project-only skill uses that project's absolute `.claude/skills/editbear` path instead. See [Claude Code skills](https://code.claude.com/docs/en/skills).

The skill uses `${CLAUDE_SKILL_DIR}` to find the DLL. [Claude Code 2.1.69](https://github.com/anthropics/claude-code/blob/main/CHANGELOG.md#2169) introduced this substitution. On older clients, give the agent the full path to the built DLL.

| Task | First command after the DLL path |
|---|---|
| Find code and nearby tests | `focus SaveOrder OrderStore` |
| Preview an edit across many files | `edit --compact 'Shop/Client*.cs' --in Read --replace 25 30 --preview` |
| Review final lines before writing | `edit Cart.cs --in Total --replace 25 30 --diff` |
| Edit the same path in three projects | `--summary edit --each Pricing/Policy.cs Api Jobs Web --in Read --replace 25 30 --apply` |
| [Check a library and its tests together](design.md#editing-a-restored-test-project) | `edit Core/Rule.cs --replace 'Read()' 'Read(int n)' --next Tests/RuleTests.cs --replace 'Read()' 'Read(2)' --preview` |
| Check the number of bound C# calls | `callers 'Store.Get*(int)' --count` |
| Rename a C# enum member and its bound uses | `rename Color.Red Crimson --preview` |
| Rename C# locals, including captured references | `edit Client.cs --in 'Get*' --rename pageSize maxRows --preview` |
| Update comments across C# and VB.NET | `edit A.cs B.vb --in 'Get*' --replace-comment v25 v26 --preview` |
| Change C# signatures and bound calls | `change-signature 'Store.Get*(int)' --add 'bool trace' --argument false --preview` |

For examples in one lookup, run `dotnet $cli --help rename --rename --next --diff`. The command `rename` targets a C# member or type. The edit option `--rename` targets a local. Use `edit --help in replace` for details or jump to a section in the [command index](.agents/skills/editbear/references/commands.txt).

Review the paths and counts. For a line preview of an edit or C# refactoring, end with `--diff`. It preserves indentation and marks trailing spaces with ␠ and trailing tabs with ⇥. Use `--preview` to keep source text out of the output.

A [compact preview](design.md#compact-previews) groups exact paths, so `Client{1..12}` means every client from 1 through 12. Each range ends at the first gap. Remove `--compact` before applying. On apply, prefix the command with `--summary` and use `--in=N` for a method pattern in a file or `--expect N` for a C# API pattern. Check the build and tests separately from write verification. Use the editor directly for simple patches, custom logic and new tests.

## Quick C# fixes

For a simple fix, patch directly and run the relevant tests. When the same value appears in several methods or files, a checked edit can save the agent from repeating long snippets. The [Claude skill](.agents/skills/editbear/SKILL.md) favors fewer tokens through validation even when a quick fix takes about 10% longer.

The helpers below run SDK commands in the current directory. Use them only on trusted projects with restored dependencies. Set `$eb` to the built skill folder. In PowerShell, choose the command that covers the work.

| Task | PowerShell command |
|---|---|
| Test after an edit made with any tool | `& "$eb/test.ps1" Tests -c Release` |
| Change just the threshold in one C# method, then test | `& "$eb/fix.ps1" Tests Shop/Delivery.cs --in IsEligible --replace 25 30 --apply` |
| Build another project outside the test graph | `& "$eb/test.ps1" --build-only App -c Release` |
| Apply a checked change and build the app on success | `& "$eb/fix.ps1" --build-only App -c Release App/Store.cs --in Read --replace 25 30 --apply` |

In a POSIX shell, use `sh "$eb/test.sh"` or `sh "$eb/fix.sh"` with the same arguments. The test helper runs `dotnet test --no-restore` with its normal build. It summarizes English VSTest output and flags failures, incomplete results and empty filters. `--build-only` runs `dotnet build --no-restore` and gives a short diagnostic summary. Use the project's usual commands for other runners.

`fix` runs `--summary edit` with the arguments after the test project and any `-c`, `--filter` or `-m:N` options. It requires an explicit `--apply`. For a separate build, replace the test project with `--build-only App` and omit `--filter`. A refusal stops before validation. A failed build or test leaves verified edits on disk. [See the checks and examples](design.md#validation-for-a-quick-c-change).

## Change a family of methods

To change one code occurrence in each of eight methods, preview the selection, then apply it with the expected count. Here `$cli` points to the built EditBear DLL.

~~~powershell
dotnet $cli edit --details Client.cs --in 'Get*' --replace 25 100 --preview
dotnet $cli --summary edit Client.cs --in=8 'Get*' --replace 25 100 --apply
~~~

Use `--in GetOrders` for a single method. C# and VB.NET support the same patterns. For C# project-wide changes, `callers 'Api.Get*' --count` gives a total and `rename 'Api.Get*' 'Fetch*' --preview` checks a rename across declarations, interfaces and callers.

When counts vary, preview with `--in 'Get*' --replace-total 25 100`. On apply, confirm the method count with `--in=N` and the total across those methods with `--replace-total=N`. [See how the counts work](design.md#uneven-literal-counts-across-files).

## File safety

Preview wildcards and check the paths, counts and exit status. EditBear stages replacements alongside the source and verifies each write. A late failure can leave earlier writes in place. Review the reported paths before retrying and run the project’s build and tests separately.

Windows refuses encrypted files and files with custom or protected access rules. Linux supports ordinary single-link files owned by the current user when EditBear can preserve ownership, group and permissions. It refuses special modes, extended attributes and unverifiable protection. New Linux files start private.
