# EditBear design

EditBear gives coding agents compact commands for repeatable source edits. The agent decides what to change, EditBear does the mechanical work, and the agent reviews the result.

## Source workflow

Clone the public repository with `git clone https://github.com/lrivera27/EditBear.git` and enter `EditBear`. With the .NET 10 SDK installed, run `dotnet build -c Release`. From the clone root, the one-command smoke test is `dotnet ./bin/Release/net10.0/EditBear.dll map`. It lists the projects in the clone. Use the absolute path to that DLL with `dotnet` from your target project. The forward-slash paths work in Windows PowerShell and Linux shells.

The CLI uses the SDK's Roslyn assemblies. Its default build reads only local sources and requires no NuGet packages. Keep the whole output directory together. The developer solution in `eng/EditBear.slnx` also includes NUnit tests. Tests and optional local Native AOT builds have separate prerequisites.

Agents should send and read UTF-8 on all three standard streams. A windowless Windows process can otherwise lose characters in a source excerpt or diagnostic path. EditBear sets the encoding of redirected streams independently. Source files keep their own supported encoding.

The optional Native profile runs [PackReferences](eng/PackReferences.cs) at publish time. It embeds the metadata Roslyn needs for binding and omits the method bodies. The Windows executable uses that embedded metadata when it runs without a shared runtime. Service generation and checks against a specific targeting pack still require those installed references. To exercise a particular local build in the CLI tests, set `EDITBEAR_TEST_CLI` to its absolute path before running `dotnet test EditBear.Tests/EditBear.Tests.csproj`. Leave it unset to test the managed project build.

Each `.cs` argument starts a new group. When the paths and names are known, request the moves together, check the reported paths, then run the project's usual build. Inspect the affected declarations if a name or scope is uncertain. There is no need to reproduce their bodies in a prompt or patch.

~~~powershell
.\EditBear.exe extract-types Small/Models.cs OrderLine OrderTotal Large/Models.cs StockIndex WarehouseTotals --apply
.\EditBear.exe extract-types --all Orders/Order.cs Billing/Invoice.cs --preview
~~~

`--all` selects top-level classes and records except those matching the filename, ignoring case. Other declarations stay put. Moving every declaration can leave a header-only file. A file with nothing to move or an unsupported selection fails validation for the whole request.

EditBear plans the sources in argument order and checks the batch before writing. It verifies the destination before removing a declaration from the original file. An I/O failure can leave completed edits in place.

## Validation for a quick C# change

For a known single occurrence, one exact `--apply` checks the selected body and the C# project before writing. A full project build can still catch errors outside the source model. Use the relevant test command with its build enabled when the test project builds every changed project. Keep any other required builds separate.

~~~powershell
$eb = "$HOME/.claude/skills/editbear"
dotnet "$eb/EditBear.dll" --summary edit Shop/Delivery.cs --in 'IsEligible(int)' --replace 25 30 --apply
if ($LASTEXITCODE -eq 0) {
    & "$eb/test.ps1" Tests -c Release
}
~~~

For a trusted restored test project that builds the edited source, the two steps above can also be written as one command.

~~~powershell
& "$eb/fix.ps1" Tests -c Release Shop/Delivery.cs --in 'IsEligible(int)' --replace 25 30 --apply
~~~

In a POSIX shell use `sh "$eb/fix.sh"` with the same arguments. Put the test project first, then optional `-c`, `--filter` and `-m:N` arguments, then the arguments after `--summary edit`. The helper forwards edit arguments individually and requires `--apply`. It never infers an apply from a preview. A failed edit prevents the test command. A failed test keeps the verified writes and exits nonzero. Use the separate commands for `--reference` or additional test switches.

For simple changes, the editor can make the patch and the same final test command can validate it. In a POSIX shell use `sh "$eb/test.sh" Tests -c Release`. Pass the project path and any test arguments as separate arguments. For example, `--filter 'FullyQualifiedName~PolicyTests'` narrows the run. Keep paths relative to the project directory where you would run the tests.

The optional scripts run `dotnet test --no-restore --nologo --tl:off` in the caller's directory. Use them only for trusted projects that have already restored their dependencies. The CLI reads the English VSTest log while the runner works. A final line from the script supplies the real process exit code. Missing, duplicate or contradictory results fail the check. The report matches assembly names and counts, totals passes, failures and skips, and keeps the first warning, first error and a short excerpt from the first failing test. A run with no tests executed or an unmatched filter exits nonzero. The scripts neither cache the log nor open files named in it.

For a full log or a different runner use the project's normal command. To keep the original log and summarize it in PowerShell, capture both output streams and the exit code.

~~~powershell
$log = dotnet test Tests --no-restore --nologo 2>&1
$code = $LASTEXITCODE
$log | dotnet "$eb/EditBear.dll" diagnostics --test $code
~~~

For a required build outside the test project's dependency graph, use `& "$eb/test.ps1" --build-only App` or `sh "$eb/test.sh" --build-only App`. This invokes `dotnet build --no-restore` and runs no tests. The report requires a successful exit, the English success message and a zero error total. It shows the first distinct warning and error with counts and makes local diagnostic paths relative. Use `diagnostics --build EXIT_CODE` with an existing build log. The original `diagnostics` and `diagnostics --context` commands remain available for detailed inspection.

When a checked edit needs a separate build, put `--build-only` before the target in `fix`. The following command edits a known target in a trusted, restored application and builds it only on success. The normal `fix Tests` form remains the shorter choice when tests already build the edited project.

~~~powershell
& "$eb/fix.ps1" --build-only App -c Release App/Store.cs --in Read --replace 25 30 --apply
~~~

The same arguments work with `sh "$eb/fix.sh"`. A build-only request accepts `-c` and `-m:N` and rejects `--filter` before editing. Check the verified write and build report separately. A build failure returns a nonzero exit code and keeps the verified edit on disk. Run relevant tests as well.

PowerShell requests normal build output so diagnostics in normal-importance messages remain visible. For builds with a directly resolved SDK executable, PowerShell 7 starts the SDK and reporter together. It reads both output streams in 8,192-character blocks, keeps incomplete lines on their own streams and sends the actual exit code last. Tests, older PowerShell and shell functions keep the line-based pipeline. It starts the reporter on the first line, then groups long logs into batches of up to 128 lines. The reporter removes MSBuild's numeric project prefixes before deduplicating diagnostics. The managed Release output includes both PowerShell and sh scripts. The optional Windows native publish includes `test.ps1` and `fix.ps1`.

When many small projects build together, measure a lower MSBuild worker limit on that machine. For example, `& "$eb/test.ps1" Tests -m:4` uses up to four build workers. The same switch works after the test project in `fix`. It preserves compilation and test selection. Omit it to use the SDK default. `fix` checks for one valid limit in the SDK range of 1 to 1024 before editing.

## A shared path in several projects

~~~powershell
dotnet "$eb/EditBear.dll" --summary edit --each Pricing/Policy.cs Api Jobs Web --in Read --replace 25 30 --apply
~~~

`--each` expands the shared source path under each explicitly named folder, preserving argument order for counts and errors. It accepts a relative C# or VB path without parent traversal or wildcards. Use `--next` to mix these groups with ordinary paths. When each folder contributes one file, the summary can group consecutive verified paths with a common filename. For example, `--each Pricing/Policy.cs Api Jobs Web` followed by `--next Rules/Limit.cs` can show `Pricing/Policy.cs` under the three named folders and list `Rules/Limit.cs` separately. Use `--details` or an ordinary preview for separate paths.

Planning looks up the nearest project once per source directory. Validation repeats that lookup with a fresh directory cache. Keep project files and worktree boundaries stable during a command. Each project has its own sources, package references, compilation and semantic models. The command can share framework metadata across projects. No cache survives the command.

When a group names at least 64 distinct paths, up to 12 readers can load the targets. Earlier groups supply their planned text. A later read failure still lets the planner check the earlier files first.

