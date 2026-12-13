# EditBear design

EditBear gives coding agents compact commands for repeatable source edits. The agent decides what to change, EditBear does the mechanical work, and the agent reviews the result.

## Source workflow

Download the [source ZIP from main](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) or clone the repository. With the .NET 10 SDK installed, run `dotnet build` in the project root. Use `dotnet ./bin/Debug/net10.0/EditBear.dll` in place of `.\EditBear.exe` in the examples below. Run `install --help` on that CLI for Claude Code setup.

The CLI uses the SDK's Roslyn assemblies. Its default build reads only local sources and requires no NuGet packages. Keep the whole output directory together. The developer solution in `eng/EditBear.slnx` also includes NUnit tests. Tests and optional local Native AOT benchmarks have separate prerequisites. Run online benchmarks on synthetic inputs only.

The optional Native profile runs [PackReferences](eng/PackReferences.cs) at publish time. It embeds the metadata Roslyn needs for binding and omits the method bodies. This reduced the Windows x64 executable from 36.2 MB to 25.1 MB here. The executable works by itself. To exercise a particular local build in the CLI tests, set `EDITBEAR_TEST_CLI` to its absolute path before running `dotnet test EditBear.Tests/EditBear.Tests.csproj`. Leave it unset to test the managed project build.

Each `.cs` argument starts a new group. When the paths and names are known, request the moves together, check the reported paths, then run the project's usual build. Inspect the affected declarations if a name or scope is uncertain. There is no need to reproduce their bodies in a prompt or patch.

~~~powershell
.\EditBear.exe extract-types Small/Models.cs OrderLine OrderTotal Large/Models.cs StockIndex WarehouseTotals --apply
.\EditBear.exe extract-types --all Orders/Order.cs Billing/Invoice.cs --preview
~~~

`--all` selects top-level classes and records except those matching the filename, ignoring case. Other declarations stay put. Moving every declaration can leave a header-only file. A file with nothing to move or an unsupported selection fails validation for the whole request.

Multiple sources are planned in parallel. The command locks the affected files and checks all paths before applying independent edits in parallel. Results follow argument order. An I/O failure can leave completed edits in place. YAML batches retain their ordered writes.

## Default write verification

All commands that write files reread each final path and compare its bytes with the plan, including any encoding preamble. This includes standalone edits, extractions, class generation, YAML and interactive batches. Preview only validates the plan. A successful apply lists the changed paths and the number of verified writes. An existing identical extraction output can be reused without a write and is excluded from that count.

EditBear stages new bytes in the same directory, checks the original bytes again, then renames the staged file over the source. It keeps no backup. If verification fails, inspect the reported paths. File locks coordinate EditBear processes. A save from another editor between the last check and the rename can still be overwritten.

When the files, scope and change are clear, skip the preliminary inspection and preview. In one shell call, apply the edit with `--summary` and run the build only if the edit succeeds. Review the paths, verified count and build result. Use targeted tests for behavior.

If context is missing, group independent lookups and command help in one shell call. Include declared parameter types for overloads. Preview wildcards with `--preview` and review the matches before applying. Check each command's result because a later success can hide an earlier error.

### Sharing the result

Prefix a write with `--summary`, for example `.\EditBear.exe --summary rename 'Store.Load(int)' Fetch --apply`. The CLI keeps the path list and ends a successful write with a short line an agent can post. One example is “🐻 EditBear renamed Store.Load(int) to Fetch (2 calls). Verified 2 files in 254 ms.”

In a successful summary, three or more simple filenames can share a directory and extension. Under `Changed .cs files in Models`, the list `Item Order{3..5}` means `Models/Item.cs` and `Models/Order3.cs` through `Models/Order5.cs`. A range requires every number. Gaps and zero padding stay explicit. Previews and the default output keep individual paths.

Timing starts inside the CLI before dispatch and includes planning, writing and verification. It excludes process startup, builds and tests. Interactive batches start a fresh timer at each `:apply`. The counts use the resolved changes and verified paths, with no additional source reads or history files. For several commands, combine their results once at the end of the reply. Report verified writes if a file was written more than once. A preview, read-only verification, failure or setup with nothing to write has no 🐻 line.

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

A generator defect can produce matching bytes and still assign the wrong value. The independent benchmark runs both constructors and checks every property.

## Editing existing C# and VB.NET files

Use `COMMAND --help` for one command and `edit --help replace` for one edit operation. To locate a declaration, use `definitions GetOrders Services`. Omit the path to search the current directory. Use `find` for all matches, `references` for uses and `callers` for likely invocations. Bare names match across types and overloads. Indented matches belong to the preceding path.

### C# symbol lookups and renames

Qualify a name to resolve explicit uses with Roslyn. For example, in EditBear's own source, `callers Execute` lists many candidates. `callers FindSymbolUseCase.Execute` finds the call through the local variable in `FindSymbolCommand`. Use `references` to include other uses such as method groups and `nameof`. Supply the declared parameter types for overloads, including `ref`, `in` or `out`. A namespace can distinguish types with the same name.

~~~powershell
.\EditBear.exe callers 'Sales.Store.Load(int)' App
.\EditBear.exe references Customer.Email App
.\EditBear.exe rename 'Sales.Store.Load(int)' Fetch --root App --preview
.\EditBear.exe rename Customer.Email EmailAddress --root App --preview
.\EditBear.exe rename OrderService ProcessOrderService --root App --preview
~~~

Lookups and renames follow the connected source declarations of a contract, including other implementations and overrides. A type rename includes its explicit constructors and destructor. File paths, ordinary comments and strings stay unchanged. Unrelated symbols may already use the new name. EditBear checks references to both names for changes of binding. Check the reported scope before replacing `--preview` with `--apply`.

The selected directory is one source compilation. A lookup can also use one C# file. Include all relevant sources and keep the directory stable. The CLI skips linked entries and build folders, uses local compiler and framework metadata, and recognizes explicit SDK implicit usings. It does not evaluate MSBuild conditions, imports, compile items, project boundaries, external packages or source generators. Qualified lookups report known hits and exit nonzero for an incomplete scan. Dynamic or unresolved references, possible VB uses, conditional compilation and external contracts can prevent a rename. Use a normal build and behavior tests to check the actual project, including generated code, external consumers, reflection and implicit calls.

To supply a missing dependency, use `--reference path/to/Library.dll` before the command, after `--summary` if present. Repeat for other trusted local assemblies. Paths are relative to the working directory. EditBear reads metadata without running the library. For example, `--reference EditBear.Tests/bin/Release/net10.0/nunit.framework.dll edit ...` can check an edit to this repository's tests after a local Release build.

### Combining C# refactorings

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

For dependency injection, choose a concrete class with at most one simple instance constructor and a resolvable class or interface as the dependency. An existing compatible parameter, field or local must be visible at each construction site. Alias-qualified and target-typed constructions are included. Interface extraction includes public instance methods, properties, indexers and events from one public nonpartial class in a namespace. It retains generic parameters and constraints. The separate `implement` command still accepts the property subset described above.

For standalone `edit`, C# compiler checks run when the working directory contains a .csproj, for C# local renames and for statement extraction. Use `edit --check ...` to opt in for loose C# sources. Compiler checks cover the C# portion only. A normal build and behavior tests still check the project's actual configuration. Keep the existing YAML format for file-based batches.

### Inspection and scoped edits

Combine lookups with `inspect Item.cs --outline 'Read(int)' Save Legacy.vb Service.cs Load`. Each .cs or .vb argument starts a new file, so include parentheses for a qualified selector ending in either extension, such as `Parser.Cs()`. Use `--outline` before the selectors to include the file outline. EditBear parses each file group once and reports the requested sections in order. Multi-file results carry path labels.

Use `inspect Item.cs 'Read(int)' --around limit` for a focused excerpt. Supply one method per file and a case-sensitive, single-line literal. The first two matching lines each get up to four lines of context on either side, clipped to the method. Overlapping excerpts merge. Headers give one-based file lines. Inspection includes comments and string contents. Check the full method when control flow outside the excerpt matters.

