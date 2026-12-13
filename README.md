# EditBear

EditBear is a portable Windows x64 CLI for finding and editing C# and VB.NET code. It can locate candidate files, plan changes, write them and check the resulting bytes.

## Make EditBear the agent's first choice

1. Extract the approved `EditBear-win-x64.zip` to a local folder. It runs offline without an installer, administrator rights or a separate .NET runtime. The executable is unsigned, so follow your organization's software approval process.
2. Merge [AGENTS.editbear.md](Properties/AGENTS.editbear.md) into the target project's existing `AGENTS.md` or equivalent agent instructions. Set the executable path to your approved copy. This short rule gives the agent the common commands without a separate lookup.
3. For clients that support repository skills, copy [.agents/skills/editbear](.agents/skills/editbear/SKILL.md) into the project at the same path. The ZIP includes the folder. In Codex, start a fresh session and use `$editbear` to select it explicitly if needed.

This repository already includes the rule and skill. Here the executable lives at `.\bin\native\EditBear.exe`. The examples below assume `.\EditBear.exe` at the target project root.

Keep source and diagnostics in the approved environment. The CLI runs locally. Your coding agent and build tools have their own data and network policies.

## Locate unfamiliar code

~~~powershell
.\EditBear.exe find GetOrders
.\EditBear.exe references GetOrders Services
.\EditBear.exe callers GetOrders
~~~

Pass an unqualified name and optionally a directory or a single file. The default is the current directory. `find` lists definitions, calls and other uses by path and line. `references` leaves out recognized definitions. `callers` lists likely invocation sites and shows short source lines when available. Keep this output local when working with restricted code.

These commands are read-only. They skip linked entries and `.git`, `.vs`, `bin`, `obj` and `node_modules` during traversal. A failed scan exits nonzero and earlier matches may be incomplete. A successful scan can return zero matches.

Results are **name candidates**. C# uses syntax with default preprocessor settings. VB matches case-insensitively using single-line heuristics, so arrays can resemble calls and implicit calls can be missed. Neither language resolves overloads, receiver types or project references. Inspect ambiguous results before editing.

## Append a required C# parameter

Run from a directory containing the entire change, or specify `--root Directory` before the final flag.

~~~powershell
.\EditBear.exe change-signature 'OrderService.GetOrders(int)' --add 'bool includeArchived' --argument false --preview
.\EditBear.exe change-signature 'OrderService.GetOrders(int)' --add 'bool includeArchived' --argument false --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

The command appends one required parameter to a single C# method and its direct interface declaration, if present. It passes the supplied literal at each recognized call site and preserves the method body. Review the declaration count, call count and file paths. Run relevant behavior tests after the build.

- Use a non-overloaded method on one top-level, non-partial, non-generic class. The class can implement one simple interface in the same namespace. Existing parameters must be required and passed by value.
- Supply `bool`, `int` or `string` and a matching literal such as `false`, `5` or `'"ready"'`. Existing arguments must be supported literals or matching method parameters. Supported receivers include the class for static calls, a directly constructed instance and a typed method parameter in the same namespace.
- Ambiguous references, possible VB callers, named arguments, method groups and unsupported declarations can block the entire plan. Review the reported location or use `find GetOrders` before editing manually.

This is a syntax-based scan of local files using the same traversal rules as `find`. It cannot verify external consumers, reflection, generated or excluded code, or implicit calls. Use it only when you control the callers. Verification checks the written bytes. Changing a public signature can break existing clients.

## Try a change

Ask the agent to change a limit across two projects.

> In every file matching `Current/Limit?.cs` or `Legacy/Limit?.vb`, change `Math.Min(value, 25)` to `Math.Min(value, 80)`. Preserve the comments and build the project.

For these known targets the agent can edit and build in one PowerShell call.

~~~powershell
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --replace 'Math.Min(value, 25)' 'Math.Min(value, 80)' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

Use `--preview` in place of `--apply` to check uncertain targets. Each literal must match once per file by default. A wrong count anywhere stops the request before writing. Matches include comments and strings. Use language-aware tools for semantic renames.