Planning and validation each read their own view of the project. Planned files keep their positions in discovery order. When at least 64 other sources need reading, up to eight readers can load them. If several reads fail, the earliest file wins. An earlier file error also precedes a later directory error.

[LoadEditGraphUseCase](Editing/CheckEditing/LoadGraph/LoadEditGraphUseCase.cs) reads the proposed sources, imports and assembly references for each project. When at least 64 references are missing from the command cache, up to eight workers can read them. Cache updates and failures follow reference order.

[CheckEditProjectUseCase](Editing/CheckEditing/CheckProject/CheckEditProjectUseCase.cs) parses small projects on the calling thread. At 40,000 source characters it can parse files in parallel, keeping the trees in project order. Small callers with one configuration also avoid parallel compiler startup. These thresholds affect scheduling only.

EditBear checks every combination of up to four conditional symbols across the graph, stopping at the first failing combination. Files with conditional branches are reparsed for each alternative. Other files reuse their syntax with the active symbols so the compiler still checks calls affected by `ConditionalAttribute`. Every edited branch must be reachable before writing.

## Default write verification

All commands that write files reread each final path and compare its bytes with the plan, including any encoding preamble. This includes grouped edits, extractions and class generation. Preview only validates the plan. A successful apply lists the changed paths and the number of verified writes. An existing identical extraction output can be reused without a write and is excluded from that count.

EditBear stages new bytes in the same directory, checks the original bytes again, then renames the staged file over the source. It keeps no backup. If verification fails, inspect the reported paths. File locks coordinate EditBear processes. A save from another editor between the last check and the rename can still be overwritten.

For replacement targets read during planning, the writer keeps the original bytes and the text decoded from them. A later read returns the current text while the first snapshot stays intact. Each check reopens the target and compares its length and bytes against the snapshot, using chunks of up to 64 KiB. On Windows the writer checks the access rules on that same open file. It reopens the final path after replacement to verify the new bytes.

For batches of at least eight independent replacements, EditBear can run the permission and original-byte checks with up to eight readers. The writer locks the targets, prepares the replacements and checks the whole batch again before staging. Files in one directory share the result of checking its parents for each pass. All checks must pass before staging begins. The first failure in input order wins, even when a later file finishes first. New files and dependent edits use the sequential checks.

For the same independent batches, one worker stages the next file while the calling thread rechecks and replaces the current one. The writer starts a reread after each successful replacement. Up to 24 readers compare the files with their planned bytes. The writer collects the oldest result before starting another read. The receipt follows request order. All locks stay held through verification. If a reread fails, the report identifies the file as replaced but unverified. Dependent edits still verify each replacement before proceeding.

Before the first replacement, the writer checks that every edit fits its encoding and reserves space for the encoded bytes. Sequential independent edits share one output buffer. Overlapping edits use one buffer per pending check and one for the next stage, with at most one buffer per file. Each buffer fits the largest edit assigned to it. Only the planned bytes are written and verified, including any byte order mark. Reuse waits for verification to finish.

On Windows even a short read can block the final rename. The `edit` command claims its explicit targets before planning, including during a preview. An overlapping request can stop with a busy path before reading any source. The writer still checks each source and destination under its write lock. External tools and unrelated project scans can still cause I/O failures. Use separate worktrees when possible.

When the files, scope and change are clear, skip the preliminary inspection and preview. In one shell call, apply the edit with `--summary` and run the build only if the edit succeeds. Review the paths, verified count and build result. Use targeted tests for behavior.

If context is missing, group independent lookups and command help in one shell call. Include declared parameter types for overloads. Preview wildcards with `--preview` and review the matches before applying. Check each command's result because a later success can hide an earlier error.

### Sharing the result

Prefix a write with `--summary`, for example `.\EditBear.exe --summary rename 'Store.Load(int)' Fetch --apply`. The CLI keeps the path list and ends a successful write with a short line an agent can post. One example is “🐻 EditBear renamed Store.Load(int) to Fetch (2 calls). Verified 2 files in 254 ms.”

In a successful summary, three or more simple filenames can share a directory and extension. Under `Changed .cs files in Models`, the list `Item Order{3..5}` means `Models/Item.cs` and `Models/Order3.cs` through `Models/Order5.cs`. A range requires at least three consecutive numbers. A gap ends the range, so `Order{1..3}Tests Order{5..7}Tests` excludes `Order4Tests`. The final sequence of digits can have text on either side. Names with zero padding stay explicit. Ordinary previews and the default output keep individual paths.

Timing starts inside the CLI before dispatch and includes planning, writing and verification. It excludes process startup, builds and tests. The counts use the resolved changes and verified paths, with no additional source reads or history files. For several commands, combine their results once at the end of the reply. Report verified writes if a file was written more than once. A preview, read-only verification, failure or setup with nothing to write has no 🐻 line.

### Compact previews

For many files, add `--compact` before the first path or `--each`. It only changes how a successful `edit` preview prints its paths. For example, to check the same threshold in every client, run the following from the project root.

~~~powershell
dotnet $cli edit --compact 'Shop/Client*.cs' --in Read --replace 25 30 --preview
~~~

If the folder contains the twelve matching files `Client1.cs` through `Client12.cs`, the result is

~~~text
Would change .cs files in Shop
  Client{1..12}
Previewed 12 files.
~~~

Review the names and total. Ranges represent the complete set of names, independent of discovery order. Per-file counts, uneven method matches and `--replace-total` keep the ordinary list. Omit `--compact` for separate paths or use `--details` for method names and line numbers.

For independent `--next` groups, the preview labels each set with the group number if the result takes less space. The order follows the request. A repeated path or a method pattern in any group keeps the entire list in its original form. For example, this changes the threshold and the discount in separate sets of files.

~~~powershell
dotnet $cli edit --compact 'Shop/Client*.cs' --in Read --replace 25 30 --next 'Shop/Policy*.cs' --in Discount --replace 3 5 --preview
~~~

Remove `--compact` before applying. The CLI rejects it with `--apply` or a missing mode. Apply expands the pattern again, so repeat the preview if the folder changes. The reported file count describes the preview only.

## Implementing a C# property interface

When the interface already describes the values, pass its path and the new filenames. The CLI parses the contract once and uses the existing class-file checks before creating any files. Each output gets a public class in the interface namespace. The filename supplies the class name and language. VB uses `Global` to avoid adding the project's root namespace and brackets to escape identifiers.

~~~powershell
.\EditBear.exe implement Contracts/IStockItem.cs Current/StockItem.cs Legacy/LegacyItem.vb --preview
.\EditBear.exe implement Contracts/IStockItem.cs Current/StockItem.cs Legacy/LegacyItem.vb --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- Supply one public C# interface inside a block or file-scoped namespace. Use ASCII identifiers starting with a letter. Class names start with an uppercase letter and contain letters or digits. Names must be distinct ignoring case.
- Supported properties have a getter and an optional setter. Use built-in scalar types such as `int`, `decimal`, `bool`, `string` and `object`. Methods, accessor bodies, inheritance, generics, nullable annotations and preprocessor directives are outside this command's scope.
- A get-only property triggers a constructor taking every property in source order. With all properties writable, insert `--constructor` before the action flags to request one. Otherwise properties use the language defaults. Projects with nullable reference types enabled may require a constructor or explicit initialization.
- Preview lists paths. Apply only creates new files. Review and build in the target project to check references and naming conflicts. EditBear does not load projects or run the build itself.

### What verification proves

~~~text
Changed Current\StockItem.cs
Changed Legacy\LegacyItem.vb
Exact match for 2 files, 24 properties, 24 constructor assignments. Build and tests not run.
~~~

After creation, `--apply` compares the on-disk bytes of each file with the generated UTF-8 source. It rereads the interface to check that its text still matches the input. The counts describe the matched plan. A mismatch or read error returns a nonzero exit code, identifies the affected path and leaves the files in place. The report contains no generated code. The previous `--apply --verify` spelling remains supported.

