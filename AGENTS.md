# EditBear C# and VB.NET style

Apply these rules to new and modified C# and VB.NET code. Follow the surrounding indentation conventions and preserve existing comments unless the change calls for editing them.

## Editing workflow

- [EDIT-01] EditBear is optional for C# and VB.NET. Follow its skill's routing: use ordinary tools for straightforward edits, custom logic and new tests; use EditBear when one supported operation replaces several manual steps. Both can be used in one task. If using EditBear, the managed CLI with .NET 10 or the approved Windows native executable is supported - Choose the shorter safe workflow instead of forcing a tool.
- [EDIT-02] When using EditBear on clear, explicit targets, start with `--apply` and the project build in one shell call. Gate the build on the edit succeeding, using `&&` in a POSIX shell or `$LASTEXITCODE -eq 0` in PowerShell. Preview wildcards first with `--preview`. Check the reported paths, verified count and build status. Inspect on ambiguity or failure. Run relevant tests - Check behavior without rereading each file.
- [EDIT-03] When EditBear can cut down discovery for unknown C# or VB targets, use `find Name`, `references Name` or `callers Name`. Group names in the same scope with `--next`, as in `callers 'Store.Load(int)' App --next Store.Save`. Group independent lookups, help and wildcard previews in one shell call. Check each result before editing and resolve ambiguous matches, using declared types for overloads - A later success can hide an earlier lookup failure.
- [EDIT-04] Run each agent from its own worktree when available. In a shared checkout assign disjoint files and keep the scope of a project refactor stable - File locks protect writes, while project scans depend on the sources present during discovery.
- [EDIT-05] When testing EditBear on its own code, report unsupported operations and failed attempts before using a fallback - Track missing capabilities and the cost of retries.
- [EDIT-06] Prefix EditBear write commands with `--summary`. If EditBear verified any writes, end the final reply with one 🐻 EditBear line describing the verified changes, count and measured time. Combine successful writes and keep builds and tests separate - Give the reader one accurate recap without another command.
- [EDIT-07] When using EditBear to change existing NUnit tests in this checkout, use `--summary --reference EditBear.Tests/bin/Release/net10.0/nunit.framework.dll edit ...` with the DLL from the local Release test build. Use the corresponding output path for another build configuration - Let EditBear resolve NUnit symbols on the first attempt without adding a CLI dependency.
- [EDIT-08] When dogfooding EditBear in this checkout exposes a reproducible, repeatable missing operation that reduces model reads or writes, prefer the smallest safe implementation with a focused regression test when it fits the authorized task and budget. Otherwise report the gap and use an ordinary edit to finish the task. Do not bypass a legitimate refusal or add a one-off feature - Improve the workflow without turning every fallback into scope creep.

## Vertical slices

- [ARCH-01] Keep code for an operation together in its vertical slice - Keep its behavior and dependencies easy to trace.
- [ARCH-02] Let the CLI or MCP entry point translate inputs and report results - Let each entry point call the same workflow.
- [ARCH-03] The command is the root coordinator. Its `Run` method can call use cases directly and coordinate sibling orchestrators. An orchestrator exposes only `Orchestrate` and calls use cases through `Execute`. Never call a command or another orchestrator from an orchestrator - Keep the workflow visible at a predictable depth.
- [ARCH-04] Give each use case one operation and expose it through `Execute` - Give callers a focused operation with a clear contract.
- [ARCH-05] Call a single use case directly. Introduce an orchestrator when several use cases form one workflow. If it grows, look for distinct workflows the command can coordinate or steps that belong inside one operation - Keep each workflow cohesive.
- [ARCH-06] Route CLI commands from `Program.cs` and keep command-specific input translation and reporting in the owning slice - Keep the entry point focused on dispatch.
- [ARCH-07] Name folders for features and operations. Use class and file names for roles such as `Session`, `Orchestrator` and `UseCase`. Keep the workflow entry points at the feature root and group each owned operation with its supporting types, as in `Refactor/AddDependency/`. Keep single-operation features flat and reference shared use cases from their owning slice - Make related code easy to find without duplicating it.
- [ARCH-08] Share text planning across standalone edits, grouped edits and project checks. Validate combined replacements before writing and check intermediate syntax only when the next operation needs it - Keep valid grouped edits independent of the working directory.
- [ARCH-09] Use one timing and summary path based on verified operation results - Avoid duplicating command logic or rereading source to report a change.
- [ARCH-10] Introduce a session only when state must survive across interactions. Commands and sessions may call an orchestrator or a use case directly - Keep one-shot requests independent of interactive state.
- [ARCH-11] Check callers before moving a type. Keep operation-specific types beside the operation and shared types at the narrowest feature that owns their rules. Preserve the feature namespace for moves within it - Let readers find the responsible code without adding folders or imports solely for symmetry.
- [ARCH-12] Start with private methods. Move a group of rules into a supporting class beside its caller when the group has a distinct responsibility and a small set of entry points. Keep sequencing and failure handling visible in the caller - Let readers follow the workflow without splitting files to meet a line count.
- [ARCH-13] Pass workflow collaborators through concrete constructors. Wire a single use case at dispatch and assemble larger workflows in the selected command's `Create` method. Keep requests, session state, timers and locks local to their owners - Show dependencies up front and reuse stateless operations without a container or global state.
- [ARCH-14] Group file arguments with `--next` and dependent C# refactors with `--then`. Keep edit requests on the command line without a second file format or interactive parser - Give agents one compact syntax to learn and maintain.
- [ARCH-15] A use case must never call a command, an orchestrator or another use case, directly or through a callback. Extract shared rules into focused helpers - Keep workflow dependencies visible in one place.
- [ARCH-16] Keep `Run` and `Orchestrate` to coordination and guards. Let `Run` coordinate input, execution and reporting. Call CLI-specific parsing and reporting use cases from the command. Let `Orchestrate` sequence application operations and pass results between them - Keep application workflows independent of CLI conventions.
- [ARCH-17] Give each use case exactly one `Execute` method. Use named private methods for meaningful steps when they clarify the operation. Leave simple logic inline when extraction would obscure it - Make the operation readable from top to bottom.
- [ARCH-18] Guard a failed operation in its caller before passing data to the next operation. Keep domain validation inside the use case that owns the rule - Let each use case work independently of the preceding operation's result type.
- [ARCH-19] Pass a batch directly to the use case that owns it. Keep per-item planning, parallelism and ordered error selection inside that operation. Never bury an `Execute` call in a batch callback - Let the orchestrator check one result before continuing.

