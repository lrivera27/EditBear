# EditBear design

EditBear gives coding agents compact commands for repeatable source edits. The agent decides what to change, EditBear does the mechanical work, and the agent reviews the result.

## Portable workflow

On an approved Windows x64 workstation, extract `bin/EditBear-win-x64.zip` to an allowed folder. Run `EditBear.exe` directly. The native executable contains the .NET runtime code and Roslyn parser it needs. It requires no installation, network, account, SDK, or separately installed runtime. The build is unsigned and subject to the workstation's execution policy. Keep project data and reports local. The online benchmarks use synthetic inputs and belong on a development machine only.

Each `.cs` argument starts a new group. When the paths and names are known, request the moves together, check the reported paths, then run the project's usual build. Inspect the affected declarations if a name or scope is uncertain. There is no need to reproduce their bodies in a prompt or patch.

~~~powershell
.\EditBear.exe extract-types Small/Models.cs OrderLine OrderTotal Large/Models.cs StockIndex WarehouseTotals --apply
.\EditBear.exe extract-types --all Orders/Order.cs Billing/Invoice.cs --preview
~~~

`--all` selects top-level classes and records except those matching the filename, ignoring case. Other declarations stay put. Moving every declaration can leave a header-only file. A file with nothing to move or an unsupported selection fails validation for the whole request.

Multiple sources are planned in parallel. The command checks all paths and takes the destination directory locks before applying independent edits in parallel. Results follow argument order. An I/O failure can leave completed edits in place. YAML batches retain their ordered writes.

## Default write verification

All commands that write files reread each final path and compare its bytes with the plan, including any encoding preamble. This includes standalone edits, extractions, class generation, YAML and interactive batches. Preview only validates the plan. A successful apply lists the changed paths and the number of verified writes. An existing identical extraction output can be reused without a write and is excluded from that count.

The source backup stays in place until the replacement passes verification. On failure, stop and inspect the error and any recovery file. Earlier changes can remain. Verification checks each file when written. Another process can still change it afterward.

For a precisely specified change, run the apply and project build together in one shell call, checking the exit code before building. Review the paths, verification report and build result. Inspect source if any check fails or the requested change is ambiguous. Use targeted tests for behavior.

## Implementing a C# property interface

When the interface already describes the values, pass its path and the new filenames. The CLI parses the contract once and uses the existing class-file checks before creating any files. Each output gets a public class in the interface namespace. The filename supplies the class name and language. VB uses `Global` to avoid adding the project's root namespace and brackets to escape identifiers.

~~~powershell
.\EditBear.exe implement Contracts/IStockItem.cs Current/StockItem.cs Legacy/LegacyItem.vb --preview
.\EditBear.exe implement Contracts/IStockItem.cs Current/StockItem.cs Legacy/LegacyItem.vb --apply
if ($LASTEXITCODE -eq 0) { dotnet build --no-restore --nologo }
~~~

- Supply one public C# interface inside a block or file-scoped namespace. Use ASCII identifiers starting with a letter. Class names start with an uppercase letter and contain letters or digits. Names must be distinct ignoring case.
- Supported properties have a getter and an optional setter. Use built-in scalar types such as `int`, `decimal`, `bool`, `string` and `object`. Methods, accessor bodies, inheritance, generics, nullable annotations and preprocessor directives are outside this command's scope.
- A get-only property triggers a constructor taking every property in source order. With all properties writable, insert `--constructor` before the action flags to request one. Otherwise strings default to empty and objects get fresh instances.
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

Use `inspect File.cs` or `inspect File.vb` for a compact outline. Add a method selector for its declaration and body. C# inspection lists common type, field, property, constructor and method declarations. VB recognizes one simple class or module with single-line declarations. VB name lookup ignores case. Its structural checks do not validate statement syntax. Avoid directives, complex declarations, XML and multiline strings. Use a normal project build after editing.

`MethodSelector` matches a name, an optional containing type and an optional list of parameter types. Use `Read`, `Item.Read`, `Read()` or `Item.Read(int, string)`. Match the declared spelling and include `ref`, `out`, `in` or `ByRef` where applicable. VB supports simple typed parameters such as `ByVal key As String`. Each lookup stays within the requested file and must identify exactly one method. Explicitly partial classes allow method inspection and body changes. Member generation remains restricted because a different file may already declare the member.

Put file-wide changes first. Use `--properties 'int Rank' 'string Title'` across both languages or `--property 'Rank As Integer'` in VB. Strings default to empty. `--add-method` takes a complete method. `--inject IClock` adds a field and an assignment and creates or extends a constructor. Review constructor callers. `--in Method` limits subsequent literal edits to the body until the next scope or file group. Each step uses the prior step's result.

Within a scope, `--rename old new` targets one ordinary local in a simple calculation. `--extract Helper` forwards plain arguments to a new private helper for a single return expression. VB supports numeric functions with explicit numeric parameters and a single Return, preceded by one Dim for rename. C# rejects uncertain references such as member names, type tests and inferred object member names. These are syntax-based, file-local operations. Build and check behavior separately.