| Task | Arguments after `EditBear.exe` |
| --- | --- |
| List declarations and line ranges | `inspect Item.cs` or `inspect Item.vb` |
| Change a literal only inside one method | `edit Item.cs Legacy.vb --in Upper --replace '25' '80' --apply` |
| Add properties across both languages | `edit Item.cs Legacy.vb --properties 'int Id' 'string Name' --apply` |
| Add a dependency field and constructor argument | `edit Order.cs --inject IClock --apply` |
| Append a complete method | `edit Order.cs --add-method 'public bool Ready() => Id > 0;' --apply` |
| Rename a local in a simple calculation | `edit Item.cs --in Total --rename sum subtotal --apply` |
| Extract a single return calculation into a private helper | `edit Item.vb --in Scale --extract ComputeScale --apply` |
| Read a single C# method | `inspect Item.cs GetCount` |
| Replace C# statements, keeping the signature and braces | `edit Item.cs --body GetCount 'return items.Count;' --apply` |
| Replace a C# expression after `=>` | `edit Item.cs --body GetCount 'items.Count' --apply` |
| Replace exactly two occurrences in each file | `edit A.cs B.vb --replace=2 'old' 'new' --apply` |
| Replace varying text inside two unique anchors, keeping both | `edit A.cs B.vb --between 'Math.Min(' ', OriginalCap)' 'Math.Max(value, 3)' --apply` |
| Apply different edits in one verified request | `edit A.cs --replace 'int id' 'long id' --next B.vb --replace 'id As Integer' 'id As Long' --apply` |
| Insert an indented line after a unique anchor | `edit Item.vb --after 'Public Property Id As Integer' 'Public Property Name As String' --apply` |
| Move C# classes or records into sibling files | `extract-types Orders.cs Line Total Catalog.cs Product --apply` |
| Generate C# and VB.NET classes from a C# property interface | `implement IItem.cs Item.cs LegacyItem.vb --apply` |
| Preview a YAML batch | `batch changes.yaml --preview` |

**What success means** — EditBear read back each written file and matched it to the plan. Check the reported paths and counts. The project build and behavior tests check correctness separately. If a write fails, review the reported paths and any recovery copies before retrying.

Put file-wide changes before `--in`. Each scope lasts until the next `--in` or `--next`. Body edits replace internal comments too. Member generation targets a single simple class. Injection changes the constructor signature, so check its callers. String properties default to empty. VB accepts the same primitive property list or `'Name As String'`.

C# structure-aware edits use the bundled syntax parser. VB support covers a conservative subset of single-line declarations and checks boundaries only. Adding a member can hide an existing imported or inherited reference. EditBear rejects potential name conflicts within the target file, including some harmless matches. Review behavior across files separately. For directives, multiline literals or unsupported constructs, use exact edits. Rename and extraction are local to simple calculations. Use project-aware tools for broader refactoring.

### Choose an overload or a method in a partial class

~~~powershell
.\EditBear.exe inspect Stock.cs 'Stock.Load(int)'
.\EditBear.exe edit Stock.cs --in 'Load(int)' --replace '25' '80' --next Legacy/Stock.vb --in 'Load(Integer)' --replace '25' '80' --apply
~~~

Use a bare name when unique. For `inspect`, `--in` and `--body`, add the declaring type, the parameter types or both. `Load()` selects the parameterless overload. Copy type spellings from the declaration and include passing modifiers like `ref` or `ByRef`. VB supports simple `name As Type` parameters and ignores case. In YAML quote the selector, e.g. `in: 'Stock.Load(Integer)'`.

Select the file containing the method body. Each selector must match exactly one declaration there. EditBear does not merge partial files, resolve aliases or distinguish generic arity. Adding members to explicitly partial classes remains disabled.

In `batch --interactive`, enter `:complete` after an edit's `from:` for an outline, then after `in: MethodName` for the method. Only `:apply` writes. Pipe plain English build output to `.\EditBear.exe diagnostics` for distinct warnings and errors. Keep the original build exit code and run behavior tests.

## Build and evaluate

The [developer guide](design.md#developer-verification) covers publishing the native executable, packaging the ZIP and running NUnit. The [portable guide](Properties/Portable.txt) covers the commands and interactive YAML. The [benchmark results](design.md#default-verification-for-edits-and-extraction) compare time and tokens on synthetic projects.

On a development machine with an authenticated Codex CLI, this runs one online test with the project rule and skill. The task prompt gives no tool hint. The test requires EditBear to apply the changes, checks the results and rebuilds the project.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --discover edit
~~~

Other discovery tasks are `signature`, `overloads`, `callers`, `counted`, `next`, `between`, `method`, `members`, `grouped` and `implement`. See the paired results for [signature changes](design.md#appending-a-required-parameter), [unknown file paths](design.md#finding-calls-before-editing) and [model overhead](design.md#model-overhead-with-project-instructions). Each run uses model quota. Keep these benchmarks off restricted workstations.