Use `inspect File.cs` or `inspect File.vb` for a compact outline. Add a method selector for its declaration and body. C# inspection follows active branches with file-defined symbols only. A method's source includes any directives inside it. VB inspection and body edits accept a simple interface before the class and an inline `Class X : Implements I` header. Declarations must fit on one line. VB name lookup ignores case. Its structural checks do not validate statement syntax. Avoid VB directives, complex declarations, XML and multiline strings. Use a normal project build after editing.

`MethodSelector` matches a name, an optional containing type and an optional list of parameter types. Use `Read`, `Item.Read`, `Read()` or `Item.Read(int, string)`. Match the declared spelling and include `ref`, `out`, `in` or `ByRef` where applicable. VB supports simple typed parameters such as `ByVal key As String`. Each lookup stays within the requested file and must identify exactly one method. Explicitly partial classes allow method inspection and body changes. Member generation remains restricted because a different file may already declare the member.

Put file-wide changes first. Use `--properties 'int Rank' 'string Title'` across both languages or `--property 'Rank As Integer'` in VB. Add an initializer explicitly when needed, such as `'string Title = ""'`. `--add-method` takes a complete method. `--add-dependency IClock` adds a field and an assignment and creates or extends a constructor. Review constructor callers. `--in Method` limits subsequent literal edits to the body until the next scope or file group. Each step uses the prior step's result.

Within a C# scope, `--rename old new` resolves one local and follows bound uses through loops and lambdas. It refuses ambiguous locals, inferred projection names and `nameof` uses. Use `--extract-lines 6-10 Helper` for complete sibling statements on one-based file lines. Data-flow analysis supplies the inputs and at most one output. Use a synchronous method and avoid escaping jumps, captured values and multiline string data. The shorter `--extract Helper` forwards plain arguments for a single return expression. VB supports numeric functions with explicit numeric parameters and a single Return, preceded by one Dim for rename.

The `diagnostics` command reads plain English build output from stdin, prints distinct errors and warnings, and returns nonzero on a reported failure or unknown outcome. Keep the build process exit code separately. No build tool is launched by EditBear.

For a C# method, read the declaration alone and send only the new body. The spelling and case must match. Syntax-aware C# edits use the existing Roslyn parser and reject syntax errors, directives, ambiguous selectors and declarations without bodies. They do not load a solution or resolve symbols.

~~~powershell
.\EditBear.exe inspect Item.cs GetCount
.\EditBear.exe edit Item.cs --body GetCount 'return items.Count;' --apply
~~~

For a block, supply statements without outer braces. The new content replaces everything between the braces, including comments. For an expression body supply only the expression, such as `'items.Count'`. Use exact edits for multiline string literals or ambiguous signatures. The CLI checks syntax, then uses the existing planner, preview and write verification. Build and run behavior tests separately.

Put each group's paths before its changes. Use `--next` to refine a selection or start a new one. Repeated paths across groups accumulate changes in order, with one write per file. Each group starts at file scope. Independent files are planned and written in parallel. An empty search, unexpected match count, overlapping matches or duplicate path within one group prevents writes across the request. End with one `--preview` or `--apply`.

~~~powershell
.\EditBear.exe edit Limits.cs Limits.vb --replace 'Math.Min(value, 25)' 'Math.Min(value, 80)' --preview
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --between 'Math.Min(' ', OriginalCap)' 'Math.Max(value, 3)' --apply
.\EditBear.exe edit A.cs --replace 'int id' 'long id' --next B.vb --replace 'id As Integer' 'id As Long' --apply
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --replace=2 'Math.Min(value, 25)' 'Math.Min(value, 80)' --apply
.\EditBear.exe edit Customer.cs --after 'public int Id { get; set; }' 'public string Name { get; set; } = string.Empty;' --apply
.\EditBear.exe edit Customer.vb --before 'End Class' '    Public Property Name As String' --apply
~~~

- Each search is case-sensitive, including in VB. File-wide searches and insertion anchors are literal. With `--in`, replacements skip comments and string contents. Match an entire quoted literal to replace it. A successful write verifies bytes. Build and run behavior tests separately.
- Ambiguous literal edits show two one-based line and column positions in the current plan, including earlier changes. For excess matches the pair identifies the last allowed match and the first extra one. No source text is printed in this error.
- Use `edit First.cs Second.vb --replace=1,2 Old New --apply` for different exact counts. Supply one positive count per expanded path in group order. Any mismatch prevents writes.
- By default, every search must match exactly once per file. Use `--replace=2` to replace exactly two non-overlapping occurrences per file. Any positive count is supported. In YAML or interactive mode, add `count: 2` to a replacement step. Insertion anchors must remain unique.
- Quote filename patterns such as 'Current/Limit?.cs' or 'Legacy/*.vb'. EditBear expands each pattern in one directory and skips hidden and system files. Empty matches and duplicate targets within a group fail validation. Apply resolves the patterns again, so use explicit paths when the target set must stay fixed.
- Repeat flags to chain edits in a single file. Later searches see previous changes. An empty replacement removes the matched text.
- `--between Start End Text` keeps both literal anchors. Each must occur exactly once in the file, in order and without overlap. The replacement covers every character inside, including comments and line breaks. Supply indentation explicitly. An empty string clears the span and adjacent anchors allow insertion. Use `--replace` when you need to validate the old contents. This option is specific to the edit CLI.
- Before and after take a unique fragment spanning one or more lines. They insert beside the first or last nonblank line of the match and inherit its indentation. Repeating an insertion can add another copy.
- In a method-scoped `--replace`, match the old text exactly. At the first token on a line, start the new block flush left and use relative indentation. If every nonblank continuation already carries the line's indent, EditBear treats it as explicit. Mid-line matches, multiline string data and file-wide replacements stay literal. The supported YAML shape uses single-line, single-quoted literals. Double a literal apostrophe inside quotes. A batch accepts one step per source.
- When adding a method or moving a C# method, EditBear follows the nearest gap between members for blank-line spacing. With fewer than two existing members it keeps compact spacing.

~~~yaml
steps:
  - edit:
      from: Limits.cs
      find: 'Math.Min(value, 25)'
      replace: 'Math.Min(value, 80)'
  - edit:
      from: Customer.vb
      find: 'Public Property Id As Integer'
      after: 'Public Property Name As String'
~~~

### Moving a C# method

To place the method beside an existing method use `--before Validate` or `--after 'Save(int)'` before the final flag. Missing or ambiguous anchors fail before writes. Without a placement flag the method goes at the end of the class.

Use `move-method Source.cs 'Source.Load(int)' Target.cs --preview` to plan a move, then `--apply` to write. The target must contain one nonpartial top-level class. EditBear moves the declaration with its attached comments, adjusts indentation and preserves each file's encoding. The source is removed only after the destination write verifies. If the second write fails, inspect both files for duplicate declarations. Resolve callers, imports and access to other members separately.

### Moving tests and managing source files

Use `move-tests OldTests.cs Saves 'Loads(int)' NewTests.cs --preview` to select one or more C# test methods. The same placement options as `move-method` apply. The planner resolves all selectors against the original file, preserves source order and moves attached attributes and comments. Newlines inside multiline string tokens retain their original spelling. The destination must accept each new name. Test attributes are recognized by syntax. Review imports, setup, data providers and fixture dependencies before running the tests.

Use `move-file OldTests.cs Billing/OldTests.cs --preview` to relocate a whole C# or VB file. The destination must be new and keep the same extension. Apply creates missing directories and verifies the destination bytes before removing the original. Project entries and namespaces stay unchanged.

Use `delete-files Obsolete.cs Legacy.vb --preview` to review explicit paths, then replace `--preview` with `--apply` for permanent removal. Both file commands use the source locks and recheck the planned bytes. Removal checks the file again under a temporary sibling name before discarding it. An I/O failure can leave a partial deletion or both copies of a moved file. Check the reported paths before retrying.

## Interactive batches

An edit step accepts an optional `in: MethodName` or a quoted selector such as `in: 'Stock.Load(Integer)'`. During interactive editing send `:complete` on its own line after `from:` for the outline or after `in:` for the selected method. This uses the same read-only inspection as the CLI. Completion works on submitted lines and requires a client that can read process output between writes.

Use `.\EditBear.exe batch --interactive` when the next edit depends on feedback. Send the existing YAML format over standard input, one line at a time. Paths are relative to the working directory. No YAML file, server or extra installation is required.