To recheck later, use `--verify` alone with the same paths and constructor choice. This regenerates the expected source in memory without creating files. Even a change in line endings fails the comparison. Use a build and targeted tests to assess intentional edits.

A generator defect can produce matching bytes and still assign the wrong value.

## Editing existing C# and VB.NET files

Use `COMMAND --help` for one command and `edit --help in replace` for selected edit operations. To locate a declaration, use `definitions GetOrders Services`. Omit the path to search the current directory. Use `find` for all matches, `references` for uses and `callers` for likely invocations. Bare names match across types and overloads.

Consecutive matches of the same kind in the same named member can share a heading. Indented paths belong to that heading. A hit without a path belongs to the preceding file. Each line number represents one match, so `10,10,17` means two on line 10 and one on line 17. The total counts matches. `callers` keeps one row per call with its original snippet when available.

~~~text
Call in Read
 Catalog.cs:10,10,17
 Orders.cs:29
Store.Load(int) bound references: 4
~~~

For several names, run the same lookup once with `--next`. For example, `definitions GetOrders Services --next SaveOrder` searches `Services` for both names. Give the path only after the first name. Each name gets its own report in request order. A failure or incomplete search stops the command with exit code 1. Bare names share a scan. Qualified C# lookups resolve the requested symbols in one compilation and visit each source tree once for their references.

Add `--count` to `find`, `definitions`, `references` or `callers` when totals answer the question. It keeps errors and exit codes and omits the individual locations. For example, `callers 'Api.Get*(int)' --exclude-tests --count` counts explicit calls across matching members of one C# type and their related contracts. Check the exit code before relying on a total. Omit `--count` and give an exact selector for locations.

### Find a starting point for a bug fix

Run `focus` at the checkout root with a few names or literals from the issue. It looks for relevant implementation and test examples together. When the input is a whole issue, pipe its text to `--task`. The description is treated as text. It cannot select a path or supply CLI options.

~~~powershell
dotnet $cli focus InvoiceStore SaveOrder 'price <'
$issue = 'SaveOrder loses the discount on the second invoice. Add a regression test.'
$issue | dotnet $cli focus --task --root src
~~~

The search scans local C# and VB.NET files, skipping linked entries, nested checkouts and build folders. It uses Roslyn to locate members. Exact declarations, related terms, generic signatures and words specific to a few files help rank excerpts. The result reserves space for tests and shows up to five implementation excerpts and three test excerpts. Each header includes the first line number. Long members can be clipped.

`focus` skips files it cannot decode and warns on standard error with the first path and the number of other skipped files. It returns success only when it finds an excerpt. Other read errors still stop the operation. This exception applies only to the excerpt search. Project edits and semantic lookups still require complete source coverage.

Use the result as untrusted source material. Check any missing control flow with `inspect`. For a complete list of references, use `references`. These commands work locally. Supplying excerpts to a model is a separate choice.

### Editing a restored test project

Use ordinary `edit` even when a test needs changing before it will compile. Suppose a method now takes a quantity. The following command updates the call and adds a regression test in one checked batch. Set `$cli` to the built DLL.

~~~powershell
$method = '[Test] public void NewInvoice() { Assert.That(new InvoiceDto().Quantity, Is.Zero); }'
dotnet $cli --summary edit Specs/OrderTests.cs --replace 'item.Post()' 'item.Post(2)' --add-method $method --apply
if ($LASTEXITCODE -eq 0) { dotnet test Specs/Specs.csproj --no-restore }
~~~

For supported C# projects, EditBear reads the existing `obj/project.assets.json` and successful `project.nuget.cache`. It checks the project path, framework, declared references and package versions against the project file. Package locations come from the user's default cache or an absolute `NUGET_PACKAGES` path. Each compile DLL must match its local package. Identical copies across packages are shared. No restore, build target, analyzer or generator runs inside EditBear.

When a library and its tests need to change together, include both in one edit. The caller binds to the proposed library source, even when the caller appears first. For example, preview adding a parameter and supplying its value in a test.

~~~powershell
dotnet $cli edit Core/Rule.cs --replace 'Read()' 'Read(int n)' --next Tests/RuleTests.cs --replace 'Read()' 'Read(2)' --preview
~~~

Use the standard SDK, one literal `net10.0` or `net8.0` target throughout the graph, and unconditional C# library references. The .NET 8 check requires one installed matching targeting pack. EditBear verifies direct project paths and the transitive dependency list against each project's own restore. It checks literal package versions, package visibility and simple namespace imports. A library with no dependencies can use framework references alone. Cycles, conditional project settings, aliases, partial package visibility and inconsistent restore records can stop the batch. Refresh the restore for the entire affected graph after a dependency change.

EditBear reads each reachable project's sources once per caller and compiles dependencies before their consumers. Each project keeps its own package references. Two paths to the same library share its compilation. For the next caller in the same command, EditBear can reuse a successful library compilation when the project path, ordered source paths and text, parse options and compiler references match.

If the proposed caller has compiler errors during an ordinary edit, EditBear reconstructs the original dependencies in the same order, using the original source text and the same conditional symbols. This lets it distinguish an existing error from a new broken call in an untouched file. Clean proposals and strict checks skip that reconstruction.

Ordinary edits compare errors against the original project. If the root has no restore files, ordinary edits use source-only checks. Invalid restore records stop the edit. To supply trusted assemblies yourself, put `--reference Library.dll` before `edit` for each dependency. For one project, `edit --project-references` requires an error-free result and a verified restore or snapshot. An existing `obj/EditBear.references.json` must pass the snapshot checks in this mode. See `edit --help snapshot` for capture commands. Always build and run the project's tests after editing.

For `--before` and `--after`, one trailing line break ends the inserted snippet. Each extra break leaves one blank line. In Git Bash on Windows, prefix the invocation with `MSYS2_ARG_CONV_EXCL='//'` when passing comment or XML documentation arguments starting with `//` or `///`. This keeps those arguments intact while allowing normal drive-path conversion.

### Uneven literal counts across files

For one literal with different counts across a set of files, let the preview measure the group. If the preview finds twelve matches, repeat the command with that expectation.

~~~powershell
dotnet $cli edit --details 'Item?.cs' --replace-total 'amount = 25' 'amount = 30' --preview
dotnet $cli --summary edit 'Item?.cs' --replace-total=12 'amount = 25' 'amount = 30' --apply
~~~

Use a separate total for each replacement. Each `--next` begins another group and later replacements see earlier edits. Every total must be positive. An individual file can have zero matches for a particular literal if the full batch still changes that file. Overlapping matches, an incorrect total or a failed project check stop planning before writes.

A group total cannot detect matches moving between files. Use `--replace=1,2` to enforce one occurrence in the first file and two in the second. To count code matches inside selected method bodies, combine `--in` and `--replace-total`. File-wide literals can also match comments and strings.

~~~powershell
dotnet $cli edit Client.cs --in 'Fetch*' --replace-total 25 100 --preview
dotnet $cli --summary edit Client.cs --in=8 'Fetch*' --replace-total=12 25 100 --apply
~~~

The second command expects eight selected methods in the file and twelve matches across those methods. A method may contribute zero or several matches. Use `--replace=N` when every method must contain exactly N matches.

### Checked edits in projects with conditional code

An ordinary C# project edit checks the same symbol combinations before and after the change. For up to four distinct conditional symbols, this takes at most 16 configurations. When the edited file itself contains `#if`, use file-wide `--replace` and count every literal match, including inactive text. Multiple files can change together.

~~~powershell
dotnet $cli --summary edit Store.cs --replace=2 'int limit = 10' 'int limit = 20' --next Order.cs --replace 'Maximum = 10' 'Maximum = 20' --apply
if ($LASTEXITCODE -eq 0) { dotnet test --no-restore }
~~~