The `diagnostics` command reads plain English build output from stdin, prints distinct errors and warnings, and returns nonzero on a reported failure or unknown outcome. Keep the build process exit code separately. No build tool is launched by EditBear.

For a C# method, read the declaration alone and send only the new body. The spelling and case must match. Both commands use the existing Roslyn parser and reject syntax errors, directives, ambiguous selectors and declarations without bodies. They do not load a solution or resolve symbols.

~~~powershell
.\EditBear.exe inspect Item.cs GetCount
.\EditBear.exe edit Item.cs --body GetCount 'return items.Count;' --apply
~~~

For a block, supply statements without outer braces. The new content replaces everything between the braces, including comments. For an expression body supply only the expression, such as `'items.Count'`. Use exact edits for multiline string literals or ambiguous signatures. The CLI checks syntax, then uses the existing planner, preview and write verification. Build and run behavior tests separately.

Use a literal edit when you know the text to change. Put each group's paths before its changes. Every file in that group gets the same changes in order, in memory, before a single write. Start a different set of paths and changes with `--next`. End the entire request with one `--preview` or `--apply`. Independent files are planned and written in parallel. An empty search, unexpected match count, overlapping matches or a duplicate target across groups prevents writes across the entire request.

~~~powershell
.\EditBear.exe edit Limits.cs Limits.vb --replace 'Math.Min(value, 25)' 'Math.Min(value, 80)' --preview
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --between 'Math.Min(' ', OriginalCap)' 'Math.Max(value, 3)' --apply
.\EditBear.exe edit A.cs --replace 'int id' 'long id' --next B.vb --replace 'id As Integer' 'id As Long' --apply
.\EditBear.exe edit 'Current/Limit?.cs' 'Legacy/Limit?.vb' --replace=2 'Math.Min(value, 25)' 'Math.Min(value, 80)' --apply
.\EditBear.exe edit Customer.cs --after 'public int Id { get; set; }' 'public string Name { get; set; } = string.Empty;' --apply
.\EditBear.exe edit Customer.vb --before 'End Class' '    Public Property Name As String' --apply
~~~

- Each search is case-sensitive, including in VB. It can match strings and comments. Include more context if a match is ambiguous. Build afterward to check language syntax and references.
- By default, every search must match exactly once per file. Use `--replace=2` to replace exactly two non-overlapping occurrences per file. Any positive count is supported. In YAML or interactive mode, add `count: 2` to a replacement step. Insertion anchors must remain unique.
- Quote filename patterns such as 'Current/Limit?.cs' or 'Legacy/*.vb'. EditBear expands each pattern in one directory and skips hidden and system files. Empty matches and duplicate targets fail validation. Apply resolves the patterns again, so use explicit paths when the target set must stay fixed.
- Repeat flags to chain edits in a single file. Later searches see previous changes. An empty replacement removes the matched text.
- `--between Start End Text` keeps both literal anchors. Each must occur exactly once in the file, in order and without overlap. The replacement covers every character inside, including comments and line breaks. Supply indentation explicitly. An empty string clears the span and adjacent anchors allow insertion. Use `--replace` when you need to validate the old contents. This option is specific to the edit CLI.
- Before and after take a unique fragment on one line and insert beside that entire line. New lines inherit the matched line's indentation plus any indentation supplied in the text. Repeating an insertion can add another copy.
- The CLI accepts multiline replacement text. The supported YAML shape uses single-line, single-quoted literals. Double a literal apostrophe inside quotes. A batch accepts one step per source.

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

- The CLI reads the supported YAML shape, resolves paths, and reports results. Direct and batch extraction use the same workflow. Type and enum extraction share filesystem planning and writes.
- Each operation owns its vertical slice and exposes `Execute`. Add a thin `Orchestrate` boundary when distinct use cases need to coordinate.
- Type extraction uses the Roslyn C# parser to locate declarations and their surrounding comments. NUnit covers behavior, including the CLI. See [AGENTS.md](AGENTS.md) for code conventions.

## Developer verification

Build on a Windows x64 development machine with the .NET 10 SDK and native build tools. The packaging check runs the standalone executable with a minimal environment on a temporary copy of EditBear. It combines two pairs of existing declarations, checks that preview leaves the copy intact, splits them, compares the complete project to the original, and rebuilds using the local NuGet cache. The ZIP includes the executable, usage notes, optional project instructions, the EditBear skill and license notices.

~~~powershell
dotnet publish EditBear.csproj -c Release -r win-x64 -p:PublishProfile=Native -p:BaseIntermediateOutputPath=obj/aot/
python -B Benchmarks/check_portable.py --package
dotnet test EditBear.Tests/EditBear.Tests.csproj -c Release
~~~

Run the local timing comparison with Python and the Codex CLI's patch utility. It times fresh processes with prepared inputs, rotates execution order, checks output files each run and independently builds each workflow's warm-up project. Add `--same-folder` to place all sources together.

~~~powershell
python -B Benchmarks/time_edits.py --cli bin/native/EditBear.exe --runs 11 --workflows grouped patch script
python -B Benchmarks/time_edits.py --cli bin/native/EditBear.exe --runs 11 --workflows grouped patch script --pairs 16
~~~