~~~yaml
steps:
  - extract-types:
      from: Orders/OrderModels.cs
      names: [OrderLine, OrderSummary]
~~~

After `from`, the CLI previews an all-types split and lists the new filenames without extensions. If that preview fails, an explicit subset can still work. Only named types can be applied. Each complete step gets an individual preview. Send `:apply` on its own line to check the entire batch against current files, including conflicts between steps, and write in order. After `Applied` or `:reset`, start again with `steps:`. Closing input discards pending work. Invalid YAML and failed applies end the session with a nonzero exit code.

Clients have to stream lines to the running process to receive feedback during editing. A client that submits the whole plan in one call should use grouped extraction or a regular batch.

## V1

A UTF-8 YAML batch supports literal edits in C# and VB.NET. In C# it can also extract top-level enums into a sibling `Types` folder, extract top-level classes and records into individual files, and scaffold empty classes.

~~~yaml
steps:
  - extract-enums:
      from: Orders/Order.cs
      names: [OrderStatus, OrderPriority]
  - extract-types:
      from: Orders/OrderModels.cs
      names: [OrderLine, OrderSummary]
  - create-classes:
      directory: Orders/Services
      namespace: Sample.Orders.Services
      names: [OrderService, ReceiptService]
      accessibility: internal
      modifier: sealed
~~~

~~~powershell
dotnet run -- batch .\edits.yaml --preview
dotnet run -- batch .\edits.yaml --apply
~~~

`create-classes` writes one `Name.cs` file per class and creates the output folder if needed. Use an ASCII, dot-separated namespace such as `Sample.Orders`. Accessibility defaults to `public` and can be `internal`. The modifier defaults to `plain` and can be `sealed`, `abstract`, or `static`.

`extract-types` moves named top-level classes and records, including record structs, into sibling `Name.cs` files. It preserves the namespace, imports, declaration comments and attributes, encoding, and declaration text. Global usings and assembly or module attributes stay in the original file. Use ASCII names and a source file with a file-scoped namespace. The command rejects ambiguous names, partial declarations selected for extraction, and files containing preprocessor directives or file-local types.

Moving declarations can change caller file and line information and the order in which the compiler emits module initializers. Review and build the edited project after extraction.

~~~powershell
dotnet run -- extract-types Orders/OrderModels.cs OrderLine OrderSummary --preview
dotnet run -- extract-types Orders/OrderModels.cs OrderLine OrderSummary --apply
~~~

Relative paths are resolved from the batch file. On Windows, batches that create classes accept drive-letter and UNC paths. Extended spellings must use names that are also valid in ordinary Windows paths. Preview validates the batch and lists affected paths without writing. Apply checks all steps for conflicts before writing, including any existing class destination or overlapping edit. It writes in step order. An I/O failure during apply can leave files that were already written.

The standalone commands still support class previews and single-file enum extraction.

## Architecture

Folders describe the work. Class names identify each role. For example, [Refactor/AddDependency](Refactor/AddDependency/) keeps the command parser, request and use case together. [RefactorOrchestrator](Refactor/RefactorOrchestrator.cs) coordinates symbol resolution, planning, compiler checks and verified writes for both standalone and multi-step refactorings.

- **Use cases** perform one operation. A command or session can call one directly. For example, `map` calls `InspectProjectsUseCase`.
- **Orchestrators** coordinate operations when their results or order matter. `PropagateOrchestrator` passes the planned properties to the mapping planner. A mapping failure prevents every write. `MoveMethodOrchestrator` orders the writes so a failed insertion cannot remove the original method.
- **Sessions** keep state across interactions. [InteractiveBatchSession](Batch/InteractiveBatchSession.cs) accepts steps until `:apply`, `:reset` or end of input. It calls inspection directly for `:complete` and uses the batch workflow for previews and writes. Each apply rechecks the full batch against current files.

[EditSource](EditSource/) owns the [property rules](EditSource/PropertyTypes.cs) shared by VB editing, interface generation and propagation. [FileEdits](FileEdits/) handles path checks and writes. [Reporting](Reporting/) formats verified results and prints changed paths. [Help](Help/) owns the CLI overview, examples and command reference lookup.

[ResolveSymbol/Compilation](ResolveSymbol/Compilation/) loads source and creates compilation snapshots. [Refactor/ProjectChanges](Refactor/ProjectChanges/) tracks edits and checks the updated project. Keep types shared across refactoring operations, such as [SignaturePlan](Refactor/SignaturePlan.cs), at the feature root. See [AGENTS.md](AGENTS.md) for code conventions.

### Wiring a command

[Program.cs](Program.cs) builds only the selected command. For `map` it passes an `InspectProjectsUseCase` directly to the command. For a larger workflow, [PropagateCommand.Create](Propagate/PropagateCommand.cs) passes the same source planner to the property and mapping planners. The orchestrator can then focus on ordering the work and stopping on failure.

Use concrete constructors and keep setup in the feature. Share stateless operations within a command. Each interactive session owns its input state. The source writer acquires locks and rechecks the files on each apply. Keep the CLI free of a dependency injection container and process-wide service state.

### Reading a workflow from the top down

Keep each method at one level of detail. A session shows when work happens, an orchestrator shows which operations depend on each other, and `Execute` shows the steps of one operation. Keep guards and simple expressions visible. Give a substantial step a private method when its name makes the caller easier to read.

When several private methods implement one distinct set of rules, give them a class beside their caller. For example, [PlanSourceChangesUseCase](EditSource/PlanSourceChanges/PlanSourceChangesUseCase.cs) applies changes in order and reports which change failed. [LiteralEdits](EditSource/PlanSourceChanges/LiteralEdits.cs) checks anchors, counts matches and preserves indentation. Changing how an anchor matches should only require reading `LiteralEdits`. Keep methods together when a split would make readers follow the same decision across files.

Name the value you are passing. In `ImplementInterfaceOrchestrator`, assigning `PlanFiles(plan)` to `files` before passing it to the writer makes the plans visible and preserves lazy enumeration. Apply the same rule to framework calls such as `File.ReadAllBytes`. Simple formatting such as `string.Join(", ", names)` can stay inline.

For example, [CreateClassesUseCase](CreateClasses/CreateClassesUseCase.cs) calls `ValidateDefinitions`, returns early on failure, then uses `GenerateClass` for each definition. Its caller receives one [CreateClassesResult](CreateClasses/CreateClassesResult.cs) with `Succeeded`, `Error` and `Classes`.

Return a single value directly. Group related outputs in a named result and keep tuples out of the code. Prefer ordinary parameters over by-reference parameters in our own methods. Calls to framework APIs such as `TryGetValue` can use `out` directly without a wrapper.

Use a nullable return when the caller only needs to know whether a value exists. For example, `ReadClass` returns `ClassDeclarationSyntax?`. The mapping planner checks for absence and supplies a diagnostic through `ProjectionError`. Keep missing and empty values distinct when they have different meanings. Both EditBear projects treat nullable warnings as errors.

Before adding `Succeeded`, ask whether a required item can still carry an error when the flag is true. In that case, name the specific check the result covers. For example, [PropertyMappingPlan](Propagate/PlanPropertyMappings/PropertyMappingPlan.cs) exposes `ProjectionError` for incompatible model and DTO classes. Individual edits can still fail. [ApplyFileEditsUseCase](FileEdits/ApplyFileEdits/ApplyFileEditsUseCase.cs) checks each edit and its path in request order, so an earlier duplicate path takes precedence over a later missing file.

### Keeping EditBear small

Before adding a command, flag or layer, name the recurring task it improves and the step it removes. If one agent guessed the wrong syntax, first try a clearer example or error message. A reproducible wrong edit warrants a fix even if it happened only once.