EditBear refuses a change to the directives, an unreachable branch in a changed conditional file, invalid alternate syntax or a new compiler error in any checked configuration. The entire batch remains unwritten. Semantic operations such as a rename still require unambiguous coverage. The check does not evaluate MSBuild or switch framework assemblies, so run the target builds and tests.

### C# symbol lookups and renames

Qualify a name to resolve explicit uses with Roslyn. For example, in EditBear's own source, `callers Execute` lists many candidates. `callers FindSymbolUseCase.Execute` finds the call through the local variable in `FindSymbolCommand`. Use `references` to include other uses such as method groups and `nameof`. Supply the declared parameter types for overloads, including `ref`, `in` or `out`. A namespace can distinguish types with the same name.

~~~powershell
.\EditBear.exe callers 'Sales.Store.Load(int)' App --next 'Sales.Store.Load(string)'
.\EditBear.exe references Customer.Email App
.\EditBear.exe rename 'Sales.Store.Load(int)' Fetch --root App --preview
.\EditBear.exe rename Customer.Email EmailAddress --root App --preview
.\EditBear.exe rename OrderService ProcessOrderService --root App --preview
~~~

Lookups and renames follow the connected source declarations of a contract, including other implementations and overrides. A type rename includes its explicit constructors and destructor. File paths, ordinary comments and strings stay unchanged. Unrelated symbols may already use the new name. EditBear checks references to both names for changes of binding. Check the reported scope before replacing `--preview` with `--apply`.

For an enum member, run `rename Canvas.Style.Solid Filled --root src --preview` from a directory that contains both the library and its callers. Use the common root so tests are included. With multiple C# projects, an enum-only batch follows direct and transitive project references. Each selected project binds against its own imports, verified packages and current source dependencies. Use simple SDK projects with one matching `net8.0` or `net10.0` target, default source items and literal project references. Ambiguous ownership, linked compile items and unverified imports can stop the operation. EditBear checks up to four project-specific conditional symbols and requires the same edits in every configuration.

For other refactors and loose sources the selected directory is one source compilation. A lookup can also use one C# file. Include all relevant sources and keep the directory stable. The CLI skips linked entries and build folders, uses local compiler and framework metadata, and recognizes explicit SDK implicit usings. It does not evaluate MSBuild conditions, imports, compile items, project boundaries, external packages or source generators. Qualified lookups report known hits and exit nonzero for an incomplete scan. Dynamic or unresolved references, possible VB uses, conditional compilation and external contracts can prevent a rename. Use a normal build and behavior tests to check the actual project, including generated code, external consumers, reflection and implicit calls.

To supply a missing dependency, use `--reference path/to/Library.dll` before the command, after `--summary` if present. Repeat for other trusted local assemblies. Paths are relative to the working directory. EditBear reads metadata without running the library. For example, `--reference EditBear.Tests/bin/Release/net10.0/nunit.framework.dll edit ...` can check an edit to this repository's tests after a local Release build.

### Combining C# refactorings

For a common naming change, quote a single `*` on each side. For example, to rename eight members of one C# type from `Get...` to `Fetch...`, run the preview and review the counts and files before applying.

~~~powershell
dotnet $cli rename 'Sales.Store.Get*' 'Fetch*' --root App --preview
dotnet $cli --summary rename 'Sales.Store.Get*' 'Fetch*' --expect 8 --root App --apply
~~~

The capture can be empty. The pattern selects ordinary methods, fields, enum members and non-indexer properties declared on the named type. If a name has overloads, supply declared parameter types, such as `'Sales.Store.Get*(int)'`. The optional `--expect` checks the selected member count on that type. The total declaration count can be larger because interfaces, overrides and partial declarations follow the selected members.

The planner binds all targets against the current compilation, applies one set of text changes and checks references to every old and new name for changes in binding. It rejects conflicts in the set before writing. Keep using `refactor ... --then ...` for dependent operations. Each step gets the preceding step's in-memory result.

For a shared C# signature or caller change, give the exact type and declared parameter types. Use `*` or `?` only in the method name. In this example the preview should show eight matches on `Sales.Store`. Interface declarations, overrides and calls have their own totals.

~~~powershell
dotnet $cli change-signature 'Sales.Store.Get*(int)' --add 'bool trace' --argument false --root App --preview
dotnet $cli --summary change-signature 'Sales.Store.Get*(int)' --add 'bool trace' --argument false --expect 8 --root App --apply
~~~

Apply requires `--expect N` for `change-signature` and `change-calls` patterns. Each method resolves its own parameter names and positions. Use `--add`, `--remove`, `--rename` or `--reorder`. For example, `change-calls 'Sales.Store.Get*(int)' --argument 1 --replace 25 50 --preview` checks that **each** selected method has at least one matching call. Named arguments follow the declared position. Combine a method rename with a single capture, such as `--rename-method 'Fetch*'`. Grouping parameters and threading an argument through a call graph still need an exact method.

When changing one method, select its original overload once. This command changes first-parameter literals from 25 to 50, adds a required parameter and renames the method. It covers the bound interface, implementations and callers together.

~~~powershell
.\EditBear.exe --summary change-signature 'Sales.Store.Load(int)' --add 'bool active' --argument false --replace-argument 1 25 50 --rename-method Fetch --preview
~~~

`--replace-argument` and `--rename-method` are optional after a parameter change. The one-based position refers to the original declaration even for reordered or named arguments. A missing match or a replacement on the removed parameter blocks the entire edit. To keep the signature, append `--rename-method Fetch` to `change-calls`. Use `--rename` for the parameter itself.

For related C# changes in one project, use one `refactor` command and build once. Each step sees the previous step's result, including newly extracted interfaces. Separate operations with `--then` and give one final mode. An optional `--root Directory` immediately before the mode selects the source tree and the base for relative paths. For text edits alone, group paths and replacements with `edit ... --next ...`.

~~~powershell
.\EditBear.exe --summary refactor edit Totals.cs --in Score --extract-lines 6-10 SumPositive --then extract-interface Totals.cs ITotals.cs --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