On the Windows development machine, medians in milliseconds were

| Source files | Grouped extraction | One prepared patch | Direct Python script |
| --- | ---: | ---: | ---: |
| 2 | 48.21 | 28.09 | 45.24 |
| 32 in separate folders | 93.57 | 171.82 | 192.46 |
| 32 in one folder | 108.42 | 176.14 | 181.62 |

For repeated decisions, compare twelve individual extractions with a single process receiving twelve YAML batches and a single grouped extraction.

~~~powershell
python -B Benchmarks/time_edits.py --cli bin/native/EditBear.exe --pairs 6 --runs 7 --workflows inline interactive grouped
~~~

Median times were 527 ms for separate launches, 122 ms for the interactive process and 65 ms for one grouped command. The benchmark feeds prepared input and excludes model generation and client round trips. The interactive input used 1,261 characters compared with 531 for grouped extraction. Prefer the grouped command when all selections are known.

## Direction

Measure total agent tokens and elapsed time against equivalent direct edits. Grow the command set around recurring work. Keep the CLI as the first interface and add a thin MCP adapter if a client needs it.

### Coordinating development sessions

1. Pick one recurring task. Write down the expected result, what must stay unchanged and what is out of scope. Keep the previous executable for comparison.
2. Give implementation and test sessions separate files and the same public contract. Have an independent reviewer try to produce a wrong edit that still succeeds. Use disposable synthetic projects.
3. The coordinator reviews the combined diff, reproduces failures and runs NUnit, the portable self-rebuild and focused behavior checks. Check for added dependencies, offline compatibility and package growth.
4. Compare with direct editing and the previous command on the same input. Report failures, elapsed time and token usage separately. Keep the change small, document supported cases and push a verified checkpoint before expanding scope.

### Project edits and concurrent writers

The [mixed project trials](work/project-trials.csv) paired ordinary editing with portable project guidance on the same synthetic request. Each run identified a project reference, renamed a C# method, changed matching call arguments, injected a dependency at construction sites, propagated a property in both directions, extracted a property interface and refactored a VB calculation. The source check compared the expected files and their contents ignoring whitespace, then rebuilt the two projects. Dependency reporting was checked separately in the offline package test.

Three of five attempted pairs produced two independently verified results. Totals include all three complete pairs. The first used the initial guidance, the others used command examples. The Sol agent used all seven operations in one complete pair. Both successful Terra runs mixed direct edits with EditBear, reporting three changed paths through the tool. These figures measure the workflow with the skill available.

| Combined across complete pairs | Ordinary | EditBear available |
| --- | ---: | ---: |
| Seconds through build | 112.852 | 80.702 |
| Shell calls | 15 | 12 |
| Output tokens | 3,965 | 2,159 |
| Total tokens | 284,328 | 265,842 |
| Uncached input tokens | 24,107 | 38,147 |

Elapsed time fell 28.5% and output tokens fell 45.5%. Total tokens fell 6.5%, while uncached input rose 58.2%. This small trial does not establish lower cost. In pair 2 the ordinary workflow built but omitted the interface on Stock. The runner stopped before recording its counterpart. In pair 5 the EditBear workflow built but a subsequent git diff outside a repository failed the combined shell command, preventing independent verification. The runner now retains successful counterpart results and stages a disposable Git baseline for future runs.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary project --project-rules --pairs 1 --parallel
~~~

Three processes sharing one executable edited the same relative path in separate Git worktrees for 12 rounds. All 36 writes verified on both versions. In a shared folder, three processes editing distinct files succeeded 20 of 60 times on v0.1.0 and 60 of 60 times with per-file locks. When each process also edited a shared target, one group succeeded per round across 20 rounds on both versions, with no partial changes observed. Grouped source edits acquire all target locks before rechecking original bytes. Keep discovery inputs stable during project-wide changes. There is no snapshot isolation or group rollback after an I/O failure.

The Windows x64 executable grew from 12,079,616 to 12,892,672 bytes. Project inspection reads XML declarations directly with DTDs prohibited and no resolver. Disabling the default network resolver at publish time kept the HTTP client out of the native package.

### Appending a required parameter

`change-signature` scans C# syntax within a directory and checks possible VB callers. It admits one non-overloaded class method and at most one directly implemented interface declaration in the same namespace. It validates each name occurrence and stops at the first unresolved reference. An accepted call uses a simple receiver and positional arguments whose types can be checked from literals or the immediate method's parameters. The command handles one new bool, int or string parameter with a literal argument. It does not change the method's logic.

The planner compares the source used for discovery with the text it is about to edit, reparses the result, and passes the plans to the existing batch validation and verified writer. The usual per-file recovery rules apply. There is no solution-wide binding, implicit call discovery or guarantee about external consumers. A development probe using full Roslyn binding alone produced a 28.3 MB executable and reported missing framework type references. The shipped CLI uses the existing syntax parser and stays near 12 MB.