- **Use one planner for the same edit.** Standalone commands, batches and project checks should agree on the order and meaning of text changes. A pair of literal replacements can leave invalid C# between steps. Check the combined result before writing and check earlier only when the next operation needs valid syntax or symbol information. Test the same edit from the project root and the file's folder.
- **Keep coordination thin.** Before introducing an orchestrator, name the dependency it manages. Counting use cases alone cannot tell you whether they need coordination. Call a single use case directly.
- **Report verified results once.** Take paths, counts and actions from the operation result. Use one timer and one summary path. Avoid replaying the command or rereading source to describe the work.
- **Keep file replacement simple.** Preserve the [stale-file check, same-directory rename and byte verification](#default-write-verification). Avoid custom source backups, recovery logs and rollback of completed writes.
- **Leave project policy to the caller.** Setup leaves project instructions untouched. Generate property initializers only on request.
- **Keep the CLI self-contained.** The source download must build offline with the installed SDK. Reuse analysis within a command before considering a persistent index or background service.

For a speed or token claim, compare the same task through a successful build, including discovery, skill loading, help, retries and output. Report command-only measurements separately. A shorter command can cost more overall if it requires another lookup.

## Developer verification

In a Git checkout, run the NUnit suite and test a clean source archive separately.

~~~powershell
dotnet test EditBear.Tests/EditBear.Tests.csproj -c Release
git archive HEAD --format=zip --output=bin/source.zip
~~~

The archive contains only the CLI sources, project file and skill. Extract it into an empty directory, point `NUGET_PACKAGES` at an empty folder, then run `dotnet build` and `dotnet ./bin/Debug/net10.0/EditBear.dll map`. The result should list only EditBear.csproj.

The [historical benchmark notes](https://github.com/lrivera27/EditBear/blob/7e3de8de2e04ea88e945b22973042768219786ce/design.md#developer-verification) document the original scripts, reproduction commands and results. Use synthetic inputs for online trials.

## Direction

Measure total agent tokens and elapsed time against equivalent direct edits. Grow the command set around recurring work. Keep the CLI as the first interface and add a thin MCP adapter if a client needs it.

### Coordinating development sessions

1. Pick one recurring task. Write down the expected result, what must stay unchanged and what is out of scope. Keep the previous executable for comparison.
2. Give implementation and test sessions separate files and the same public contract. Have an independent reviewer try to produce a wrong edit that still succeeds. Use disposable synthetic projects.
3. The coordinator reviews the combined diff, reproduces failures and runs NUnit, the portable self-rebuild and focused behavior checks. Check for added dependencies, offline compatibility and package growth.
4. Compare with direct editing and the previous command on the same input. Report failures, elapsed time and token usage separately. Keep the change small, document supported cases and push a verified checkpoint before expanding scope.

### Local comparison of C# refactorings

The [local harness](eng/compare_refactors.py) uses three synthetic .NET 10 tasks. Each task runs six times per approach, once in each possible execution order. The same files, equivalent changes and an independent source check, build and runtime assertion are used for all approaches. The source check allows differences in line endings, the UTF-8 preamble, trailing whitespace and blank separator lines. The three tasks change 29 files per round.

- **No skill** uses direct PowerShell edits with known filenames and text.
- **Current** uses the native CLI from `1980739`. Its scripts use targeted replacement groups, member generation and a direct write for the method interface. They include the working fallbacks without time spent on failed attempts.
- **Fix** uses semantic refactoring, constructor forwarding and statement extraction from `bb7a09f`. All three approaches have their commands prepared in advance.

Times below are medians of the six per-round totals, each summing all three tasks. The edit timer starts inside PowerShell and includes EditBear startup. The build runs separately with a prepared restore. The totals exclude fixture creation, PowerShell startup, independent source comparison and runtime checks. Token counts use the local `o200k_base` vocabulary with LF line endings. The skill column counts loading the text once. No agent sessions, model reasoning, account usage or pricing enter these figures.

| Approach | Passing trials | Edits (ms) | Edits + builds (ms) | Command tokens | Output tokens | Skill tokens | Combined text tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| No skill | 18/18 | 42.88 | 1,669.63 | 467 | 0 | 0 | 467 |
| Current | 18/18 | 295.65 | 1,923.72 | 297 | 209 | 583 | 1,089 |
| Fix | 18/18 | 459.91 | 2,081.53 | 112 | 256 | 487 | 855 |

The fixed version reduced command text by 62.3% and combined text by 21.5% versus current. Its median time including builds increased 8.2%. Direct scripts were fastest. They had no output and relied on the harness for verification. These local measurements exclude the work of discovering files and preparing scripts.

| Task | Files | Direct edit (ms) | Current edit (ms) | Fix edit (ms) | Direct command tokens | Current command tokens | Fix command tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Change literal calls, add a parameter and rename an overload | 14 | 14.09 | 102.34 | 182.43 | 137 | 79 | 59 |
| Forward a constructor dependency across factories | 13 | 13.47 | 98.70 | 146.90 | 150 | 63 | 17 |
| Extract a loop and its enclosing class's interface | 2 | 15.17 | 94.00 | 130.39 | 180 | 155 | 36 |

The task rows are per-task medians. Adding them need not give the median of the three-task totals.

The separate negative check replaces an integer with the undefined name `missingTax`. Direct editing and the current CLI both wrote the invalid source, then the build failed with CS0103. The fix reported CS0103 before writing and the unchanged project built.

Run the harness with Python 3, PowerShell 7, the .NET 10 SDK and the two native executables. The JSON contains the scripts, output, timings and verification results. Direct the JSON to a local build directory.

~~~powershell
python eng/compare_refactors.py C:\Old\EditBear.exe .\bin\native\EditBear.exe --rounds 6 --json bin/comparison.json
~~~

### Single-pass refactor comparison

The same three projects and direct scripts ran again with the previous semantic CLI (`bb7a09f`) as **Current**. **Fix** selected the method once with `--replace-argument` and `--rename-method`. The other two commands were identical across CLI versions. The six execution orders, preparation and independent checks are the same as in the [original comparison](#local-comparison-of-c-refactorings). Each row reports medians of six rounds. Each round changes 29 files across the three projects.

| Approach | Passed | Edit ms | Edit + build ms | Commands | CLI output | Skill once | Total text tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| No skill | 18/18 | 41.97 | 1,658.82 | 467 | 0 | 0 | 467 |
| Current | 18/18 | 451.29 | 2,071.59 | 112 | 256 | 487 | 855 |
| Fix | 18/18 | 350.41 | 1,972.99 | 92 | 145 | 180 | 417 |

The fix cut edit time by 22.4% and combined text by 51.2% versus Current. Direct editing finished 314 ms sooner through build. It printed nothing and relied on the harness to detect mistakes. In the separate invalid-edit probe, both CLI versions rejected `missingTax` before writing. Direct editing wrote the error and the build failed.

The token advantage depends on sharing the skill across tasks. With the skill loaded already, commands and reports totaled 237 tokens. Loading it afresh for each individual task would cost 277, 247 and 253 tokens respectively, compared with 137, 150 and 180 for the prepared direct scripts. One extra `--help change-signature refactor add-dependency` lookup added 86 tokens to the three-task comparison, bringing the fix to 503. These counts cover local text only. They exclude model reasoning, file discovery and the time to compose commands.

| Additional check | Direct | Current | Fix |
| --- | ---: | ---: | ---: |
| Descriptive filenames, all three tasks, text tokens | 467 | 856 | 444 |
| Same 29 edits in one project, text tokens | 467 | 819 | 371 |
| Same 29 edits in one project, edit ms | 35.24 | 203.08 | 152.97 |
| Same 29 edits in one project, edit + build ms | 582.50 | 741.09 | 693.65 |
| One method with 360 caller files, edit ms | 539.41 | 1,443.66 | 810.58 |
| One method with 360 caller files, text tokens | 137 | 2,416 | 277 |

The descriptive-filename check ran once with suffixes such as `North` and `East` instead of numbers. The other checks used six orders. The one-project variant gave each approach one invocation and one build. EditBear used `refactor` with `--then`. The larger method edit changed 362 files including the class and interface. Its short report depends on the complete numbered filename series. All 45 additional trials passed the file, build and runtime checks.

Use `--combined` for this version of the comparison. Supply the old executable and skill from the same build. The [optional token counter](eng/refactor_tokens.py) requires an existing local `o200k_base.tiktoken` vocabulary and checks its hash. It supports the character set used by these fixtures. Neither script calls a model or downloads a vocabulary.

~~~powershell
python eng/compare_refactors.py C:\Old\EditBear.exe .\bin\native\EditBear.exe --combined --rounds 6 --json bin/comparison.json
python eng/refactor_tokens.py bin/comparison.json C:\Local\o200k_base.tiktoken C:\Old\SKILL.md .agents/skills/editbear/SKILL.md --json bin/metrics.json
~~~

For the additional checks, use `--named --rounds 1`, `--task project` or `--task signature --callers 360` with the comparison script and a separate output path for each run.

### Parallel project reads and edits

EditBear reads independent source files and managed framework references in parallel. It prepares changed syntax trees together, then updates the compilation in edit order. A later file finishing first cannot hide an earlier syntax or read error. Bare name searches read one batch at a time so they can report early matches without retaining all the project text. The managed CLI also turns off [dynamic profile-guided optimization](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation#profile-guided-optimization) because these commands are short-lived.

The `--matched` comparison runs the same commands on the previous build (`c7281e6`) and the new build. Each row below uses all six execution orders of direct PowerShell, previous EditBear and new EditBear on Windows x64 with SDK 10.0.102. The DLL came from a source export built with an empty package cache. Native is a separate developer build. Times are medians in milliseconds. Each pair shows **edit / edit plus build**.

| Workload | CLI | Direct | Previous | New |
| --- | --- | ---: | ---: | ---: |
| Original three projects, 29 files total | DLL | 41 / 1,641 | 1,114 / 2,732 | 1,032 / 2,642 |
| Original three projects, 29 files total | Native | 41 / 1,650 | 347 / 1,966 | 348 / 1,951 |
| Three refactors in one project, 29 files | DLL | 32 / 565 | 466 / 998 | 429 / 966 |
| Three refactors in one project, 29 files | Native | 36 / 584 | 150 / 697 | 147 / 696 |
| Signature change, 360 callers, 362 files | DLL | 454 / 1,094 | 802 / 1,451 | 716 / 1,364 |
| Signature change, 360 callers, 362 files | Native | 509 / 1,157 | 785 / 1,432 | 477 / 1,122 |

All 180 trials passed the file, build and runtime checks. The first two rows sum three tasks per round, each with its own build. The other rows use one build per round. The direct control ran separately for each CLI and varied between runs. On the larger native case the median paired saving through build was 27 ms against direct and 318 ms against the previous CLI. The smaller native cases showed no consistent change through build. Direct scripts remained faster on all DLL tasks. In a separate invalid-edit probe, both EditBear builds rejected `missingTax` before writing. The direct script wrote it and the build failed.

To isolate batching, a separate replay used the new build for both approaches and built the same 29-file project once. It ran the signature, dependency and extraction commands separately or joined them with `refactor ... --then ...`. Grouping won all six rounds on both builds. Median time through build fell from 1,629 to 990 ms for the DLL and from 891 to 681 ms for native. All 36 trials including direct controls passed. The skill still takes 180 tokens with the local `o200k_base` counter.

These prepared scripts include process startup and exclude discovery, model time and restore. In a separate six-round DLL replay, hashing the filenames removed the predictable `View*.cs` pattern. The CLI script read the skill, requested `--help change-signature`, ran `definitions Load` and applied the change. The direct script scanned the C# files using known source patterns. At 360 callers the medians through build were 1,111 ms direct, 1,631 ms previous and 1,492 ms new. Neither replay measured an agent writing commands or recovering from mistakes.

Keep each DLL beside its own runtime configuration and compiler assemblies. To reproduce the table, supply the two Release builds or substitute two native executables.

~~~powershell
python eng/compare_refactors.py C:\Old\EditBear.dll .\bin\Release\net10.0\EditBear.dll --matched --rounds 6 --json bin/separate.json
python eng/compare_refactors.py C:\Old\EditBear.dll .\bin\Release\net10.0\EditBear.dll --matched --task project --rounds 6 --json bin/project.json
python eng/compare_refactors.py C:\Old\EditBear.dll .\bin\Release\net10.0\EditBear.dll --matched --task signature --callers 360 --rounds 6 --json bin/callers.json
~~~

### Small edits with Astra

Agents using the revised skill spent **14.1% less time reaching a passing build** than agents editing directly. They finished first in eight of 12 comparisons. The fully specified C# edit saved the most time. It took one shell call every time. Direct editing won all three VB comparisons.

Each task ran three times with fresh GPT-6.3 Astra sessions in Codex CLI 0.177.1. The three workflows ran concurrently in separate synthetic .NET 10 projects. Direct editing allowed patches and scripts. Both EditBear groups used the same Release DLL from the local source ZIP. Their prompts included either the previous skill with the bare `Read` example or the revised skill with `Read(int)`. Both templates measured 180 tokens with `o200k_base`. The task descriptions supplied no EditBear syntax.

| Task | Files changed | Direct | Previous skill | Revised skill | Wins vs direct |
| --- | ---: | ---: | ---: | ---: | ---: |
| Change one C# limit, preserving another overload, a comment and a string | 1 | 13.149 | 17.014 | 6.964 | 3/3 |
| Find and change the VB cap for code 500 in an overload | 1 | 12.512 | 17.609 | 13.486 | 0/3 |
| Rename a C# method, add a parameter and update callers via the class and interface | 4 | 12.598 | 19.662 | 11.397 | 3/3 |
| Change one method in files matching `Defaults/Region*.cs` | 3 | 14.340 | 19.017 | 12.812 | 2/3 |

Times above are median seconds from session launch through the successful build command, including lookups, help and retries. Restore ran before timing. Totals below sum the 12 sessions per workflow. Turn time includes the final reply. Total tokens include cached input.

| Workflow | Through build (s) | Full turn (s) | Shell calls | Failed calls | Uncached input | Output | Total tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Direct | 158.632 | 205.706 | 25 | 0 | 64,629 | 4,018 | 524,967 |
| Previous skill | 228.353 | 279.730 | 43 | 8 | 72,200 | 5,560 | 788,800 |
| Revised skill | 136.296 | 188.266 | 22 | 0 | 57,054 | 3,647 | 479,517 |

Direct agents also used two patch calls. In all 12 runs with the revised skill, agents applied the edit and ran the build on success in one shell call. Only the three wildcard runs previewed, each alongside a file lookup. The previous skill's eight failed calls involved an ambiguous overload, an omitted mode or both. All 36 projects matched the expected source and file list after normalizing line endings and the UTF-8 preamble. The agent-built programs and independent Release rebuilds passed the runtime checks.

The revised skill reduced total tokens by 8.7% across all tasks. Only the explicit C# task saved tokens against direct editing. Excluding it, time through build fell 5.3%, full turn time was nearly tied and total tokens rose 2.1%. Two pilot rounds informed the wording and are excluded. Nine additional VB sessions tested a reminder to avoid rereading. It saved time through build but needed one retry and used more total tokens, so the skill stayed unchanged.

### Model overhead

Against `213c54d`, the skill fell from 408 to 319 o200k_base tokens. Full edit help fell from 521 to 443, with 90 for `edit --help replace`. On the saved Spectre.Console and CompactGUI replays, inspecting `ShowAsync` around `if (!AllowEmpty)` and `GetUpdatedJSONAsync()` around `Dim stagedPath` returned 64 and 97 tokens including range headers. Full methods returned 550 and 379. Counts use LF and exclude model reasoning, shell wrappers and billing. The excerpts answer narrower questions.

Compared with `8aa1d61`, a local .NET 10 Release replay inspected three synthetic C# and VB files, read two method bodies and applied one grouped edit. Combining five lookups into one reduced CLI launches from six to two. Across 11 alternating pairs after warmup, median CLI time fell from 374 ms to 158 ms. Both versions verified the same three writes and produced identical source text.

Using local o200k_base counts with LF line endings, the skill fell from 802 to 414 tokens. With `dotnet $cli` as the invocation, command text fell from 107 to 87 and CLI output grew from 117 to 134 with path labels. The combined total fell from 1,026 to 635 when loading the skill once, or 224 to 221 with the skill already loaded. For 50 single-line properties, outline output fell from 456 to 356 tokens in C# and 507 to 407 in VB. These measurements exclude agent reasoning, tool envelopes, build time and billing.

A separate replay against `24e9e8d` searched for a method, inspected three outlines and three methods, then added four shared properties and changed two method bodies. Grouped results preserved all 11 search hits, and the edited files were byte-identical. Using the same counting method, command text fell from 165 to 136 tokens and output from 429 to 365. The skill stayed at 414 tokens. Median time was 227 ms versus 223 ms with six wins in 11 alternating pairs, too close to establish a speedup.

### Declaration lookups and grouped inspection

The baseline (A) was `eb69e16`. The updated CLI (B) added `definitions`. Both searched the same baseline source export using the 104 C# filenames other than Program as query names, without extensions. For declaration lookups, B's `definitions Name` returned all 108 declaration locations from A's `find Name` in the original order, omitting 702 uses and calls. Combined command and output text fell from 10,496 to 3,086 tokens (70.6%). The median per lookup fell from 60.5 to 28 tokens. Lookup times were similar. Use `find` when the other hits matter.

Counts use `o200k_base` on LF-normalized text with `dotnet $cli` as the invocation. The skill grew from 513 to 520 tokens and is counted separately. These local replays exclude model reasoning, shell wrappers and billing.

The timing comparison used .NET 10 Release and Windows x64 Native AOT builds. A second run rebuilt both versions in a fresh directory. Each run included two warm-up pairs and 30 measured pairs per workload with alternating launch order. Times are medians across both runs, from process launch through exit including output capture. For the workloads below, both versions returned identical output and left the expected file bytes on disk.

| Workload | .NET A → B (ms) | B faster | Native A → B (ms) | B faster |
| --- | ---: | ---: | ---: | ---: |
| One C# method | 63.10 → 63.18 | 28/60 | 44.92 → 43.04 | 32/60 |
| C# outline and one method | 66.08 → 64.54 | 42/60 | 42.65 → 43.59 | 23/60 |
| Six C# methods | 69.31 → 62.93 | 60/60 | 45.62 → 42.17 | 52/60 |
| One VB method | 59.91 → 60.06 | 26/60 | 56.13 → 56.87 | 29/60 |
| VB outline and one method | 63.35 → 60.05 | 51/60 | 58.43 → 56.85 | 38/60 |
| Six VB methods | 72.39 → 60.20 | 60/60 | 66.71 → 55.97 | 56/60 |
| EditBear outline and four methods | 84.40 → 79.43 | 52/60 | 54.05 → 51.06 | 50/60 |
| One scoped VB replacement | 75.26 → 75.80 | 31/60 | 40.28 → 39.96 | 34/60 |
| 100 scoped VB replacements | 77.07 → 76.05 | 37/60 | 40.74 → 40.89 | 34/60 |
| 500 scoped VB replacements | 84.81 → 78.84 | 55/60 | 62.92 → 58.56 | 48/60 |
| 1,500 scoped VB replacements | 138.12 → 84.98 | 60/60 | 104.08 → 73.23 | 60/60 |

The synthetic inspections selected one or six methods from a single 160-method file. The repository replay used `--outline Inspect CodeFilter EditBody FindMethod` on a copy of the baseline's `EditSource/VisualBasicSource.cs`. The VB stress tests replaced `25` with `80` using `--in Total --replace=N` and left a second `25` in each line's comment untouched. Parsing once per group and scanning comments and strings in order helped most on the larger workloads. Single-method and single-replacement cases showed no consistent change.

A separate C# and VB program checked two fixes. B found both declarations and calls of `Load` spelled with an embedded U+200C. Its grouped edit changed the intended C# overload and four VB values after Unicode line breaks or a bracketed `[Rem]` identifier. Both projects rebuilt and ran with the expected values. Checking for hidden characters has a cost. Across 72 pairs searching 200 C# files with multilingual comments on every method, the .NET median for absent names with common prefixes rose from 62.22 to 63.30 ms for `PriceWithoutTax` and from 61.97 to 64.10 ms for `valueWithoutTax`.

### Agent trials for focused inspection

Three synthetic cap changes used fresh GPT-6.1 Terra sessions. Each round ran direct editing, `213c54d` and `4689c08` concurrently, once each. Agents inspected the named overload, changed the branch for code 500 and ran a .NET 10 build. Direct editing allowed scripts. Each EditBear session received its build's skill in the prompt and used the DLL for inspection and writing. No prompt required `--around`. Every result matched the expected source after normalizing line endings and the UTF-8 preamble, including the untouched comment, overload and archive method. Independent rebuilds passed.

Build seconds run from session launch to the successful build command returning. Turn seconds include the final answer. Calls count shell commands, including failed attempts. Token counts come from the completed turn and include cached input.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| C# | Direct | 13.098 | 16.213 | 3 | 7,342 | 57,088 | 439 | 64,869 |
| C# | `213c54d` | 15.911 | 18.892 | 4 | 6,613 | 72,960 | 525 | 80,098 |
| C# | `4689c08` | 14.776 | 17.859 | 4 | 5,033 | 68,352 | 414 | 73,799 |
| VB | Direct | 15.443 | 18.793 | 3 | 6,616 | 55,936 | 509 | 63,061 |
| VB | `213c54d` | 17.412 | 20.775 | 4 | 6,496 | 72,960 | 535 | 79,991 |
| VB | `4689c08` | 15.442 | 19.097 | 4 | 6,335 | 72,064 | 426 | 78,825 |
| 3 C# + 3 VB | Direct | 21.795 | 24.483 | 5 | 10,657 | 76,032 | 691 | 87,380 |
| 3 C# + 3 VB | `213c54d` | 23.430 | 26.764 | 6 | 14,413 | 126,080 | 755 | 141,248 |
| 3 C# + 3 VB | `4689c08` | 29.603 | 32.748 | 19 | 6,803 | 117,120 | 860 | 124,783 |

Across the three tasks, `4689c08` took 59.821 seconds through build versus 50.336 direct. It used 28.8% more total tokens and 26.2% fewer uncached input tokens. Applying [standard Terra API rates](https://developers.openai.com/api/docs/models/gpt-6.1-terra) of $1 per million uncached input, $0.05 cached and $5 output gives estimates of $0.03955 for `4689c08`, $0.05020 for `213c54d` and $0.04226 direct. No cache writes were reported. Subscription charges were unavailable. All three direct runs incurred a failed Git diff in the sandbox, so the small estimated cost advantage may depend on the environment.

Both EditBear versions omitted the required mode initially on both single-file tasks. On the mixed task the `4689c08` agent copied the example search term and tried C# parameter names in VB. A separate tenth session repeated only that mixed task with the same DLL and revised instructions for grouped inspection, literal search terms, declared types and required edit modes. It passed in 15.915 seconds through build and 18.234 seconds through the turn, using three calls, 5,310 uncached input, 54,784 cached input and 545 output tokens. This single follow-up ran alone and is excluded from all paired totals.

### Replaying the agent mistakes

Using the same synthetic projects, I replayed commands against the pilot build and the grouped `inspect --in` syntax. The six-file inspection dropped from 107 to 73 command tokens. Both returned the same 648 tokens of excerpts and took a median 85 ms each over 12 alternating pairs. For one file, `--in` costs two extra tokens and remains optional. The skill dropped from 366 to 354 tokens.

Omitting the mode on a complete `edit` now previews and exits 1. All three previews left the files byte-identical. On the two single-file tasks, the old usage error, repeated command with `--preview` and preview output totaled 140 and 142 tokens. The combined responses took 26 and 27. This assumes the model skips the redundant preview. Counts use `o200k_base` on command and response text, excluding shell wrappers and the unchanged initial edit and final apply. All three applied results matched the original successful edits and built. These were local replays without new model sessions or billing measurements.

### Fresh paired Terra trials after grouped inspection

Ten fresh GPT-6.1 Terra sessions ran in five pairs against `c915300` using Codex CLI 0.177.1. The first three pairs repeated the synthetic C#, VB and six-file tasks above. The last two repeated the identical six-file task to check variability. Each pair ran concurrently in separate workspaces. The direct agents chose PowerShell scripts. The EditBear agents received the current skill and a prebuilt DLL, with no extra instructions about which flags to use. Both sides were told to skip Git commands because the sandbox prevented the earlier Git checks. Compare within these pairs, since that change also affects the baseline.

Build time includes session startup through the agent's successful build. Turn time includes the answer. Calls count shell commands. [Terra API prices](https://developers.openai.com/api/docs/models/gpt-6.1-terra) give estimates using completed-turn usage, including the skill where supplied, at $1 per million uncached input tokens, $0.05 cached and $5 output. There were no cache writes. Actual subscription charges were unavailable.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total | Est. USD |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| C# | Direct | 12.373 | 15.361 | 2 | 5,621 | 39,936 | 419 | 45,976 | $0.009713 |
| C# | EditBear | 12.372 | 15.529 | 3 | 4,838 | 53,760 | 331 | 58,929 | $0.009181 |
| VB | Direct | 14.354 | 17.401 | 3 | 5,170 | 54,400 | 495 | 60,065 | $0.010365 |
| VB | EditBear | 12.347 | 15.042 | 3 | 4,946 | 53,760 | 350 | 59,056 | $0.009384 |
| Mixed 1 | Direct | 16.720 | 19.078 | 3 | 7,220 | 58,752 | 545 | 66,517 | $0.012883 |
| Mixed 1 | EditBear | 15.083 | 17.249 | 3 | 5,483 | 55,424 | 516 | 61,423 | $0.010834 |
| Mixed 2 | Direct | 15.753 | 18.232 | 3 | 7,448 | 59,008 | 550 | 67,006 | $0.013148 |
| Mixed 2 | EditBear | 14.810 | 16.881 | 3 | 5,466 | 55,424 | 489 | 61,379 | $0.010682 |
| Mixed 3 | Direct | 18.132 | 20.835 | 4 | 9,069 | 76,032 | 587 | 85,688 | $0.015806 |
| Mixed 3 | EditBear | 14.532 | 17.542 | 3 | 5,542 | 55,296 | 463 | 61,301 | $0.010622 |

All ten independent rebuilds passed after both sessions in each pair finished. All 58 source and project files matched the expected bytes, including line endings, with no extra source files. Every EditBear agent used focused inspection, a separate preview, then apply and build. None retried a command.

- For one run per task, EditBear took 39.802 s versus 43.447 s through build and cost an estimated $0.02940 versus $0.03296. Total tokens rose 4.0% while uncached input and generated output fell.
- The six-file edit was faster and cheaper in all three repeats. Combined time through build fell 12.2% and estimated cost fell 23.2%. Single-file C# was effectively tied on build time.
- Across all five pairs, EditBear took 69.144 s versus 77.332 s through build and cost an estimated $0.05070 versus $0.06191. This weights the mixed task three times. The last direct agent retried a search after using brace expansion in PowerShell. Excluding that pair, time fell 7.75% and estimated cost fell 13.1%, while total tokens rose 0.5%.

### Two-call Terra rerun

The same five pairs ran again with ten fresh sessions. Only `SKILL.md` changed in the source archive. The updated skill tells agents to skip preview for clear, explicit paths and to combine apply and build. Wildcards still warrant preview. The task prompts, direct workflow, fixture order and [Terra API cost calculation](https://developers.openai.com/api/docs/models/gpt-6.1-terra) stayed the same. Neither workflow had a failed shell command.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total | Est. USD |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| C# | Direct | 12.036 | 14.932 | 2 | 5,514 | 40,064 | 422 | 46,000 | $0.009627 |
| C# | EditBear | 9.688 | 12.525 | 2 | 4,692 | 39,296 | 316 | 44,304 | $0.008237 |
| VB | Direct | 11.414 | 13.859 | 2 | 8,256 | 35,456 | 382 | 44,094 | $0.011939 |
| VB | EditBear | 9.267 | 12.056 | 2 | 4,674 | 39,296 | 261 | 44,231 | $0.007944 |
| Mixed 1 | Direct | 14.628 | 16.613 | 3 | 7,251 | 58,624 | 446 | 66,321 | $0.012412 |
| Mixed 1 | EditBear | 17.842 | 21.424 | 2 | 5,238 | 40,064 | 328 | 45,630 | $0.008881 |
| Mixed 2 | Direct | 14.919 | 17.220 | 3 | 8,852 | 61,696 | 469 | 71,017 | $0.014282 |
| Mixed 2 | EditBear | 11.419 | 13.774 | 2 | 5,251 | 40,064 | 341 | 45,656 | $0.008959 |
| Mixed 3 | Direct | 19.295 | 21.716 | 3 | 7,275 | 59,008 | 660 | 66,943 | $0.013525 |
| Mixed 3 | EditBear | 10.888 | 14.357 | 2 | 5,244 | 40,064 | 331 | 45,639 | $0.008902 |

All five EditBear sessions used exactly two shell calls. Each inspected once, then ran `edit --apply` and a build gated on success. The previous five all previewed separately. All 58 source and project files matched the expected bytes and all ten independent rebuilds passed.

Across five pairs, EditBear took 59.104 s through build versus 72.292 s direct, used 225,460 tokens versus 294,375 and cost an estimated $0.04292 versus $0.06179. It cost less in every pair and finished the build first in four. The first mixed run took 3.214 s longer than direct. Counting each task once using the first three pairs, build time fell 3.4%, full turn time rose 1.3% and estimated cost fell 26.2%. These synthetic tasks give stronger evidence for fewer calls and lower cost than for a consistent time saving.

### Terra trials across project refactors

Five fresh pairs used `5f0d5e0` in separate synthetic .NET 10 workspaces. Each pair ran concurrently, once per task. The EditBear prompt named the relevant commands and included the shipped skill. Agents chose their own syntax and inspection tools. All EditBear writes used the CLI. Direct agents could script or patch. Neither side used Git. This tests execution when the command is known. Discovering the right command independently could cost more.

| Task | Required work | Affected files |
| --- | --- | ---: |
| Implement | `implement` a 12-property read-only C# contract in C# and VB with ordered constructors | 2 |
| Rename and calls | `rename` a catalog method across a class, interface and six callers. Use `change-calls` for four page sizes, preserving the other limits and a legacy label | 8 |
| Signature | `change-signature` on one pricing overload, pass false at four callers and implement conditional freight. Keep the string overload intact | 5 |
| Dependency | `add-dependency` for a clock, forward it from four factories and use it in the dispatch date check | 5 |
| Mappings and interface | `propagate` priority through two models and both mapping directions, then `extract-interface` from the updated model | 5 |

The harness checked changed paths and existing line comments, rebuilt each project and ran hidden behavior checks in separate copies. These exercised constructor assignments and accessors, old and new prices, clock identity and date boundaries, call results and a round trip with a changed priority. All ten passed. The CLI verified all 25 affected files across its five sessions.

Build time runs from launch through the agent's successful build. Turn time includes its answer. Calls count shell invocations. Direct editing also used one patch operation each on the dependency and mapping tasks. Costs estimate completed-turn usage at [standard Terra API rates](https://developers.openai.com/api/docs/models/gpt-6.1-terra), with no cache writes. Independent checks ran outside both timers.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total | Est. USD |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Implement | Direct | 25.050 | 27.581 | 3 | 5,032 | 54,400 | 984 | 60,416 | $0.012672 |
| Implement | EditBear | 9.114 | 12.905 | 2 | 5,159 | 39,936 | 326 | 45,421 | $0.008786 |
| Rename and calls | Direct | 18.645 | 21.366 | 5 | 5,957 | 84,992 | 599 | 91,548 | $0.013202 |
| Rename and calls | EditBear | 16.312 | 19.213 | 4 | 6,726 | 71,296 | 520 | 78,542 | $0.012891 |
| Signature | Direct | 16.655 | 19.381 | 4 | 5,170 | 68,864 | 535 | 74,569 | $0.011288 |
| Signature | EditBear | 24.891 | 29.554 | 4 | 8,250 | 75,136 | 562 | 83,948 | $0.014817 |
| Dependency | Direct | 22.310 | 25.425 | 3 | 5,254 | 68,736 | 609 | 74,599 | $0.011736 |
| Dependency | EditBear | 14.905 | 17.314 | 3 | 6,232 | 56,320 | 507 | 63,059 | $0.011583 |
| Mappings and interface | Direct | 22.838 | 26.070 | 3 | 5,147 | 68,608 | 619 | 74,374 | $0.011672 |
| Mappings and interface | EditBear | 15.572 | 17.991 | 4 | 8,027 | 75,008 | 465 | 83,500 | $0.014102 |

EditBear finished the build first in four pairs and cost less in three. Total build time fell from 105.498 s to 80.794 s. Estimated cost rose from $0.06057 to $0.06218. Generated tokens fell 28.9% but uncached input increased 29.5%. Without the large implementation win, the other four tasks took 10.9% less time and cost 11.5% more.

Both higher-cost runs read the full command reference. The signature agent then looked up the specific help too. The mapping agent retried `extract-interface` with a filename after passing a path to the same directory. The rename agent retried a search that returned no matches. These observations suggest testing focused command help before adding more operations.

### Refactor rerun with focused help

Ten fresh Terra sessions repeated the five pairs above with `ebb6f89`. The same task prompts named the commands without supplying their syntax. Four EditBear agents used `--help COMMAND ...` and one used detailed `implement --help`. None opened the full reference or previewed. The skill grew from 381 to 430 tokens using `o200k_base`. The five compact lookups returned 12 to 32 tokens each. The mapping agent passed `Orders/IShipment.cs` and succeeded on the first try.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total | Est. USD |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Implement | Direct | 24.103 | 27.525 | 3 | 4,575 | 52,864 | 1,056 | 58,495 | $0.012498 |
| Implement | EditBear | 9.001 | 12.678 | 2 | 5,007 | 39,552 | 301 | 44,860 | $0.008490 |
| Rename and calls | Direct | 16.069 | 19.040 | 4 | 19,854 | 54,656 | 533 | 75,043 | $0.025252 |
| Rename and calls | EditBear | 20.419 | 23.961 | 5 | 6,010 | 86,272 | 760 | 93,042 | $0.014124 |
| Signature | Direct | 21.044 | 24.237 | 3 | 5,304 | 68,736 | 586 | 74,626 | $0.011671 |
| Signature | EditBear | 16.440 | 19.156 | 4 | 5,385 | 69,760 | 517 | 75,662 | $0.011458 |
| Dependency | Direct | 17.812 | 20.281 | 4 | 5,023 | 68,480 | 610 | 74,113 | $0.011497 |
| Dependency | EditBear | 19.503 | 22.289 | 5 | 6,694 | 88,192 | 587 | 95,473 | $0.014039 |
| Mappings and interface | Direct | 23.790 | 26.906 | 4 | 8,925 | 79,488 | 642 | 89,055 | $0.016109 |
| Mappings and interface | EditBear | 15.041 | 17.609 | 4 | 10,070 | 65,920 | 445 | 76,435 | $0.015591 |

All ten independent rebuilds, scope checks and hidden behavior checks passed. EditBear verified all 25 affected files. Calls count shell commands. Direct editing also used one patch each on the signature and mapping tasks. The estimates use the [same Terra rates](https://developers.openai.com/api/docs/models/gpt-6.1-terra) and completed-turn counts, with no cache writes.

- Against direct, time through build fell 21.8% and estimated cost fell 17.3%. Generated tokens fell 23.8%, while total tokens rose 3.8%.
- Cache reuse affected the cost comparison. The direct rename trial had 19,854 uncached input tokens versus 6,010 for EditBear. Excluding that pair, the estimated savings fell to 4.2%. Applying the pooled cache-hit rate to each workflow's total input as a sensitivity check gives 2.6% savings.
- Compared with the previous EditBear runs, time through build moved from 80.794 s to 80.404 s and estimated cost rose from $0.06218 to $0.06370. Single runs per task provide limited evidence of a change. The signature workflow improved from 24.891 s to 16.440 s. The rename agent tried to update the interface separately after the class command covered it. The dependency agent passed a directory to `inspect` and appended `--help` after command arguments. Those two workflows took longer than direct.

### Refactor rerun with interface scope and folder inspection

Ten fresh Terra sessions repeated the same five pairs using the CLI from `1df6fbb`. For this run only, the benchmark restored `SKILL.md` from `ebb6f89` before building and checked its hash against the previous run. This kept a separate change to the timing instructions out of the prompts. All ten builds, file checks and hidden behavior checks passed. EditBear verified 25 distinct output files. No agent needed a preview or a failed shell call.

| Task | Workflow | Build s | Turn s | Calls | Uncached input | Cached input | Output | Total | Est. USD |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Implement | Direct | 27.245 | 30.928 | 3 | 5,485 | 69,760 | 1,138 | 76,383 | $0.014663 |
| Implement | EditBear | 8.716 | 12.404 | 2 | 5,007 | 39,552 | 294 | 44,853 | $0.008455 |
| Rename and calls | Direct | 19.478 | 22.579 | 5 | 5,556 | 83,840 | 593 | 89,989 | $0.012713 |
| Rename and calls | EditBear | 16.804 | 20.104 | 4 | 6,331 | 70,656 | 536 | 77,523 | $0.012544 |
| Signature | Direct | 20.632 | 23.436 | 3 | 10,093 | 64,000 | 588 | 74,681 | $0.016233 |
| Signature | EditBear | 19.521 | 22.130 | 4 | 9,878 | 65,664 | 572 | 76,114 | $0.016021 |
| Dependency | Direct | 17.907 | 20.345 | 4 | 5,118 | 68,608 | 612 | 74,338 | $0.011608 |
| Dependency | EditBear | 14.872 | 17.315 | 3 | 5,829 | 55,680 | 493 | 62,002 | $0.011078 |
| Mappings and interface | Direct | 22.515 | 25.405 | 4 | 5,053 | 82,432 | 669 | 88,154 | $0.012520 |
| Mappings and interface | EditBear | 14.640 | 17.114 | 3 | 5,295 | 55,040 | 491 | 60,826 | $0.010502 |

- EditBear reached passing builds in 74.553 s versus 107.777 s for direct edits, a 30.8% saving. Total tokens fell 20.4% and generated tokens fell 33.7%. Uncached input rose 3.3%. Using [Terra token rates](https://developers.openai.com/api/docs/models/gpt-6.1-terra), estimated cost fell 13.5% from $0.06774 to $0.05860. Excluding implementation generation, time fell 18.2% and cost fell 5.5%.
- Compared with the previous EditBear run, summed build times fell 7.3% and estimated cost fell 8.0%. The rename agent targeted the class once per operation, covering both class and interface calls. The dependency agent used explicit paths. Separately, replaying `inspect Shipping` matched the six file outlines and `add-dependency Dispatch IClock --help` matched the topic help.
- Together the two targeted workflows used seven shell calls, down from ten. They took 15.3% less time and cost an estimated 2.9% less than direct edits this round. Both still requested help twice. One pair per task and varying cache reuse limit how much we can infer about future runs.

### Project edits and concurrent writers

The [mixed project trials](https://github.com/lrivera27/EditBear/blob/04c6756182afc42a7d30a6d59e4489ffecfa68f2/work/project-trials.csv) paired ordinary editing with portable project guidance on the same synthetic request. Each run identified a project reference, renamed a C# method, changed matching call arguments, added a constructor dependency and updated its callers, propagated a property in both directions, extracted a property interface and refactored a VB calculation. The source check compared the expected files and their contents ignoring whitespace, then rebuilt the two projects. Dependency reporting was checked separately in the offline package test.

Three of five attempted pairs produced two independently verified results. Totals include all three complete pairs. The first used the initial guidance, the others used command examples. The Sol agent used all seven operations in one complete pair. Both successful Terra runs mixed direct edits with EditBear, reporting three changed paths through the tool. These figures measure the workflow with the skill available.

| Combined across complete pairs | Ordinary | EditBear available |
| --- | ---: | ---: |
| Seconds through build | 112.852 | 80.702 |
| Shell calls | 15 | 12 |
| Output tokens | 3,965 | 2,159 |
| Total tokens | 284,328 | 265,842 |
| Uncached input tokens | 24,107 | 38,147 |

Elapsed time fell 28.5% and output tokens fell 45.5%. Total tokens fell 6.5%, while uncached input rose 58.2%. This small trial does not establish lower cost. In pair 2 the ordinary workflow built but omitted the interface on Stock. The runner stopped before recording its counterpart. In pair 5 the EditBear workflow built but a subsequent git diff outside a repository failed the combined shell command, preventing independent verification. The runner now retains successful counterpart results and stages a disposable Git baseline for future runs.