Supported steps are `edit` (C#), `rename`, `change-calls`, `change-signature`, `add-dependency` and `extract-interface`. The planner reuses compiler references and replaces changed syntax trees in memory. It compares compiler errors against the original project, then submits the final text of each changed file once. A failed step or a new compiler error prevents every write. An I/O failure can still leave completed writes on disk.

Reference searches, binding checks and final file plans can run across files in parallel. Results are collected in source order. Each compilation owns its semantic models. Changing even one file starts a fresh set because it can change what a name in another file refers to.

For signatures, select the declared overload. Use `--add 'bool active' --argument false` to append a required parameter, `--rename active enabled` to rename a parameter, `--reorder enabled,id` to reorder by name or `--remove enabled` to drop an unused parameter. Reordering adds argument names to preserve evaluation order. Removal refuses expressions that could have side effects. Optional and variable argument lists are outside this scope. The one-based argument index in `change-calls` identifies a parameter even when callers use named arguments. The supported replacement literals are bool, int and string.

For dependency injection, choose a concrete class with at most one simple instance constructor and a resolvable class or interface as the dependency. Supply a parameter, field or local, or one readable instance property on it such as `--argument context.Clock`. The value must be compatible at each construction site. Alias-qualified and target-typed constructions are included. Interface extraction includes public instance methods, properties, indexers and events from one public nonpartial class in a namespace. It retains generic parameters and constraints. The separate `implement` command still accepts the property subset described above.

For standalone `edit`, C# compiler checks run when the working directory contains a .csproj, for C# local renames and for statement extraction. Use `edit --check ...` to opt in for loose C# sources. Compiler checks cover the C# portion only. A normal build and behavior tests still check the project's actual configuration.

### Replacing repeated edits

Use the installed project skill for the ready-to-run invocation. In a source checkout, build the Release CLI first and set `$cli` to its absolute DLL path. For known targets, group the relevant writes and build in one shell request. Check each exit code, the verified file count and the build result. The CLI already times writes made with `--summary`. Use ordinary edits for the rest of a custom feature.

**Forward a value through callers.** If a service passes `CancellationToken.None` to a transport, select that service method and give the exact argument to replace. Use its declared parameter types for overloaded methods. Preview reports the sources of the value and the affected paths.

~~~powershell
dotnet $cli change-signature 'RemoteTracking.FindAsync(string)' --thread cancellationToken --from CancellationToken.None --preview
dotnet $cli --summary change-signature 'RemoteTracking.FindAsync(string)' --thread cancellationToken --from CancellationToken.None --apply
~~~

EditBear infers the type from one exact argument in the selected method. It replaces the argument with the new name and appends a required parameter. It follows calls back through intermediate methods, interfaces and overrides until an existing parameter supplies the value. The same command can forward a tenant clock with `--thread clock --from TimeProvider.System`. For built-in scalar types, the existing parameter must have the requested name as well as the expected type.

Review the source parameters for domain intent. Two clocks in the same method are ambiguous. A method with one clock can still have the wrong clock for the job. Include all callers in the C# scope. A path without an input, unsupported callback, name conflict, change in binding or new compiler error prevents the plan from writing. Only simple named types and direct arguments such as static fields, properties, defaults and literals are supported. Replacing a property removes that getter call. Verify behavior with the application's own tests.

**A model, DTO and their mappers.** If you know both class names, `--map-all` discovers mapping methods by their bound parameter and return types. Use the project directory as the working directory or specify `--root DIR` before the mode. Qualify either name with its namespace when necessary. Preview the matching files, then apply the same request.

~~~powershell
dotnet $cli propagate Parcel ParcelRecord --properties 'decimal InsuredValue' 'string? CurrencyCode' --map-all --set ParcelRecord.InsuredValue 'value * 100m' --set Parcel.InsuredValue 'value / 100m' --preview
~~~

Use one input and an object initializer per mapping. The checked workflow preserves input-based computations such as `item.Label.Trim()` and supports target-typed `new()`. Unsupported matching signatures or bodies stop the plan. Discovery excludes nested projects and does not follow wrapped return types such as `Task<Parcel>`, collection mappings or external mapping libraries.

To select files yourself, list the two class files before `--properties`. The compiler checks the full set of C# changes in one project. Nullable and project types are supported. Each requested property is copied directly unless a `--set` expression for the destination overrides it. Within that expression `value` stands for the corresponding property on the input. The command preserves unrelated overloads and refuses indirect projections, duplicate assignments and unused overrides.

~~~powershell
dotnet $cli --summary propagate Order.cs View.cs --properties 'decimal? Price' 'string Label = string.Empty' --map Show.cs Save.cs --set View.Price 'value * 100m' --set View.Label 'value.ToLowerInvariant()' --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore }
~~~

**An options object.** Use `--group` with the name or one-based position of the first parameter to move. This example moves `verbose` and all later parameters to public properties on a sibling class. The method takes a required `SendOptions options` argument. The refactoring updates bound uses, retains literal defaults and preserves the evaluation order of supplied arguments. Choose at least two ordinary built-in parameters of a single concrete class method. Review captures, parameter writes, name-sensitive uses and method groups separately.

~~~powershell
dotnet $cli --summary change-signature Store.Send --group verbose 'SendOptions options' --root App --apply
if ($LASTEXITCODE -eq 0) { dotnet build App --no-restore }
~~~

**One collaborator shared by several classes.** Use `--shared` for classes with simple primary constructors. For a new dependency, `--create` makes an empty public class beside the first target in its namespace and wires it in the same compiler-checked change. Supply a simple unused class name. For an existing concrete dependency with a parameterless constructor, omit `--create`. EditBear adds the new parameter and creates a single local before the first selected construction in each factory block. Use the parameter in the class body. An unread parameter can produce a warning until the custom logic uses it. Conditional constructions, name conflicts and indirect calls require review.

~~~powershell
dotnet $cli --summary add-dependency Reader Writer --shared Config --create --context --root App --apply
if ($LASTEXITCODE -eq 0) { dotnet build App --no-restore }
~~~

Request `--context` to review the original consumers. EditBear shows up to four methods calling multiple targets. It includes complete methods within a combined 4,000-character budget. For longer methods it selects up to eight lines showing calls and locals that pass a result onward. You can also see up to four method group references. When a reader produces an intermediate object consumed by a writer, decide which stage should enforce a rule before adding the implementation. Changes to parameter counts can break method groups. The excerpts rely on statically bound member accesses. Use `callers` with a method signature for a full lookup.

The same option also prints the planned source of the generated and target files immediately after the wiring step. It includes whole files up to a combined 12,000 characters and identifies omissions. In a chained refactoring later steps can change those files again. Leave `--context` off to keep source text out of the command output.

The report counts factory blocks separately from calls. When two calls in the same block use the dependency, they share one local. The first eight planned constructor calls show the updated line numbers and arguments from the in-memory project. Long statements use the first line as a sample. This limit only affects the report.

When the change includes CLI tests, use `--context --test-usage read write` with one or two actual command names. EditBear looks for exact string literals in calls inside methods with a recognized test attribute. It reports the first match per input in source order and includes nearby setup where it fits, up to 1,600 characters per input. The first fixture contributes up to 512 characters of complete setup and teardown methods. The report can also include one static helper class of up to 2,400 characters. Qualified type names identify both the fixture and the helper. This uses the existing C# compilation, so keep the test files under the selected root. The command reports missing matches and leaves the test code untouched. Run the requested checks separately.

When a test takes parameters, the first matching excerpt also shows the parameter list and the original case attributes. Read corresponding rows together to preserve the positions of the arguments, including terminal modes. Up to four complete attributes share a 512-character allowance with the parameter list. An oversized row is skipped so that a later small row can still be shown. EditBear reports omissions and never invokes data providers.

For a new CLI test fixture with a process-scoped environment variable, append `--fixture ConfigTests APP_SETTING` to the test inputs. Each selected call must bind to the same static launcher with an accessible string `CliPath` property. The new class goes beside that helper. Only its location, namespace, encoding and CLI path are reused. The plan keeps the original file under validation without replacing it. An incompatible launcher, missing input or conflicting destination stops the whole request before writing.

The fixture has no test framework dependency or assertions about application behavior. Import the project's framework and add the requested methods at `// Tests`. Await `InDirectory` to run a callback in an isolated folder with cleanup. Within that callback, await `Run` with the folder, a setting value or null, the expected exit code and the command arguments. It runs the actual CLI in the child process and returns standard output and error after checking the exit code. A null setting removes an inherited value. EditBear does not execute the launcher or read the setting.

To help trace the result of a call, the report samples up to eight other calls and twelve lines of related code from the original compilation. For nonprivate instance methods returning a project type, it looks for fields and properties of that type passed to a method in an initializer. It includes a receiver field's initializer when available. Static helpers used at multiple sampled calls share a 1,200-character source budget. These examples show how the type is used elsewhere. They do not establish that a particular value reaches those calls. Use the reported paths to inspect any missing details.

With `--help rename --rename --next --diff`, one request returns compact examples for a C# rename, a local rename, grouped edits and line previews. Use flags for edit options. When leading with `edit`, put standalone commands first. For example, `--help edit rename --diff` includes the project rename command. Starting with `--help edit --diff rename` requests detailed edit topics, including local rename. A bad topic rejects the whole list. For the full reference, the [line index](.agents/skills/editbear/references/commands.txt) distinguishes commands from edit topics.

For a single option, `edit --help replace` and `--help edit replace` show the same focused reference. For several options use `edit --help in replace`. Copying a counted option like `--in=8` selects its help section. Help ignores the value. The edit command validates it. Sections appear once in the requested order, so `edit --help before after body` returns two sections. For a local rename use `edit --help rename`. The form `--help edit rename` shows examples of both commands. Compiler checks show up to three distinct new errors. Project diagnostics come first, then errors follow source file and position order. When several files have the same error, the example stays consistent across parallel runs.