The [three paired comparisons](work/signature-trials.csv) used the same unhinted task with one C# interface, an implementation and 14 callers. The agent had to add a required bool parameter, pass false, preserve comments containing similar calls and build. Only EditBear workspaces received the portable project instructions. Two Terra pairs and one Sol pair ran with concurrent workflows. All six runs passed independent source checks and rebuilds.

| Combined across pairs | Ordinary | EditBear | Reduction |
| --- | ---: | ---: | ---: |
| Seconds through build | 74.069 | 29.208 | 60.6% |
| Shell calls | 18 | 3 | 83.3% |
| Output tokens | 1,903 | 552 | 71.0% |
| Total tokens | 293,860 | 90,228 | 69.3% |
| Uncached input tokens | 23,029 | 17,484 | 24.1% |

Each EditBear session used one shell call. This small, supported fixture does not measure billing or the cost of handling unsupported references. After the trials, shared file enumeration moved to FileEdits and the planner tightened ref-argument and dynamic checks. The packaged executable replayed the same fixture, verified all 16 files and passed an independent rebuild. Median preview took 43.5 ms across seven warm processes. A separate runtime check observes a true argument passed through an interface for 100 inputs.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary signature --project-rules --pairs 2 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary signature --project-rules --pairs 1 --parallel
~~~

### Targeting one overload across eight files

The [three paired comparisons](work/overload-trials.csv) used identical prompts with known file paths. Agents changed only the 32-bit overload in four C# and four VB partial classes. The 64-bit overload had identical logic. Each pair ran concurrently. All six runs passed source checks and independent rebuilds. The separate portable runtime test splits each type across two files and checks all three overloads, including the parameterless one in the other file.

| Combined across pairs | Ordinary | EditBear |
| --- | ---: | ---: |
| Seconds through build | 60.119 | 37.250 |
| Shell calls | 13 | 4 |
| Output tokens | 1,740 | 773 |
| Total tokens | 220,993 | 105,116 |
| Uncached input tokens | 21,621 | 17,559 |

Each EditBear run was faster and used fewer total tokens. Sol used 8,531 uncached input tokens against 5,363 directly. The small sample and variable cache hits limit conclusions about billing or unrelated tasks. Repeat the development benchmark with two Terra pairs and one Sol pair.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary overloads --project-rules --pairs 2 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary overloads --project-rules --pairs 1 --parallel
~~~

### Finding calls before editing

The [five paired comparisons](work/callers-trials.csv) gave fresh agents the same prompt without filenames or a tool hint. Four of eight synthetic C# and VB files called `Math.Min(value, 25)`. The other four had that text in comments and strings. All ten agents built successfully, passed independent source checks and passed a separate rebuild. EditBear runs also had to locate candidates and apply all four changes together.

The first three pairs used paths, line numbers and enclosing method names. The last two used revised project guidance and a CLI that includes short source lines for `callers`. It omits lines over 100 characters and lines containing quotes, `//` or `/*`. Both versions scan files on demand without loading a solution or persisting an index.

| Result format | Pairs | Direct / EditBear seconds | Direct / EditBear output tokens | Direct / EditBear total tokens | Direct / EditBear uncached input |
| --- | ---: | ---: | ---: | ---: | ---: |
| Locations | 3 | 65.967 / 52.756 | 1,666 / 1,103 | 273,145 / 238,296 | 22,007 / 24,969 |
| Short lines | 2 | 44.147 / 28.153 | 1,216 / 644 | 187,340 / 127,913 | 12,044 / 12,325 |

Each row sums paired runs. With short lines Terra took two shell commands instead of six, and Sol took four in both workflows. Sol's total tokens fell only 0.7%. Uncached input rose 2.3% across the two pairs, and shell output grew from 9,554 to 11,641 characters. These results measure the entire lookup, edit and build workflow. Different session mixes, concurrent execution and cache variation limit comparisons between rows. They do not establish lower billing costs or isolate the contribution of lookup.

For a local timing check on 1,000 tiny synthetic files with four calls and no decoys, median process time over seven warm runs was 70 ms for `callers` and 55 ms for `rg -inw`. Narrow the directory for common names.

To repeat the current comparison on a development machine, run once per model.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary callers --project-rules --pairs 1 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary callers --project-rules --pairs 1 --parallel
~~~

### Model overhead with project instructions

Three [matched trials](work/overhead-trials.csv) compared the same eight-file task with three fresh agents each. Two triples used Terra and one used Sol. Each triple ran concurrently with its starting order rotated. The task text never mentioned EditBear. The ordinary workspace had no tool or EditBear instructions. Both tool workspaces had the same executable from `d3b90b2`. The `current` variant used the instructions from that commit. The `lean` variant put an apply-and-build example first and shortened the skill. All nine passed the source comparison and independent rebuild.

| Totals over three runs | Ordinary | Previous guidance | Short guidance |
| --- | ---: | ---: | ---: |
| Seconds including agent build | 68.442 | 37.690 | 35.922 |
| Shell calls | 11 | 7 | 6 |
| Output tokens | 2,201 | 829 | 799 |
| Uncached input tokens | 19,364 | 17,016 | 17,046 |
| Total tokens including cached input | 173,501 | 159,797 | 142,133 |

