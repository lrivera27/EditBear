# EditBear

- [01] Keep production and test C# sources, both project files, the EditBear skill and its command reference and scripts, README.md, AGENTS.md, CLAUDE.md and design.md. Retain the Git ignore and export rules, portability workflow, EditBear icons, developer solution, native publish profile and metadata packer. Keep development files out of the source download. Further exceptions require maintainer approval.
- [02] Windows first. Keep APIs portable except for .NET permission checks that protect files during replacement. CLI uses only .NET 10 and SDK Roslyn. Agents must compile from source before use.
- [03] Preserve safety and correctness. Always save tokens. At most 10% slower than direct editing.

## C#

- [04] When an `if` body is one statement written on one line, omit the braces and indent the statement on its own line below the condition. Keep Allman braces for multiline bodies, multiple statements and other blocks so their scope stays clear. Separate each control-flow statement (including if, for, while, return and continue) from adjacent statements with one blank line so branches, loops and exits stand out. Keep one blank line between stages. Short signatures inline, wrap one parameter per line.
- [05] Use var. Name decisions, transformations and units. Declare constants as PascalCase class members so domain values are easy to find. No local constants. Keep self-explanatory display text inline to avoid indirection. Assign calls before passing results except simple formatting.
- [43] When a condition combines distinct rules, give each rule a descriptive boolean variable so readers can see what drives the decision. Keep simple checks inline. Evaluate each variable where it is needed and use early exits to preserve evaluation order and short-circuiting.
- [06] Validate upfront with guard clauses. Never nest ifs. Mark and guard nullable references. No suppression or dummy defaults. Preserve meaningful nulls.
- [07] Return an explicit success or failure result. Check it immediately so callers use a value only on success. Report success only when every required check and item has passed.
- [08] Return named results for multiple outputs. No tuples or ref/out/in parameters. Convert string arrays to List<string> at entry.
- [42] End the railway at the command or processor. Its reporting methods consume the complete outcome, choose messages and write output. Have helpers return values or formatted lines. Keep accumulation local to the method that owns it and leave input objects and collections unchanged.
- [47] Return partial work as the operation's own typed result on `Result<T>.Failure`. Consume it at the boundary before changing result types. A failed step skips dependent operations and only the error can pass to a different type. Keep display rules out of the operation so other callers can use the structured data.
- [09] Default to public unsealed classes. One type per matching file. A nested result variant may use a partial declaration of its owner around that single type, as in `Success.cs`. Enums in feature Types/. Group long inputs into request classes. DTOs use get/set, valid defaults and object initializers.
- [10] Apply the Single Level of Abstraction Principle (SLAP) to every method. Keep sibling branches at the same level of detail. Extract cohesive private steps so readers can compare the alternatives without tracing their implementation. In private methods, comment only to explain non-obvious reasoning. Preserve useful comments and omit trailing periods on short comments.
- [11] Keep LINQ fluent. Keep a single call inline with its source. For two or more chained calls, put the source on its own line and indent each call below it, including the first, so every step is easy to scan. Separate distinct checks, group related ones in block predicates. Preserve order, short-circuiting and laziness.

## Vertical slices

- [12] Group related CLI operations under one capability Command. The command or processor owns the end-to-end user operation. An orchestrator coordinates a cohesive section of that work, even when only one command needs it. Give independent operations their own reusable use cases. Call a lone use case directly so each layer has a purpose.

### Architectural decision table

| Situation | Use |
|---|---|
| Implementation detail | Private method |
| Shared stateless logic | Pure helper |
| Pure behavior natural to an existing type | Extension method |
| Independent application operation | UseCase |
| Cohesive sequence of use cases, including operation-specific parsing | Orchestrator |
| End-to-end user operation and reporting | Processor or CLI Command |
| Data transport | DTO |
| Complex, configurable object construction | Builder |
| Predetermined creation that hides setup | Factory |