## Explicit flow

- [EF-01] Validate inputs up front with explicit guards and check for expected absence before dereferencing - Keep the main path clear and operate on valid inputs.
- [EF-02] Return expected failures as values. Keep the result check beside the call and guard failures before using the data - Make recovery visible in ordinary control flow.
- [EF-03] Use `null` or VB `Nothing` for meaningful absence. Use a named result when callers need the reason. Normalize external nulls to empty strings or collections only when the contract treats them as equivalent - Preserve the distinction between missing and empty values.
- [EF-04] Name meaningful conditions and transformations. Use block branches when a decision needs multiple steps - Make decisions and their consequences easy to follow.
- [EF-05] Name fixed rules and values that carry domain meaning, and name units where needed - Make values understandable at the point of use.
- [EF-06] Keep statements that perform the same step together. Put one blank line between distinct logic stages and consecutive guard blocks - Make the flow easy to scan.
- [EF-07] Extract a helper when its name explains a cohesive rule or operation - Make each jump worth following.
- [EF-08] Explain reasons or label meaningful stages in longer code. Omit the final period in short comments - Give readers context the code alone cannot convey.
- [EF-09] Keep each method at one level of detail. Write session loops, `Orchestrate` and `Execute` as a sequence of named steps with visible guards. Put the details of each substantial step in a private method - Let readers follow the workflow before exploring how each step works.
- [EF-10] Never nest an `if` inside another conditional branch. Always use early exits with `return`, `continue` or `break`. Extract a cohesive step when its guards need their own scope - Keep the main path flat and visible.
- [EF-11] A nullable `Error` can express failure directly when `null` means no error. Avoid adding `Succeeded` just to repeat that check. If a result exposes `Succeeded`, it must account for every required check and item in the operation - Prevent callers from treating an unchecked plan as a successful outcome.
- [EF-12] In production code, assign calls to private helpers, use cases and framework methods to meaningful locals before passing their results as arguments. Keep the work in the branch or callback where it belongs. Obvious values such as `string.Empty` and simple formatting such as `string.Join` can stay inline. Keep NUnit assertions idiomatic - Let readers see what each argument represents without tracing nested calls.

## .NET conventions