Short guidance finished faster than direct editing in every triple. Terra applied and built in one call both times. Sol tried an unsupported bracket range, retried with explicit paths, then ran a separate Git check. It used 83,977 total tokens versus 50,184 for direct editing. Across all three runs, shortening the original guidance saved 11.1% of total tokens and 4.7% of elapsed time. Uncached input grew by 30 tokens. Much of the aggregate gain came from avoiding a skill lookup in one Terra run. These trials do not establish a billing difference or a general speedup across operations.

The packaged guidance also clarifies filename patterns after the Sol run. Member collision checks and property defaults were hardened after these measurements. Use this command on the development machine to compare the shipped guidance with direct editing using the same unhinted prompts.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary members --project-rules --pairs 3 --parallel
~~~

### Adding properties and scoping a change

The [agent trials](work/members-trials.csv) add three properties and change only Upper across eight synthetic C# and VB files. Lower has the same expression. The checker compares all eight files and independently rebuilds. Each pair ran concurrently.

| Initial implementation | Direct edit | EditBear |
| --- | ---: | ---: |
| Successful trials | 3/3 | 2/3 |
| Seconds through build, two complete pairs | 48.893 | 54.138 |
| Output tokens, same pairs | 1,598 | 1,696 |
| Uncached input tokens | 10,146 | 15,124 |
| Total tokens | 120,160 | 181,300 |

The initial version needed separate property lists and rejected Sol's explicit string defaults. The revised version accepts those defaults and one shared list of primitive types. The failed command passed a local replay and rebuild. A separate Sol discovery run passed in 15.228 seconds with 297 output tokens and 67,603 total tokens. Its project example closely resembled the task, so the shipped examples now use different inputs. This was an unpaired check. The results do not establish a time or cost saving for the revised workflow.

In 21 alternating local runs per workflow, the executable at `0f2d10c` took a median 42.35 ms for prepared literal edits with 639 argument characters. The new executable took 48.67 ms with separate lists (225 characters) and 48.45 ms with a shared list (126 characters). All outputs matched byte for byte. Argument lengths exclude the executable and use Python's Windows command-line quoting. The portable check also builds and runs both languages after applying injection, method insertion, scoped edits, rename and extraction.

To measure the current shared-list guidance on a development machine, run the following.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary members --pairs 3 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --discover members
~~~

### Reading and replacing one method

In a synthetic 420-line C# file, `inspect` returned 15 lines for `Sellable`. [Agent trials](work/method-trials.csv) asked for one return statement using `Math.Clamp`. One Terra comparison passed all three source checks and rebuilds.

| Workflow | Seconds through build | Shell output characters | Uncached input tokens | Output tokens | Total tokens |
| --- | ---: | ---: | ---: | ---: | ---: |
| Direct edit | 15.701 | 11,366 | 6,617 | 343 | 47,792 |
| Literal edit at `926fbf2` | 13.678 | 11,436 | 6,662 | 319 | 47,941 |
| Inspect and replace body | 13.582 | 579 | 4,237 | 246 | 42,883 |

All three Sol runs built but differed from the reference source. The temporary files were discarded before the checker reported diffs, so the reason remains unknown. Those trials have no verified timing or token results. A separate Sol discovery run used both commands without a prompt hint and passed. One matched comparison is insufficient to claim a general speedup.

The paired runs used the first native build. Review then tightened handling of directives, malformed encodings, comments and multiline literals. The discovery run used the revised build. Across 21 alternating local replays, median apply time with prepared arguments was 50.70 ms for literal replacement and 52.37 ms for body replacement. Argument text fell from 311 to 108 characters. The resulting calculation matched the original on 100 input combinations. The portable check now restores `FileContent.Matches` and rebuilds the source tree.

To repeat the comparison with one current executable, run the commands below. The literal workflow uses only features available in the previous version.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary literal method --pairs 1 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --discover method
~~~

### Replacing text between anchors

The previous CLI added `--between` to its own edit slice. The resulting build used it to update CLI help and NUnit cases together. The portable check uses a multiline end anchor to restore a namespace before rebuilding EditBear.

A local replay examined zero-context Git diffs of modified C# files from `5fe621c` through `a8230b7`. Of 34 hunks removing two or more lines, 30 had unique anchors within five adjoining full lines on each side. For 21, those anchors were shorter than the removed text. All 21 edits were applied individually to temporary copies and matched the expected bytes. A single 227-line deletion accounted for most of the character savings. For small known edits, prefer exact replacement.

The [paired comparison](work/between-trials.csv) replaced varying multiline expressions in four C# and four VB files. Agents knew the enclosing expression. Both workflows could script the change and combine it with the build. All six runs passed independent source checks and rebuilds.

| Three eight-file pairs | Direct editing | EditBear |
| --- | ---: | ---: |
| Combined seconds through build | 61.498 | 34.779 |
| Shell calls | 10 | 4 |
| Output tokens | 1,967 | 616 |
| Uncached input tokens | 26,048 | 17,038 |
| Cached input tokens | 153,088 | 86,656 |
| Total tokens | 181,103 | 104,310 |