- [13] Give each role one public method, `Processor.Process` (CLI `Command.Run`), `Orchestrator.Orchestrate` or `UseCase.Execute`. Use the matching role suffix and implement `IUseCase<TRequest, TResponse>` or `IOrchestrator<TRequest, TResponse>` with exactly one typed request and a `Result<TResponse>` return value. Group related inputs in the request so callers can propagate failures through `Execute` or `Orchestrate`.
- [14] Processors call UseCases and sibling Orchestrators. Orchestrators call only UseCases. UseCases call none of these roles, even indirectly.
- [15] Program.cs dispatches. Commands select the operation and report the outcome. An orchestrator may accept CLI arguments and pass them to a parsing use case. Keep parsing rules, validation and I/O inside the operations that perform them so the orchestrator only sequences and guards.
- [46] Place each step at the lowest level that owns all consumers of its result. This includes CLI parsing. Move the parser into the orchestrator if only that section uses the request. Parse once in the command or processor when it also needs the result for routing, another workflow or reporting. Reuse is a benefit of an orchestrator, never a prerequisite.
- [16] Feature/operation folders, role suffixes, entry points at feature root. Keep single operations flat. Check callers before moves. Preserve feature namespaces. Keep operation-specific types beside their UseCase. Keep workflow requests and results beside their orchestrator. Give reusable operations their own folder at the nearest common feature root. Reserve its Shared/ for supporting types shared by siblings so operations stay visible.
- [17] Give supporting classes a role from the table. Keep genuinely shared helpers at their narrowest common owner. Use private instance methods and fields. No `private static` declarations. Pure DI. Inject via constructors, default to concrete types. Compose only the selected command at dispatch to avoid startup work. Name orchestrator variables and parameters after their type in camelCase.
- [50] Count production owners through the full call chain. Put behavior owned by one use case in its private methods. Give an independent operation a typed use case and coordinate it in the owning workflow. Multiple calls, factory wiring and tests do not make a helper shared. Keep extensions intrinsic to their receiver and keep command decisions out of DTOs, extensions and factories so readers can follow the work from the entry point.
- [18] Keep requests, timers and locks local. Use sessions as processors only for state spanning interactions. Pass whole batches to owning UseCases for planning, parallelism and source-ordered errors. Never Execute via callbacks.

### Method composition

- [38] Use the Composed Method pattern in `Processor.Process`, `Command.Run` and `UseCase.Execute`. Write the public method as a sequence of steps named in domain terms so it reads like a specification. Keep guards beside the steps they protect. For example, a parser can read options, split arguments into groups, validate the groups and create the request.
- [39] Follow the Stepdown Rule. Place the public operation first, then its private steps in reading order. Keep each step's details close to it so readers can follow the workflow before exploring implementation details.
- [40] Place a short `//` comment directly above each workflow call (`Execute` or `Orchestrate`) in commands, their handlers, processors and orchestrators. Label each main step inside `Execute`. Describe what the step does so readers can follow the workflow without jumping to the method definitions.

### Exception handling

- [33] Processor.Process (CLI Command.Run) validates boundary input and calls the Orchestrator or single UseCase inside a final try/catch. Let cancellation propagate when applicable. Log any unexpected exception that reaches this boundary and return a safe failure without exposing internal details to the caller.
- [34] Keep the full sequence, guards and routing branches in `Orchestrate` so the workflow reads top to bottom. Avoid private methods in orchestrators. Keep business rules in the UseCase that owns them. Let unexpected exceptions reach the Processor.
- [36] In orchestrators, name each intermediate result and pass it to the next compatible UseCase with `next.Execute(result)`. The extension delegates to `result.Bind(next)` so failures skip dependent operations and each result stays visible in the debugger. When routing or selecting a request property requires the value, guard with a `Result<T>.Success` pattern and return `result.PropagateFailure<TResponse>()` on failure.
- [45] Allow only direct `Execute` steps, named results, routing guards and returns in orchestrators. Pass named inputs or a request property such as `request.FileSearch`. Keep callbacks, inline transformations, nested calls and direct `Map` or `Bind` calls out of the workflow. Each use case accepts only the inputs it needs and returns only what it produces.
- [48] Join independent inputs with the railway extension `consumer.Execute(first, second)`. The receiving request implements `ICombinedRequest` and assembles its fields in `From` after both inputs succeed. The first failure in argument order wins. Keep the use case's single-request entry point available to direct callers. Never pass unrelated workflow context through an intermediate operation.
- [37] Share discovery and reading in one lookup orchestrator for bare names and qualified symbols. Branch on `RequiresBinding` so only qualified searches pay for compilation. Keep position-based definitions separate and require a compiled scope for both semantic search and definition resolution.
- [35] UseCase.Execute returns ordinary validation failures directly. Catch only specific expected exceptions, scoped to the I/O or API call the UseCase owns. Translate them into failure results where the operation has the context to explain them. Let unexpected exceptions and cancellation propagate.