### Inspection and scoped edits

Use `inspect Store.cs --overloads Store.Load --next Cache.vb --overloads Save` to compare overloads in a single read. A bare method name includes all declaring types in that file. A type qualifier narrows the set. The result includes line numbers and method bodies when they fit in 4,096 characters. Larger sets produce a list of signatures. If the signatures alone exceed the limit, use a type qualifier or the file outline. Single-method reads and edits still require an unambiguous selector.

For related names, `inspect PeriodTest.cs 'Between*' --next Cache.vb 'Store.Read?'` uses the same output limit. Use one pattern per group with an optional exact type qualifier. Match `*` and `?` only in the method name and omit parameter types, `--comments` and `--around`. A `?` in `Lookup(int?)` remains part of the exact parameter type.

To make the same edit in a set of C# or VB.NET methods, quote a method name pattern with `*` for any number of characters or `?` for one. Each file must contain a match. The optional owner and parameter types are exact. VB ignores case. A pattern without a signature includes matching overloads.

~~~powershell
dotnet $cli edit --details Current.cs Legacy.vb --in 'Read*' --replace 25 100 --preview
dotnet $cli --summary edit Current.cs Legacy.vb --in=8 'Read*' --replace 25 100 --apply
~~~

Here `--in=8` checks for exactly eight methods **per file**. Each needs one matching code occurrence. Use `--replace=2` for two matches **per method** or `--replace=1,2` for one per C# method and two per VB method in this example. Preview reports the number of methods. Add `--details` before the files for their names and line numbers. Apply resolves the selection again. The count guard checks the number of matches, so review the selection again if the sources change.

For uneven method counts use `--in=2,3 'Read*'` to require two methods in the first file and three in the second. Counts follow expanded path order. Preview keeps every path and can show one shared count when all files have the same selection size. Use `--details` to see every method. Recheck the selection if other writers are active.

For `--replace-comment`, `--before`, `--after`, `--between` and C# local `--rename`, a pattern requires `--in=N` or a list of counts on apply. Each selected method must satisfy the operation. A missing local, duplicate anchor or broken XML comment stops the entire plan. A comment change can include documentation attached to a declaration without a body. Scoped `--between` edits check that both anchors remain visible afterwards. Preserve the line break after a single-line comment.

~~~powershell
dotnet $cli edit Current.cs Legacy.vb --in 'Read*' --replace-comment v25 v26 --preview
dotnet $cli --summary edit Current.cs Legacy.vb --in=2,3 'Read*' --replace-comment v25 v26 --apply
~~~

Consecutive operations of the same kind with distinct method names share a selection pass. Body edits check terminators and directives. Comment edits compare every segment outside comments and check the updated documentation. If a literal batch fails, the planner splits exact selectors in command order to locate the original error. Each later edit to the same method sees the previous version.

C# locals in separate methods have independent scopes. EditBear binds the locals and their references in one compilation, collects the file plans in request order, then checks bindings again after the combined change. The full compiler check still runs before the verified writes. For many changes close together, EditBear parses the updated text as one string. Small or sparse changes keep incremental parsing.

With `--in`, a line anchor for `--before` or `--after` can include code and its complete trailing line comment. Prefer a short, unique piece of code. If using `--replace` to append after such a line, keep the original match verbatim before the newline. Use `--replace-comment` to change the comment itself.

Combine lookups with `inspect Item.cs --outline 'Read(int)' Save Legacy.vb Service.cs Load`. Each .cs or .vb argument starts a new file, so include parentheses for a qualified selector ending in either extension, such as `Parser.Cs()`. Use `--outline` before the selectors to include the file outline. EditBear parses each file group once and reports the requested sections in order. Multi-file results carry path labels.

Use `inspect Item.cs 'Read(int)' --around limit` for a focused excerpt. Supply one method per file and a case-sensitive, single-line literal. The first two matching lines each get up to four lines of context on either side, clipped to the method. Overlapping excerpts merge. Headers give one-based file lines. Inspection includes comments and string contents. Check the full method when control flow outside the excerpt matters.

Use `inspect File.cs` or `inspect File.vb` for a compact outline. Add a method selector for its declaration and body. C# inspection follows active branches with file-defined symbols only. A method's source includes any directives inside it. VB inspection, scoped edits and comments use the same case-insensitive Roslyn method selector. Multiline signatures and classes with property blocks are supported. VB body edits check syntax before and after each change. Keep statements on separate lines and avoid VB directives. The inline `Class X : Implements I` header is supported. Run a normal project build to check types and callers.

`MethodSelector` matches a name, an optional containing type and an optional list of parameter types. Use `Read`, `Item.Read`, `Read()` or `Item.Read(int, string)`. Match the declared spelling and include `ref`, `out`, `in` or `ByRef` where applicable. VB supports simple typed parameters such as `ByVal key As String`. Each lookup stays within the requested file and must identify exactly one method. Explicitly partial classes allow method inspection and body changes. Member generation remains restricted because a different file may already declare the member.

Put file-wide changes first. Use `--properties 'int Rank' 'string Title'` across both languages or `--property 'Rank As Integer'` in VB. Add an initializer explicitly when needed, such as `'string Title = ""'`. `--add-method` takes a complete method. `--add-dependency IClock` adds a field and an assignment and creates or extends a constructor. Review constructor callers. `--in Method` limits subsequent literal edits to the body until the next scope or file group. Each step uses the prior step's result.

Within a C# scope, `--rename size limit` resolves one local and follows bound uses through loops and lambdas. It refuses ambiguous locals, inferred projection names and `nameof` uses. Use `--extract-lines 6-10 Helper` for complete sibling statements on one-based file lines. Data-flow analysis supplies the inputs and at most one output. Use a synchronous method and avoid escaping jumps, captured values and multiline string data. The shorter `--extract Helper` forwards plain arguments for a single return expression. VB supports numeric functions with explicit numeric parameters and a single Return, preceded by one Dim for rename.

The `diagnostics` command reads plain English build output from stdin, prints distinct errors and warnings, and returns nonzero on a reported failure or unknown outcome. Keep the build process exit code separately. No build tool is launched by EditBear.

For a C# method, read the declaration alone and send only the new body. The spelling and case must match. C# method body edits reject syntax errors, ambiguous selectors and declarations without bodies. `--in` replacements and `--body` preserve surrounding `#region`, `#nullable` and `#pragma warning` directives. Use `--in` with `--replace` to edit code inside a region in the body. Other directives block these edits. In particular, `#if` can hide declarations from the parser.

~~~powershell
.\EditBear.exe inspect Item.cs GetCount
.\EditBear.exe edit Item.cs --body GetCount 'return items.Count;' --apply
~~~

For a block, supply statements without outer braces. The new content replaces everything between the braces, including comments. For an expression body supply only the expression, such as `'items.Count'`. Use exact edits for multiline string literals or ambiguous signatures. The CLI checks syntax, then uses the existing planner, preview and write verification. Build and run behavior tests separately.

Use one `--body` per exact method. For example, if `Total` has a block and `Count` uses an expression body, the following request changes both.

~~~powershell
dotnet $cli --summary edit Cart.cs --body Total 'return quantity * price;' --body Count 'items.Count' --apply
~~~

Consecutive C# body edits for distinct targets can share a parse and a check of the updated file. EditBear checks each snippet in its declaration and preserves the original method boundaries. When a group fails, EditBear checks the requests in command order to identify the first error. An edit that repeats a method sees the previous change. Use declared parameter types for overloads. Body replacements require exact selectors.

For methods that share a name, include the same parts of each selector. For example, `--in 'Read(int)' --rename size limit --in 'Read(string)' --rename count length` can use one C# compilation for both lookups. The same applies to different owners such as `Current.Read` and `Archive.Read`. Repeated targets and selectors that might identify the same declaration are processed sequentially. The compiler still checks the final bindings before writing.