Time fell 43.4%, output tokens 68.7% and total tokens 42.4%. No billing data was collected. A separate agent chose `--between` using the portable guidance without a tool hint in its task.

A separate single-file probe asked Terra to simplify `Upper` in `Current/Limit1.cs` without identifying the enclosing expression. Direct editing passed in 13.238 seconds. Both agents instructed to use one EditBear invocation stopped before the build. The first picked a repeated semicolon. After a diagnostic improvement the second supplied literal PowerShell escapes in a single-quoted anchor. Both failed safely. A local replay confirmed no writes, then replaced the span using `'Math.Min('` and `', OriginalCap)'`, verified the seven unchanged files and rebuilt successfully. The three paired totals above cover only the eight-file task.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary between --pairs 2 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary between --pairs 1 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --discover between
~~~

### Using EditBear to change EditBear

The previous executable edited the command parser. After compiling that change, the new command updated its own CLI help and tests in one invocation. A separate replay on a temporary checkout of `13b485e` applied all three C# changes using one `edit` command with two `--next` separators. The resulting source text matched the working tree and the rebuilt test project passed all 159 tests. Across 21 alternating runs per method using the same prepared edits, the median fell from 127.86 ms for three launches to 50.38 ms for one. The portable check now restores two distinct namespaces in one grouped edit before splitting declarations and rebuilding.

The [agent comparison](work/next-trials.csv) used synthetic files containing two expressions. Agents changed only the upper limit in four C# files and only the lower limit in four VB files. Independent checks verified the resulting source and rebuilt both projects. Both workflows used one shell call per run.

| Three paired runs | Direct editing | EditBear |
| --- | ---: | ---: |
| Combined seconds through build | 49.867 | 31.210 |
| Output tokens | 1,658 | 593 |
| Uncached input tokens | 15,815 | 12,288 |
| Cached input tokens | 72,576 | 75,520 |
| Total tokens | 90,049 | 88,401 |

All three pairs finished faster with EditBear. Combined time fell 37.4% and output tokens fell 64.2%. The reduction in total tokens was 1.8%. A separate discovery run chose `--next` from the project guidance without an explicit tool hint. Its numbers are excluded from the paired totals.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --compare ordinary next --pairs 2 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --compare ordinary next --pairs 1 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --discover next
~~~

### Will the agent choose EditBear?

The [discovery runs](work/discovery-trials.csv) gave fresh sessions a synthetic project, a local executable, the portable project rule and the repository skill. The prompts described only the task and the required build. All four agents chose EditBear. The ordinary edit took one shell call. Counted replacement, grouped extraction and interface generation each took two. Each run required a successful EditBear apply with the expected verification report, a successful agent build and independent checks. The counted task accepts either explicit filenames or patterns. The interface check also exercises both constructors.

In an earlier exploratory edit, an agent given the skill alone used a script. That is why the [project setup instructions](.agents/skills/editbear/references/commands.txt) put a compact rule in the project's normal instruction file. These runs test tool selection. They do not isolate the skill's effect or establish savings across models.

### Default verification for edits and extraction

The [ten runs](work/default-verification-trials.csv) used five matched pairs, two fresh sessions at a time. Every pair received the same task and guidance to combine editing and building when possible. The EditBear session also received command syntax and instructions to use the paths, verification report and build result, inspecting source on failure or ambiguity. The benchmark required the reported changes and verification count, a successful agent build, an independent source comparison and a rebuild. All ten runs passed.

| Task | Pairs | Combined seconds, direct / EditBear | Output tokens, direct / EditBear | Total tokens, direct / EditBear |
| --- | ---: | ---: | ---: | ---: |
| Two literal replacements per file across eight C# and VB files | 3 | 44.073 / 28.037 | 1,183 / 570 | 122,984 / 88,492 |
| Extract four C# types from two files | 1 | 25.069 / 9.630 | 801 / 174 | 64,031 / 30,824 |
| Replace two expressions twice each across eight C# and VB files | 1 | 16.615 / 9.796 | 509 / 219 | 30,772 / 28,865 |

The first three pairs repeated the earlier wildcard task. All three EditBear runs used one shell call. Time fell 36.4% and output tokens fell 51.8%. Total tokens fell 28.0%, driven mainly by the Sol pair where direct editing used three shell calls. The two Terra pairs together saved just 235 total tokens (0.4%) and consumed 362 more uncached input tokens. These results measure the command and agent guidance together. They do not establish consistent billing savings. The two single-pair tasks are exploratory.

The repeated edit added an overload to each method. The original unique-match command correctly rejected the request without writes. Using `--replace=2` for both expressions made 32 replacements. A separate local run checked the resulting bytes against the two requested substitutions. The default verification runs used `a3c1d5f`, followed by the counted replacement build for the final pair.

With the full patch already prepared, the local patch process was faster. Alternating the two processes for 21 timed runs each gave median times of 18.73 ms for the patch and 41.88 ms for EditBear on the original task. For the repeated task the medians were 18.87 ms and 41.76 ms. Agent timings above include generating the changes and running the build.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --pairs 2 --compare ordinary patterns --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --pairs 1 --compare ordinary patterns --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.2-sol --pairs 1 --compare ordinary grouped --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --pairs 1 --compare ordinary counted --parallel
~~~