## Editing guarantees

- [19] UTF-8 redirected streams. CLI requests only. Group files with --next and dependent refactors with --then.
- [20] Share planning across standalone, grouped and project edits. Resolve each step against current in-memory sources. Scope semantic models to one compilation. Collect parallel results in source order.
- [21] Check intermediate syntax only as needed. Validate combined replacements and reject new compiler errors in final refactor plans before writing. Previews never write.
- [22] Refuse encrypted files, protected or explicit permissions and uncertain protection before staging. Stage beside target, recheck original bytes, atomically replace once without backups. Verify planned bytes on disk.
- [49] Verify a destination before removing its source or declaration. Keep reused destinations locked and recheck them before replacement. On late failure, report the actual writes and removals once so the caller knows what remains on disk.
- [23] Time and summarize verified results through one path. Report builds and tests separately.
- [24] Honor requested declaration options. Default omissions only. Generate initializers only on request. Never impose repository style or overwrite target instructions.

## Tests and distribution

- [25] Isolate NUnit and test tooling in EditBear.Tests/. No benchmarks in repo. One behavior per test method. Always label test stages with // Arrange, // Act and // Assert. Separate stages with blank lines. One Act per test. No ifs, switches, ternaries, loops or computed expectations. Name the system under test `sut` (`SutPath` for CLI path constants). Prefer [TestCase] for input variations and [TestCaseSource] for larger data. Mirror feature folders. Split fixtures by behavior or setup to keep files focused. Isolate fixture files and serialize shared state. Use [SetUp] for common preparation and [TearDown] for fixture cleanup. Keep case data in Arrange and prefer `using` for local resources.
- [26] Measure identical commands externally across builds, batching separately. Only synthetic inputs online.
- [27] Build and run offline with installed SDK. No installs, downloads, admin rights or accounts. Verify source ZIP with empty package cache.
- [28] Ship only production .cs, EditBear.csproj and skill from main. Exclude personal data, build paths and symbols. No tags or releases unless requested.

## Contributor workflow

- [29] Separate agent worktrees or disjoint files with stable scan scope. Record settled conventions here as numbered rules with reasons.
- [41] Leave each completed refactor step unstaged for review. When the maintainer asks to start the next step, commit only the previous step's changes first so each diff stays easy to inspect.
- [44] Before handing off a refactor step, review the affected workflow from command to report, including unchanged callers. Check the step comments, contracts, failure paths and ownership of results. Use the local linter and `review-editbear-refactor` skill when available so gaps across files are visible even when the diff is clean. Include `--rule '17.OWNER,17.EXTENSION' --strict` and check actual ownership across language variants and indirect calls.
- [30] Once supported, use EditBear when shorter. Prefer ordinary tools for simple edits, custom logic and new tests. Batch discovery, help and wildcard previews. Check each find/references/callers result. Resolve overloads by declared types.
- [31] Preview wildcards. For explicit targets use --summary with --apply then build on success in one shell call. Reference the matching local nunit.framework.dll for NUnit edits. Check paths, verified count and build. Run relevant tests.
- [32] Report failures and gaps before fallback. Respect refusals. Fix recurring gaps with focused regression tests when in scope. End verified writes with one combined 🐻 EditBear line giving changes, count and measured time.