Put each group's paths before its changes. Use `--next` to refine a selection or start a new one. Repeated paths across groups accumulate changes in order, with one write per file. Each group starts at file scope. Independent files retain their own write outcomes. An empty search, unexpected match count, overlapping matches or duplicate path within one group prevents writes across the request. End with one `--preview` or `--apply`.

In a C# project, repeat `--rename` after one `--in` to change more than one local in a method. Each step sees the names from earlier steps. To swap `low` and `high`, use an unused temporary name in between. Each file is written once.

~~~powershell
dotnet $cli --summary edit A.cs B.cs --in Get --rename low temp --rename high low --rename temp high --apply
~~~

For a rename and a value change in the same C# method, give both files and one selector. In a trusted, restored VSTest project, this changes the bound `pageSize` local and the one literal `25` in each `Get`, then runs the Release tests.

~~~powershell
& "$eb/fix.ps1" Tests -c Release A.cs B.cs --in Get --rename pageSize maxRows --replace 25 30 --apply
~~~

Within a file, changes follow command order. A replacement can refer to a renamed local, and a later rename can bind a local introduced by that replacement.

For method-scoped C# renames in one project, the [planner](Editing/PlanEditing/PlanEditingUseCase.cs) checks the first file in order. Independent files can then share one compilation per rename step. When at least 64 remaining files cover half the compilation or more, the planner checks the compilation for errors once. If it finds any, each selected method gets its usual diagnostic check so an unrelated error cannot change which rename fails. The final project check still runs on the proposed text. Before another name lookup, EditBear installs the changed syntax trees in source order and keeps the untouched trees. Each semantic model belongs to the compilation that produced it.

File-wide edits, extractions and edits that can affect another file's declarations run in file order. This includes struct methods, where capturing a primary constructor parameter can introduce a field and change whether the type satisfies an `unmanaged` constraint. Each `--next` group sees the completed edits from earlier groups.

If two files have errors, the first file in the request takes priority even if its problem occurs at a later step. No files are written on a planning failure.

~~~powershell
dotnet $cli --summary edit Api.cs Jobs.cs --in Load --rename pageSize maxRows --next Policy.cs --replace 25 30 --apply
~~~

~~~powershell
.\EditBear.exe edit Limits.cs Limits.vb --replace 'Math.Min(value, 25)' 'Math.Min(value, 80)' --preview
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --between 'Math.Min(' ', OriginalCap)' 'Math.Max(value, 3)' --apply
.\EditBear.exe edit A.cs --replace 'int id' 'long id' --next B.vb --replace 'id As Integer' 'id As Long' --apply
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --replace=2 'Math.Min(value, 25)' 'Math.Min(value, 80)' --apply
.\EditBear.exe edit Customer.cs --after 'public int Id { get; set; }' 'public string Name { get; set; } = string.Empty;' --apply
.\EditBear.exe edit Customer.vb --before 'End Class' '    Public Property Name As String' --apply
~~~

- Each search is case-sensitive, including in VB. File-wide searches and insertion anchors are literal. With `--in`, replacements skip comments, string contents and partial numbers. For example, `--replace 25 30` leaves `125`, `25.5`, `25L` and `limit25` alone. Match the whole numeric or quoted literal to replace it. A successful write verifies bytes. Build and run behavior tests separately.
- Ambiguous literal edits show two one-based line and column positions in the current plan, including earlier changes. For excess matches the pair identifies the last allowed match and the first extra one. No source text is printed in this error.
- Use `edit First.cs Second.vb --replace=1,2 Old New --apply` for different exact counts. Supply one positive count per expanded path in group order. Any mismatch prevents writes.
- By default, every search must match exactly once per file. Use `--replace=2` to replace exactly two non-overlapping occurrences per file. Any positive count is supported. Insertion anchors must remain unique.
- Quote filename patterns such as 'Current/Limit?.cs' or 'Legacy/*.vb'. EditBear expands each pattern in one directory and skips hidden and system files. Empty matches and duplicate targets within a group fail validation. Apply resolves the patterns again, so use explicit paths when the target set must stay fixed.
- Repeat flags to chain edits in a single file. Later searches see previous changes. An empty replacement removes the matched text.
- `--between Start End Text` keeps both literal anchors. Each must occur exactly once in the file, in order and without overlap. The replacement covers every character inside, including comments and line breaks. Supply indentation explicitly. An empty string clears the span and adjacent anchors allow insertion. Use `--replace` when you need to validate the old contents. This option is specific to the edit CLI.
- Before and after take a unique fragment spanning one or more lines. They insert beside the first or last nonblank line of the match and inherit its indentation. Repeating an insertion can add another copy.
- In a method-scoped `--replace`, match the old text exactly. At the first token on a line, start the new block flush left and use relative indentation. If every nonblank continuation already carries the line's indent, EditBear treats it as explicit. Mid-line matches, multiline string data and file-wide replacements stay literal.
- When adding a method or moving a C# method, EditBear follows the nearest gap between members for blank-line spacing. With fewer than two existing members it keeps compact spacing.

~~~powershell
.\EditBear.exe edit Limits.cs --replace 'Math.Min(value, 25)' 'Math.Min(value, 80)' --next Customer.vb --after 'Public Property Id As Integer' 'Public Property Name As String' --preview
~~~

### Moving a C# method

To place the method beside an existing method use `--before Validate` or `--after 'Save(int)'` before the final flag. Missing or ambiguous anchors fail before writes. Without a placement flag the method goes at the end of the class.

Use `move-method Source.cs 'Source.Load(int)' Target.cs --preview` to plan a move, then `--apply` to write. The target must contain one nonpartial top-level class. EditBear moves the declaration with its attached comments, adjusts indentation and preserves each file's encoding. The source is removed only after the destination write verifies. If the second write fails, inspect both files for duplicate declarations. Resolve callers, imports and access to other members separately.

### Moving tests and managing source files

Use `move-tests OldTests.cs Saves 'Loads(int)' NewTests.cs --preview` to select one or more C# test methods. The same placement options as `move-method` apply. The planner resolves all selectors against the original file, preserves source order and moves attached attributes and comments. Newlines inside multiline string tokens retain their original spelling. The destination must accept each new name. Test attributes are recognized by syntax. Review imports, setup, data providers and fixture dependencies before running the tests.

Use `move-file OldTests.cs Billing/OldTests.cs --preview` to relocate a whole C# or VB file. The destination must be new and keep the same extension. Apply creates missing directories and verifies the destination bytes before removing the original. Project entries and namespaces stay unchanged.

Use `delete-files Obsolete.cs Legacy.vb --preview` to review explicit paths, then replace `--preview` with `--apply` for permanent removal. Both file commands use the source locks and recheck the planned bytes. Removal checks the file again under a temporary sibling name before discarding it. An I/O failure can leave a partial deletion or both copies of a moved file. Check the reported paths before retrying.

## Create and extract files

Use `inspect` to check an outline or method before editing. For a type split, `extract-types --all Models.cs --preview` lists proposed files. Choose the declarations you need before applying.

~~~powershell
.\EditBear.exe inspect Orders.cs 'Store.Load(int)'
.\EditBear.exe extract-enums Orders.cs Status Priority Invoices.cs Payment --preview
.\EditBear.exe create-classes Models Sample.Models Item Order --next Services Sample.Services Catalog --internal --sealed --preview
~~~

Replace the final `--preview` with `--apply` to write. Each command validates all its groups and rejects overlapping paths before writing. Run different commands separately and check the exit code after each. A failure in a later command leaves earlier commands' writes in place.

With `extract-enums`, each C# path starts a new group of enum names. Enums move into the source directory’s `Types` folder. Sources already in `Types` keep their destinations there. A retry can reuse an identical destination while counting only new writes. Multiple sources require a mode. The original single-source form `extract-enums Orders.cs Status` still writes immediately.