### Checking generated files with a compact report

These measurements used the opt-in verifier at commit `e72cc16`. With verification now automatic, `implement` and `verified` use the same command. The latter adds guidance about using the report.

[Nine runs](work/verify-trials.csv) compared ordinary editing, EditBear with `--apply`, and EditBear with `--apply --verify` on the same twelve-property inventory contract. Each group used three fresh sessions in parallel on the same model, twice on Terra and once on Sol. Each session was encouraged to edit and build in a single shell call when possible. The verified workflow also explained the exact-match report and advised inspecting source on failure or ambiguity. All three groups used serial project builds.

| Metric | Direct editing | EditBear | EditBear with verification |
| --- | ---: | ---: | ---: |
| Median seconds through build | 29.160 | 13.436 | 9.924 |
| Combined seconds | 89.797 | 41.541 | 30.181 |
| Shell calls | 12 | 7 | 3 |
| Cached input tokens | 180,224 | 133,504 | 75,392 |
| Uncached input tokens | 25,659 | 13,546 | 12,232 |
| Output tokens | 3,219 | 899 | 604 |
| Total tokens | 209,102 | 147,949 | 88,228 |

The verified workflow used one shell call in each run. Combined time fell 66.4% and total tokens fell 57.8% against direct editing. Against ordinary EditBear, time fell 27.3% and total tokens fell 40.4%. The comparison measures the report together with guidance on using it. It cannot separate their effects. These results describe one mechanical task and do not measure billed cost.

All nine results passed the independent file checks, rebuild and constructor tests outside the timed interval. In two additional local checks, assigning the reserved quantity to the on-hand property still compiled in C# and VB. The exact comparison rejected both edited files and the independent runtime test detected both wrong values. Over 21 alternating local runs per command, median native process time was 41.09 ms for apply and 41.50 ms for apply with verification.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary implement verified --model gpt-6.1-terra --pairs 2 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary implement verified --model gpt-6.2-sol --pairs 1 --parallel
~~~

### Generating two implementations from one interface

The [ten builder runs](work/implement-trials.csv) used a synthetic inventory interface with twelve properties. Each pair ran two independent sessions on the same model, one using ordinary editing tools and one using the native command. Timings include the agent's build. Outside the timed interval the harness checks the changed files, rebuilds, creates both types and checks public read-only properties and every constructor assignment. It checks observable behavior and allows different formatting.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary implement --model gpt-6.1-terra --pairs 3 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary implement --model gpt-6.2-sol --pairs 2 --parallel
~~~

Three runs failed to create VB build directories under the Windows sandbox (MSB3191). This affected the direct run in pair 1 and both runs in pair 3. Pairs 4 and 5 used the same task with serial project builds and a single project reference chain. All four of those builds passed. The table includes only pairs where both workflows passed.

| Pair | Model | Direct seconds | EditBear seconds | Direct output tokens | EditBear output tokens | Direct total tokens | EditBear total tokens |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2 | Sol | 28.160 | 27.783 | 767 | 623 | 85,557 | 125,591 |
| 4 | Sol | 26.583 | 21.683 | 858 | 443 | 68,170 | 103,907 |
| 5 | Terra | 26.299 | 16.476 | 952 | 360 | 58,051 | 59,021 |

Across the three pairs, elapsed time fell 18.6% and output tokens fell 44.7%. Total tokens rose 36.2%. Cached inputs rose from 177,664 to 255,488, uncached inputs rose from 31,537 to 31,605 and shell calls rose from 13 to 20. This sample shows a generation-time advantage for this task. It does not establish lower billing costs or better correctness. The next comparison should give both workflows the same instruction to combine edits and the build into one shell call when possible.

For a separate local check, a prepared patch wrote the exact same two files. Over 21 timed runs per method with alternating order, the median patch process took 17.30 ms and the native command took 39.55 ms. The patch needed 3,456 characters and the command needed 83 characters excluding the executable. This measures process time with the text already prepared. The builder runs include generating that text.

### Mixed C# and VB.NET edits

In [five matched pairs](work/edit-trials.csv), builders changed two expressions in each of four C# and four VB.NET files. Three pairs used GPT-6.1 Terra and two used GPT-6.2 Sol. All ten sessions produced the expected files and passed both the requested build and an independent rebuild. Each pair ran concurrently. The direct and EditBear runs had the same file list and change requirements.

| Measure | Direct | EditBear |
| --- | ---: | ---: |
| Median seconds | 15.08 | 17.16 |
| Uncached input tokens | 36,191 | 26,289 |
| Cached input tokens | 232,832 | 254,464 |
| Output tokens | 2,076 | 2,391 |
| Total tokens | 271,099 | 283,144 |

EditBear reduced uncached input in all five pairs but took longer in four. The filename pattern option came afterward. In a local replay it shortened the command arguments from 258 to 157 characters. Eleven runs per form gave median execution times of 42.16 ms for explicit paths and 42.39 ms for patterns.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary edit --model gpt-6.1-terra --pairs 3 --parallel
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary edit --model gpt-6.2-sol --pairs 2 --parallel
~~~