- [DN-01] Use `var` for initialized C# locals and inferred `Dim` in VB. Give locals meaningful names - Let names explain what the values represent.
- [DN-02] Put opening and closing braces on their own lines and use blocks for conditionals - Keep scope and control flow visible.
- [DN-03] Use block `If...Then...Else` statements - Keep branch bodies and their boundaries visible.
- [DN-04] Keep short signatures on one line and use one parameter per line when wrapping - Keep parameters easy to scan.
- [DN-05] Group a long parameter list into a named request when the inputs form one operation contract. Use a class for new C# request DTOs - Give the caller a clear contract.
- [DN-06] Keep simple queries fluent and give distinct business checks clear stages. Use a block predicate when the checks belong together - Make the query's decisions readable where they run.
- [DN-07] Preserve evaluation order, short-circuit behavior, and deferred execution where applicable - Keep a readability change from altering behavior or materializing results early.
- [DN-08] Put each class and enum in its own file named after the type - Make types easy to find and move.
- [DN-09] Default ordinary classes to public and allow inheritance in handwritten and generated code. Use `internal` or `Friend` to enforce an assembly boundary and `sealed` or `NotInheritable` to prevent inheritance deliberately - Make restrictions explicit decisions.
- [DN-10] Give simple C# DTOs `get` and `set` auto-properties with valid defaults. Set values at call sites with object initializers - Keep optional values and what the caller supplies easy to see.
- [DN-11] Put each enum file in its owning slice's `Types` folder - Keep the slice's named options easy to find.
- [DN-12] Use named types for grouped values throughout C# and VB.NET. Keep tuple syntax out of the codebase - Make data contracts and defaults explicit.
- [DN-13] Use lists for string collections. Convert framework-provided arrays at the entry point - Give workflow steps a consistent collection shape.
- [DN-14] Prefer returning a value directly. For multiple outputs, reuse or define a named result. Avoid by-reference parameters such as C# `ref`, `out` and `in` or VB `ByRef` in our own signatures - Let callers see the full outcome in one place.
- [DN-15] Annotate optional C# references with `?` and guard them before use. Treat nullable warnings as errors in the CLI and tests. Fix the contract or control flow instead of adding `!` or a placeholder object to silence a warning - Keep missing values visible to the compiler and callers.


## Code generation

- [GEN-01] Take supported declaration choices from the request and apply defaults for omitted options - Let callers control the shape of generated code.
- [GEN-02] Verify every file written by an edit against its planned bytes before reporting success. Keep previews read-only and report builds and tests separately - Give callers evidence of the write without implying semantic correctness.
- [GEN-03] Stage replacements beside the target, recheck the original bytes and rename over the target in one operation - Keep the original path available without creating backup files.
- [GEN-04] Keep this repository's style rules local. Leave project instructions untouched during setup and generate property initializers only when requested - Let each target project choose its conventions and default values.
- [GEN-05] Resolve C# refactoring steps against the current in-memory project and check the final plan for new compiler errors before writing each file once - Let later operations use earlier changes without leaving partial work after a planning failure.
- [GEN-06] Reuse semantic models only within one compilation and collect parallel analysis results in source order - An unchanged file can bind differently after another file changes, and worker timing should never select the first diagnostic.

## Testing

- [TEST-01] Use NUnit for EditBear tests - Keep test discovery and assertions consistent across the repo.
- [TEST-02] Parameterize cases that exercise the same behavior. Use `[TestCase]` for short inline examples and `[TestCaseSource]` for larger inputs - Cover variations with one test body and give distinct behaviors their own tests.
- [TEST-03] Compare the same commands on the previous and new builds. Measure batching separately and check the managed CLI as well as the native build - Distinguish implementation gains from fewer launches and measure what the source download delivers.
- [TEST-04] Give each NUnit fixture its own mutable files and keep cases sharing fixture state sequential - Independent fixtures run concurrently during validation.

## Deployment

- [DEPLOY-01] Keep the CLI portable and fully offline. Require no installation, administrator rights, runtime downloads, network calls, or account on the target machine - Support restricted environments and keep sensitive data local.
- [DEPLOY-02] Keep development tools and online benchmarks out of the portable package. Use synthetic inputs for online benchmarks - Keep workstation data local and the runtime lightweight.
- [DEPLOY-03] Exclude personal details, build paths and debug symbols from source archives - Keep developer and machine identifiers out of distributed files.
- [DEPLOY-04] Ship source only. Keep the default CLI build offline with the installed .NET 10 SDK. Isolate test and native build dependencies from it - Let people build without downloading packages or prebuilt executables.
- [DEPLOY-05] Refuse Windows replacements of encrypted files and files with protected or explicit access rules before staging - A new sibling can inherit broader permissions than the original.
- [DEPLOY-06] Keep source downloads to production C# files, EditBear.csproj and the skill folder. Test the exported archive with an empty package cache - A clean download must build independently of developer files.
- [DEPLOY-07] Distribute the source ZIP from main. Skip releases and version tags unless explicitly requested - Keep one current download and preserve Git history.
- [DEPLOY-08] Use UTF-8 for redirected CLI input, output and errors - Windowless agents can inherit a legacy code page that loses source text and paths.

## Maintaining these rules

- [DOC-01] Record each settled implementation convention in this file as a numbered rule with its reason - Carry the maintainer's decisions across tools and sessions.
