# EditBear design

EditBear gives coding agents compact commands for repeatable source edits. The agent decides what to change, EditBear does the mechanical work, and the agent reviews the result.

## Source workflow

Download the [source ZIP from main](https://github.com/lrivera27/EditBear/archive/refs/heads/main.zip) or clone the repository. With the .NET 10 SDK installed, run `dotnet build` in the project root. Use `dotnet ./bin/Debug/net10.0/EditBear.dll` in place of `.\EditBear.exe` in the examples below. Run `install --help` on that CLI for Claude Code setup.

The CLI uses the SDK's Roslyn assemblies. Its default build reads only local sources and requires no NuGet packages. Keep the whole output directory together. The developer solution in `eng/EditBear.slnx` also includes NUnit tests. Tests and optional local Native AOT builds have separate prerequisites.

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

A generator defect can produce matching bytes and still assign the wrong value.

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

## Direction

Measure total agent tokens and elapsed time against equivalent direct edits. Grow the command set around recurring work. Keep the CLI as the first interface and add a thin MCP adapter if a client needs it.

### Coordinating development sessions

1. Pick one recurring task. Write down the expected result, what must stay unchanged and what is out of scope. Keep the previous executable for comparison.
2. Give implementation and test sessions separate files and the same public contract. Have an independent reviewer try to produce a wrong edit that still succeeds. Use disposable synthetic projects.
3. The coordinator reviews the combined diff, reproduces failures and runs NUnit, the portable self-rebuild and focused behavior checks. Check for added dependencies, offline compatibility and package growth.
4. Compare with direct editing and the previous command on the same input. Report failures, elapsed time and token usage separately. Keep the change small, document supported cases and push a verified checkpoint before expanding scope.