### Filename patterns on the mixed-language task

[Five fresh pairs](work/pattern-trials.csv) compared direct edits with one EditBear invocation using `Current/Limit?.cs` and `Legacy/Limit?.vb`. Each pair ran concurrently. The harness checked both patterns and all eight changed paths in the successful command. All ten runs passed the source checks, build and independent rebuild. To repeat, change `--compare ordinary edit` above to `--compare ordinary patterns`.

| Pair | Model | Direct seconds | Patterns seconds | Direct tokens | Patterns tokens |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | Terra | 15.330 | 16.416 | 45,032 | 58,318 |
| 2 | Sol | 16.708 | 18.335 | 47,267 | 47,644 |
| 3 | Terra | 21.999 | 11.825 | 95,039 | 43,078 |
| 4 | Sol | 16.841 | 16.714 | 47,286 | 47,494 |
| 5 | Terra | 17.054 | 15.474 | 63,757 | 58,038 |

Patterns were faster in three pairs and used fewer total tokens in two. The median paired time saving was 0.127 seconds. Summed across all five pairs, direct edits used 258,944 cached input, 37,070 uncached input and 2,367 output tokens. Patterns used 217,344 cached input, 35,252 uncached input and 1,976 output tokens.

Pair 3 accounts for more than the entire aggregate token saving. Its direct run took six shell commands compared with two for EditBear. As a sensitivity check, the other four pairs together used 4.0% more total tokens with patterns. This sample does not establish a consistent cost or speed advantage. The earlier explicit-path results used different sessions, so comparing those totals cannot isolate the effect of shortening the paths.

### Token comparisons across models

The [18 verified trials](work/token-trials.csv) used three fresh sessions per model and workflow on the same two synthetic files. Within each round the three workflows ran concurrently. The direct workspace contained no EditBear binary. Both EditBear workflows used the same portable executable. All runs passed the file checks and independent rebuild. Token counts below are sums over three runs.

| Model | Workflow | Cached input | Uncached input | Output | Total |
| --- | --- | ---: | ---: | ---: | ---: |
| GPT-6.1 Terra | Direct | 144,768 | 23,269 | 1,351 | 169,388 |
| GPT-6.1 Terra | Grouped | 156,928 | 19,890 | 720 | 177,538 |
| GPT-6.1 Terra | Interactive | 136,832 | 21,097 | 900 | 158,829 |
| GPT-6.2 Sol | Direct | 167,936 | 27,160 | 2,726 | 197,822 |
| GPT-6.2 Sol | Grouped | 155,264 | 23,228 | 1,103 | 179,595 |
| GPT-6.2 Sol | Interactive | 159,872 | 16,944 | 799 | 177,615 |

Interactive YAML reduced total tokens in five of six matched trials. Both EditBear workflows reduced output tokens in every trial. The task supplied all names upfront, so this measures submitting YAML over stdin, without requiring the model to choose a later edit from live feedback. Cache hits vary, concurrent timings include contention, and token counts alone do not establish a billing difference.

To repeat on the development machine, run the following command once per model, substituting `gpt-6.2-sol` for the second run. Omit `--parallel` to run sessions sequentially.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --model gpt-6.1-terra --pairs 3 --compare ordinary grouped interactive --parallel
~~~

### Earlier two-workflow baseline

The type extraction benchmark runs the same small and large C# splits with a fresh Codex session for each workflow. It records the session's token usage and elapsed time through a successful build, then independently checks the written files and rebuilds. Run it with Python and an authenticated Codex CLI.

~~~powershell
python -B Benchmarks/compare_extract_types.py --cli bin/native/EditBear.exe --compare ordinary grouped --pairs 3
~~~

Three verified pairs on the two-source fixture using the Codex CLI default model gave the following results. Seconds include agent work and a successful build. Each result also passed independent content checks and a rebuild outside the timed interval.

| Pair | Direct seconds | Grouped seconds | Direct output tokens | Grouped output tokens | Direct total tokens | Grouped total tokens |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 23.820 | 27.703 | 620 | 498 | 58,359 | 83,543 |
| 2 | 25.036 | 21.602 | 688 | 507 | 55,934 | 55,590 |
| 3 | 27.492 | 22.999 | 546 | 501 | 57,491 | 58,846 |

The median fell from 25.036 to 22.999 seconds. Grouped runs used 1,506 output tokens versus 1,854 and 21,753 uncached input tokens versus 24,394. Cached input grew from 145,536 to 174,720. One grouped run read over 30,000 characters of shell output. These three pairs do not establish lower billing costs. Earlier setup attempts with Windows permission failures were excluded. The first verified direct run was retained while resolving the restricted-folder issue.

Add `--compare inline yaml` to compare the standalone command with a single YAML batch. The batch run includes writing the YAML file.

For a batch whose source paths and declaration names are already known, an agent can write the plan, apply it, and build in a single shell call. The changed-path report and build result provide the first verification. The benchmark compares this workflow with a regular batch using `--compare yaml yaml-one-call`.
