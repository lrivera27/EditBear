# Batch performance in EditBear

[Compare the code](https://github.com/lrivera27/EditBear/compare/705dd12...b4158da) · [Run the benchmark](../eng/compare_batches.py) · [Inspect every round](batch-results.csv)

On a generated C# client, preview and apply were **200.9× faster** and used **1/275 of the explicit command and output tokens**. This is a large single-file result. The [complete script](#what-changes-in-a-complete-script) includes file discovery, help and a build. With one method in each of two files the timing was essentially unchanged.

For a batch of independent method replacements, the text planner now parses the file once to select the methods and once to check the result. The test client has 992 `Get` methods and 992 `History` methods with identical limits. Only the `Get` limits should change. Preview resolves the pattern without writing. Apply checks the selection again and verifies the written bytes.

~~~powershell
dotnet $cli --summary edit Client.cs --in=992 'Get*' --replace 25 100 --preview
dotnet $cli --summary edit Client.cs --in=992 'Get*' --replace 25 100 --apply
~~~

The old CLI already accepted every method in one command. Its syntax was `--in GetAUDBRL --replace 25 100 --in GetAUDCAD --replace 25 100` and so on. The comparison uses **two process launches on both sides**, regardless of the number of edits.

## Elapsed time

The figures are medians of five rounds on Windows. Times include process startup, output capture and exit. For writes, each round adds the preview and apply times. The **same command** column uses the old arguments on the new executable. The **pattern** column uses the new syntax. All three write variants must produce exactly the expected bytes.

| Task | Build | Previous | Same command | Pattern | CLI speedup | Speedup through build |
|---|---|---:|---:|---:|---:|---:|
| Loose C# · 992 | Managed | 52.459 s | 0.270 s | 0.261 s | 200.9× | 31.5× |
| Loose C# · 992 | Native | 60.635 s | 0.296 s | 0.293 s | 207.1× | 35.4× |
| VB.NET · 992 | Managed | 76.845 s | 0.364 s | 0.360 s | 213.5× | 57.4× |
| VB.NET · 992 | Native | 86.761 s | 0.335 s | 0.312 s | 278.2× | 68.6× |
| C# project · 992 | Managed | 51.137 s | 1.605 s | 1.633 s | 31.3× | 17.5× |
| C# project · 992 | Native | 56.597 s | 0.784 s | 0.770 s | 73.5× | 27.2× |
| Mixed · 1 each | Managed | 0.593 s | 0.594 s | 0.598 s | 0.99× | 1.00× |
| Mixed · 1 each | Native | 0.203 s | 0.201 s | 0.201 s | 1.01× | 1.00× |
| Mixed · 16 each | Managed | 0.672 s | 0.619 s | 0.621 s | 1.08× | 1.03× |
| Mixed · 16 each | Native | 0.261 s | 0.231 s | 0.230 s | 1.14× | 1.02× |
| Mixed · 128 each | Managed | 3.567 s | 0.768 s | 0.781 s | 4.57× | 2.21× |
| Mixed · 128 each | Native | 2.492 s | 0.323 s | 0.325 s | 7.67× | 2.17× |
| C# rename · 768 | Managed | 20.874 s | 20.840 s | 1.484 s | 14.1× | 8.87× |
| C# rename · 768 | Native | 19.920 s | 19.583 s | 0.701 s | 28.4× | 12.5× |

For loose C#, the identical command is **194.5× faster**. The method pattern takes that to **200.9×**. Even the fastest previous run (52.409 s) divided by the slowest pattern run (0.262 s) exceeds 199×. Including the independent build changes the medians to 53.901 s and 1.711 s. In a C# project, the compiler check adds work to both versions. The same edit there is 31.3× faster before the independent build and 17.5× faster through it.

## Token counts

This table shows the managed runs. Each token count covers the text sent to and received from the CLI. Commands start with `dotnet $cli` for the DLL and `& $cli` for native. Counts include both commands for a write, the actual output with line endings normalized to LF, and any timing digits. The skill column adds one load of the corresponding repository template, 782 tokens before and 150 after. The path in an installed skill can change that count.

| Task | Previous CLI | Compact CLI | CLI reduction | Previous with skill | Compact with skill | Reduction with skill |
|---|---:|---:|---:|---:|---:|---:|
| Loose C# · 992 | 24,200 | 88 | 275.0× | 24,982 | 238 | 105.0× |
| VB.NET · 992 | 24,204 | 93 | 260.3× | 24,986 | 243 | 102.8× |
| C# project · 992 | 24,200 | 88 | 275.0× | 24,982 | 238 | 105.0× |
| Mixed · 1 each | 95 | 117 | 0.81× | 877 | 267 | 3.28× |
| Mixed · 16 each | 440 | 117 | 3.76× | 1,222 | 267 | 4.58× |
| Mixed · 128 each | 3,115 | 117 | 26.6× | 3,897 | 267 | 14.6× |
| C# rename · 768 | 50,684 | 148 | 342.5× | 51,466 | 298 | 172.7× |
| C# callers · 768 | 42,823 | 26 | 1647.0× | 43,605 | 176 | 247.8× |

In the managed C# example, the previous commands contributed 24,172 tokens and the two reports contributed 28. The compact commands contributed 50 tokens and their reports contributed 38, including the new preview count. Keeping the old arguments on the new executable still cost 24,199 tokens. The shorter selector accounts for the token saving.

These measurements exclude model reasoning, tool envelopes, cache effects, extra help requests and billing. For C# callers, the detailed and aggregate reports answer different questions. Use a count only if the total is sufficient. A single exact edit can be shorter than a guarded pattern.

### What if a script generates the old arguments?

For the two large managed file edits, a separate PowerShell control uses `Select-String` on the fixture's uniform method headers, checks the method count and generates the old arguments. The harness verifies the argument list against the explicit command. It then runs each complete PowerShell script, checks every file and builds the project. Each script gates apply on preview success. The following rows count the script once plus captured output, with no skill. These are single control runs.

| File | PowerShell command | Script tokens | Output tokens | Total tokens | Shell and CLI |
|---|---|---:|---:|---:|---:|
| C# | Generate old arguments | 121 | 28 | 149 | 52.820 s |
| C# | Use the pattern | 63 | 38 | 101 | 0.444 s |
| VB.NET | Generate old arguments | 124 | 30 | 154 | 77.136 s |
| VB.NET | Use the pattern | 65 | 41 | 106 | 0.533 s |

For C#, the script control cuts the text comparison to **149 versus 101 tokens**. That is a 32% saving. Generating the long argument list locally already avoids sending most of it through the model. The original CLI still has to process all 992 edits.

## What changes in a complete script?

[Run the full workflow](../eng/compare_batch_workflow.py) · [Inspect every script run](workflow-results.csv)

This comparison uses the **C# project** with 992 target methods and a second file to leave alone. Each script locates the file containing the client class and ends with a fresh Release build. The EditBear scripts print the skill and the output of `--help edit in`, preview the edit and apply it. The direct script uses a regular expression tailored to this exact layout, checks the number of matches and rereads the result. The harness separately checks every source byte and the existence of the build output.

| Managed workflow | Start through build | Script tokens | Output tokens | Total text tokens |
|---|---:|---:|---:|---:|
| Previous, generated arguments | 51.438 s | 227 | 1,029 | 1,256 |
| Updated, generated arguments | 3.249 s | 227 | 565 | 792 |
| Updated, method pattern | 3.156 s | 166 | 576 | 742 |
| Direct PowerShell | 1.670 s | 237 | 28 | 265 |

Against the previous scripted command, the pattern workflow was **16.3× faster** and used **40.9% fewer text tokens**. The direct script had the shortest time and text on this fixed layout. It depends on exact source formatting and relies on the subsequent build for compilation.

Each script ran four times, once in each order position. These medians include PowerShell startup, discovery, output, restore and build, plus skill and help where used. The text includes scripts and captured output, with the skill in the output once. The harness supplies the paths in `$cli` and `$skill`. The scripts were prepared in advance. No agent decisions or retry time were simulated.

## Counting calls

The previous command lists each location and a total for each of 768 methods. The same command on the new build produces the same detailed report. For a question that needs only the combined total, `callers 'Api.Get*' --count` returns 1,536 explicit calls across the 768 members. It omits locations and per-method totals.

| Build | Previous detailed | Same command | Count only | Previous tokens | Count tokens |
|---|---:|---:|---:|---:|---:|
| Managed | 1.170 s | 0.353 s | 0.351 s | 42,823 | 26 |
| Native | 0.793 s | 0.146 s | 0.142 s | 42,822 | 25 |

## Lookups on EditBear's own code

[Replay these commands](../eng/replay_lookups.py) · [Inspect every lookup round](lookup-results.csv)

The input is the previous main revision's source ZIP. Each of the first three commands searches for 183 distinct C# file stems, excluding `Program`. The last uses 33 qualified `Execute` selectors, including declared parameter types for overloads. Each command groups its selectors with `--next`. A replay must match the previous report exactly after line-ending normalization. Adding `--count` must return all the original per-selector totals in order. Neither search may change the source files.

| Command | Build | Previous | Same command | Counts | Detailed tokens | Count tokens |
|---|---|---:|---:|---:|---:|---:|
| `find` | Managed | 0.105 s | 0.105 s | 0.100 s | 20,189 | 2,603 |
| `find` | Native | 0.106 s | 0.104 s | 0.103 s | 20,188 | 2,602 |
| `definitions` | Managed | 0.105 s | 0.103 s | 0.099 s | 4,972 | 2,603 |
| `definitions` | Native | 0.106 s | 0.104 s | 0.104 s | 4,971 | 2,602 |
| `references` | Managed | 0.104 s | 0.103 s | 0.099 s | 17,966 | 2,603 |
| `references` | Native | 0.104 s | 0.104 s | 0.104 s | 17,965 | 2,602 |
| `callers` | Managed | 0.547 s | 0.400 s | 0.404 s | 2,246 | 713 |
| `callers` | Native | 0.242 s | 0.186 s | 0.187 s | 2,245 | 712 |

On the real source tree, the managed `callers` time went from 547 ms to 400 ms for identical reports. The simple name searches showed little timing difference. For `find`, keeping only totals cut the managed command and output from 20,189 to 2,603 tokens.

## Correctness checks

The source downloads for both revisions built offline with empty NuGet package caches. On the measured version, the managed suite passed 1,453 tests on Windows and 1,445 on Ubuntu. Three cases did not run on Windows and eleven did not run on Ubuntu. Matching test names across platforms showed that all 1,456 cases passed on at least one platform.

The optional Windows native suite passed 1,450 cases and skipped three. Three ASP.NET discovery tests failed on **both** revisions. They need automatic discovery of the shared framework or targeting pack. The two service cases that supply explicit assembly references passed on both. This limitation is outside the measured workloads.

## What the benchmark checks

- The method fixtures use the 992 ordered pairs of 32 distinct three-letter codes. Each pair has one target and one control method. A file-wide replacement would change both, as well as version text in comments and strings. Each selected code literal must change from 25 to 100. A smaller fixture takes the first N pairs.
- `cs` is a loose C# file during both commands. The harness adds its project for the independent build. `project` includes that project throughout, so EditBear runs its C# compiler check. `vb` has a VB project and uses EditBear's VB syntax checks. `mixed` includes both projects and applies the requested number of changes in **each** language.
- `rename` changes 768 members on a C# class. Every method has an interface declaration, a call through that interface and a call through the concrete type. An unrelated class uses the same names. The harness checks the class, interface, both callers and untouched files. The old request uses one `refactor` command with `--then` per phase. The new request uses `rename 'Api.Get*' 'Fetch*' --expect 768`. The smaller limit keeps the original command under the Windows command-line length limit.
- `callers` uses the same C# source. Each baseline query is grouped with `--next`. The detailed replay must preserve all 768 per-member totals and the complete report. `callers 'Api.Get*' --count` must return the aggregate of 1,536 explicit calls. Every query must leave the sources untouched.
- Each synthetic batch trial starts with fresh files. The harness compares paths and bytes after preview, apply or lookup, checks exit status and verification messages and runs a separate Release build. Replays must preserve standard output apart from the write timer. Fixture creation, independent comparisons, tokenization and builds are outside the CLI timer. The time through build uses the median of each trial's combined CLI and build durations.
- Rounds 1, 3 and 5 run baseline, replay, pattern. Rounds 2 and 4 reverse that order. The benchmark runs the variants serially. Each timed CLI command starts a new process. Timings depend on the machine, file structure and host load.

The baseline is [705dd12](https://github.com/lrivera27/EditBear/commit/705dd12d1e3550a4f12c90b7f374331d45c44a63). The measured implementation is [b4158da](https://github.com/lrivera27/EditBear/commit/b4158da89211e1615ca969b9852014fe39ea26b0). The managed builds use their source exports with empty package caches. The optional Windows x64 Native AOT builds use the corresponding full checkouts. Development measurements are excluded.

The benchmark machine ran Windows 11 x64 on an Intel Core i7-13700K with 24 logical processors, .NET SDK 10.0.102, runtime 10.0.2 and Python 3.14.5. The optional script comparison used PowerShell 7.7.0. The harness uses the [local o200k_base counter](../eng/refactor_tokens.py) with a SHA-256 checked vocabulary. The recorded command and output counts were also checked with tiktoken 0.14.0.

## Reproduce

Use a full clone containing the benchmark scripts and both revisions, the .NET 10 SDK, Python 3.10 or later, PowerShell 7.4 or newer and a local `o200k_base.tiktoken` file. Development tools and results are excluded from the CLI source ZIP. Set `$vocab` to the local vocabulary path. These PowerShell commands build both managed versions in a new temporary directory.

~~~powershell
$root = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
foreach ($revision in '705dd12', 'b4158da') {
    git archive --format=zip --output="$root/$revision.zip" $revision
    if ($LASTEXITCODE -ne 0) { throw "Export failed" }
    Expand-Archive -LiteralPath "$root/$revision.zip" -DestinationPath "$root/$revision"
    dotnet build "$root/$revision/EditBear.csproj" -c Release -p:RestorePackagesPath="$root/cache-$revision"
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
}
$old = "$root/705dd12/bin/Release/net10.0/EditBear.dll"
$new = "$root/b4158da/bin/Release/net10.0/EditBear.dll"
$skill = '.agents/skills/editbear/SKILL.md'
python eng/compare_batches.py $old $new $vocab --task cs --size 992 --rounds 5 --skills "$root/705dd12/$skill" "$root/b4158da/$skill" --powershell-control --json "$root/cs.json"
if ($LASTEXITCODE -ne 0) { throw "Comparison failed" }
python eng/replay_lookups.py $old $new $vocab --rounds 5 --json "$root/lookups.json"
if ($LASTEXITCODE -ne 0) { throw "Replay failed" }
python eng/compare_batch_workflow.py $old $new $vocab --skills "$root/705dd12/$skill" "$root/b4158da/$skill" --json "$root/workflow.json"
~~~

Use `--task vb` for VB.NET, `--task project` for checked C#, or `--task mixed --size 16` for a smaller run. For `--task rename` and `--task callers` omit `--size` to use 768. Omit `--powershell-control` outside the two managed file controls. To compare native builds use two full checkouts and publish each with `dotnet publish -c Release -r win-x64 -p:PublishProfile=Native`. Pass the resulting `bin/native/EditBear.exe` paths instead of the DLLs.

The batch JSON contains the per-phase output, counts, timings, binary and fixture hashes and ratios. In the batch CSV, `size` means methods per file or selected API members. `order` is the position in that round. `cli_ms` sums the measured CLI phases. Add `build_ms` for time through the independent build. Add `command_tokens` and `output_tokens` for CLI text or include `skill_tokens` once for a fresh template.