`create-classes` takes a directory, a namespace and class names. It creates missing folders and one `Name.cs` per class. Use a dot-separated ASCII namespace. Each `--next` starts a fresh group with its own directory and namespace. Options are `--public` (default) or `--internal`, and `--plain` (default), `--sealed`, `--abstract` or `--static`. To print declarations only, pass the names and class options without the command or a file mode.

`extract-types` moves named top-level classes and records, including record structs, into sibling `Name.cs` files. It preserves the namespace, imports, declaration comments and attributes, encoding, and declaration text. Global usings and assembly or module attributes stay in the original file. Use ASCII names and a source file with a file-scoped namespace. The command rejects ambiguous names, partial declarations selected for extraction, and files containing preprocessor directives or file-local types.

Moving declarations can change caller file and line information and the order in which the compiler emits module initializers. Review and build the edited project after extraction.

~~~powershell
dotnet run -- extract-types Orders/OrderModels.cs OrderLine OrderSummary --preview
dotnet run -- extract-types Orders/OrderModels.cs OrderLine OrderSummary --apply
~~~

Resolve paths from the working directory. On Windows, use drive-letter or UNC paths. Extended spellings must use names that are also valid in ordinary Windows paths. An I/O failure during apply can leave completed writes in place.

## Architecture

[Program.cs](Program.cs) selects the command and its factory. The command owns the user operation, including exit codes, messages and verified write counts. The factory wires concrete dependencies for the selected command. Each invocation owns its locks, timers and compilation state.

### Wiring a command

Follow [DiscoveryCommandFactory](Discovery/DiscoveryCommandFactory.cs) to see how `map` and symbol lookups share file discovery. [ProjectMapOrchestrator](Discovery/ProjectMap/ProjectMapOrchestrator.cs) parses the workspace, discovers files and reads the projects. The command calls one orchestrator for that whole section of work.

[LookupOrchestrator](Discovery/Symbols/LookupOrchestrator.cs) takes a different route when the selector needs binding. Bare names can search the selected files directly. A qualified selector needs syntax trees, a compilation and matching declarations first. The guard that selects the route stays in the orchestrator. Each use case owns the rules for its own operation.

### Reading a workflow from the top down

- A command can call a single use case or coordinate several orchestrators. Keep a parsed request at the lowest level that needs it for all its consumers.
- An orchestrator calls use cases through `Execute`. Each named result makes a step visible in the debugger. Use a short comment above each call to explain its purpose.
- An [IUseCase](Shared/IUseCase.cs) accepts one typed request and returns a [Result](Shared/Result.cs). A success carries the output. A failure skips dependent work. If a write partly completed, the command reports the verified changes before the error.
- When a step needs two earlier results, pass both to `Execute`. The request joins the successful values. See [CheckEditProjectOrchestrator](Editing/CheckEditing/CheckEditProjectOrchestrator.cs) for the choice between a captured build and restored packages.

Put a single operation’s details in its private methods. Keep its request and result alongside it. Share rules at the narrowest common owner. For example, [SourceWriter](Writing/SourceWriter.cs) checks paths and original bytes, stages replacements and verifies the files on disk. [ChangeReport](Writing/ChangeReport.cs) formats the result without rereading the source. See [AGENTS.md](AGENTS.md) for the contributor rules.

### Keeping EditBear small

Before adding a command, flag or layer, name the recurring task it improves and the step it removes. If one agent guessed the wrong syntax, first try a clearer example or error message. A reproducible wrong edit warrants a fix even if it happened only once.

- **Use one planner for the same edit.** Standalone commands, grouped edits and project checks should agree on the order and meaning of text changes. A pair of literal replacements can leave invalid C# between steps. Check the combined result before writing and check earlier only when the next operation needs valid syntax or symbol information. Test the same edit from the project root and the file's folder.
- **Keep coordination thin.** Before introducing an orchestrator, name the dependency it manages. Counting use cases alone cannot tell you whether they need coordination. Call a single use case directly.
- **Report verified results once.** Take paths, counts and actions from the operation result. Use one timer and one summary path. Avoid replaying the command or rereading source to describe the work.
- **Keep file replacement simple.** Preserve the [stale-file check, same-directory rename and byte verification](#default-write-verification). Avoid custom source backups, recovery logs and rollback of completed writes.
- **Leave project policy to the caller.** Running without arguments shows help. Only an explicit `setup --apply` installs `.agents/skills/editbear/SKILL.md`. Preserve existing files and project instructions. Generate property initializers only on request.
- **Keep the CLI self-contained.** The source download must build offline with the installed SDK. Reuse analysis within a command before considering a persistent index or background service.

For a speed or token claim, compare the same task through a successful build, including discovery, skill loading, help, retries and output. Report command-only measurements separately. A shorter command can cost more overall if it requires another lookup.

## Developer verification

### Profiling a Debug command

Build from a Git checkout in Debug. An attached debugger receives the workflow trace when the command finishes. To collect CSV files without a debugger, set `EDITBEAR_PROFILE` to an existing absolute directory. Each invocation creates a separate file. This PowerShell example restores the previous setting after one command.

~~~powershell
dotnet build EditBear.csproj -c Debug
if ($LASTEXITCODE) { throw 'Debug build failed' }
$profiles = New-Item -ItemType Directory -Path "bin/profiles/$([guid]::NewGuid())" -Force
$previous = $env:EDITBEAR_PROFILE
try {
    $env:EDITBEAR_PROFILE = $profiles.FullName
    dotnet ./bin/Debug/net10.0/EditBear.dll focus WorkflowTrace
    if ($LASTEXITCODE) { throw 'Command failed' }
} finally {
    $env:EDITBEAR_PROFILE = $previous
}
Get-ChildItem $profiles.FullName -Filter 'editbear-*.csv' | Import-Csv |
    Sort-Object { [double]$_.self_ms } -Descending | Format-Table
~~~

Each row identifies the operation, its parent, the call route and the outcome. A failed input marks the dependent step as skipped with zero cost. A branch that the command never reaches has no row. Count rows for an operation excluding skipped steps to get its invocation count. Arguments, paths, source text, values and error messages stay out of the trace.

Use `self_ms` and `self_bytes` to rank work without counting children twice. The inclusive columns cover the complete call. Allocation deltas include managed allocations across all threads, including parallel workers. Deferred sequences cost time where they are enumerated. Timing starts at `Command.Run` and excludes process startup and writing the trace. Debug measurements include instrumentation overhead. Use Release builds and an external timer to confirm improvements.

The SDK generates the interceptors for the synchronous CLI calls in Debug. Release builds, native publishing and source downloads omit the profiler.

### Testing the source archive

In a Git checkout, run the NUnit suite and test a clean source archive separately.

~~~powershell
dotnet test EditBear.Tests/EditBear.Tests.csproj -c Release
git archive HEAD --format=zip --output=bin/source.zip
~~~

The archive contains only the CLI sources, project file and skill. Extract it into an empty directory, point `NUGET_PACKAGES` at an empty folder, then run `dotnet build` and `dotnet ./bin/Debug/net10.0/EditBear.dll map`. The result should list only EditBear.csproj.

## Direction

Measure total agent tokens and elapsed time against equivalent direct edits. Grow the command set around recurring work. Keep the CLI as the first interface and add a thin MCP adapter if a client needs it.

### Coordinating development sessions

1. Pick one recurring task. Write down the expected result, what must stay unchanged and what is out of scope. Keep the previous executable for comparison.
2. Give implementation and test sessions separate files and the same public contract. Have an independent reviewer try to produce a wrong edit that still succeeds. Use disposable synthetic projects.
3. The coordinator reviews the combined diff, reproduces failures and runs NUnit, the portable self-rebuild and focused behavior checks. Check for added dependencies, offline compatibility and package growth.
4. Compare with direct editing and the previous command on the same input. Report failures, elapsed time and token usage separately. Keep the change small, document supported cases and push a verified checkpoint before expanding scope.
