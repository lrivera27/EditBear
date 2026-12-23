# EditBear

EditBear is an offline CLI for coding agents that edit C# and VB.NET. Give it a method pattern or a C# signature and it can update a whole set of methods or their callers. It checks the plan before writing and verifies the bytes of every file it writes.

## Use EditBear in Claude Code

Build from the checkout or the [source ZIP from main](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) with the .NET 10 SDK. Choose a fresh skill directory. For a personal skill, run this from the source root.

~~~powershell
dotnet build -c Release -o "$HOME/.claude/skills/editbear"
~~~

Start a fresh session in the target project. Claude can select the [skill](.agents/skills/editbear/SKILL.md) automatically, or you can invoke it with `/editbear`. For example, try `/editbear Preview renaming the pageSize local to maxRows in every Get method in Client.cs`. A project-only skill uses that project's absolute `.claude/skills/editbear` path instead. See [Claude Code skills](https://code.claude.com/docs/en/skills).

The skill uses `${CLAUDE_SKILL_DIR}` to find the DLL. [Claude Code 2.1.69](https://github.com/anthropics/claude-code/blob/main/CHANGELOG.md#2169) introduced this substitution. On older clients, give the agent the full path to the built DLL.

| Task | First command after the DLL path |
|---|---|
| Find code and nearby tests | `focus SaveOrder OrderStore` |
| Check the number of bound C# calls | `callers 'Store.Get*(int)' --count` |
| Rename C# locals, including captured references | `edit Client.cs --in 'Get*' --rename pageSize maxRows --preview` |
| Update comments across C# and VB.NET | `edit A.cs B.vb --in 'Get*' --replace-comment v25 v26 --preview` |
| Change C# signatures and bound calls | `change-signature 'Store.Get*(int)' --add 'bool trace' --argument false --preview` |

Review the paths and counts. On apply, prefix the command with `--summary` and use `--in=N` for a method pattern in a file or `--expect N` for a C# API pattern. Build and test separately. Simple patches, custom logic and new tests can still go directly through the editor.

## Quick C# fixes

Choose the shortest safe route through a tested result. A small slowdown can be worthwhile when it saves tokens. For a simple, unambiguous fix, patch directly. If a repeated literal, overload or caller needs care, let EditBear check the edit before writing. You can use the same test report after either route.

From a trusted project with restored dependencies, set `$eb` to the built skill directory. In PowerShell, run the tests that cover the change.

~~~powershell
$eb = "$HOME/.claude/skills/editbear"
& "$eb/test.ps1" Tests -c Release
~~~

In a POSIX shell, use `sh "$HOME/.claude/skills/editbear/test.sh" Tests -c Release`. Both helpers run `dotnet test --no-restore` with the build enabled by default. They summarize English VSTest results, preserve failing status and flag empty filters. A failure can include the assertion and source line. Keep using the project's normal commands for other runners and any builds the tests don't cover.

## Change a family of methods

To change one code occurrence in each of eight methods, preview the selection, then apply it with the expected count. Here `$cli` points to the built EditBear DLL.

~~~powershell
dotnet $cli edit --details Client.cs --in 'Get*' --replace 25 100 --preview
dotnet $cli --summary edit Client.cs --in=8 'Get*' --replace 25 100 --apply
~~~

Use `--in GetOrders` for a single method. C# and VB.NET support the same patterns. For C# project-wide changes, `callers 'Api.Get*' --count` gives a total and `rename 'Api.Get*' 'Fetch*' --preview` checks a rename across declarations, interfaces and callers.
