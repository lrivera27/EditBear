---
name: editbear
description: Find C# and VB.NET code with its tests and batch mechanical edits offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source use bin/Release/net10.0/EditBear.dll.

## Bug fixes and features

1. Start from supplied focus excerpts. Otherwise run `focus SaveOrder OrderStore 'price <'` once with 2–5 existing names or literals to find code and tests together. Group any missing reads. In PowerShell use rg -g for globs. For method families use `inspect A.cs --overloads Load --next B.vb 'Save*'`. Use --constructor for C# constructors.
2. Once you know the logic and test pattern, write the implementation and regression tests together in one ordinary patch (Codex `apply_patch`). Use this path for handwritten code, including new test cases. Multi-target test projects can depend on references unavailable to the offline compiler.
3. Run the requested tests. They already build unless given --no-build.

## Mechanical edits

Use EditBear writes for repeated substitutions, renames, signature changes, mappings and generation. Group related changes. Qualify new types across files. Keep `?` in declared parameter types. Preview wildcards, --map-all, add-using and deletes first.

~~~text
--summary edit A.cs --replace=2 old new --next B.vb --in 'Read(Integer)' --replace 25 50 --apply
edit 'Item*.cs' --replace-total old new --preview
change-signature 'Job.Load(string)' --thread token --from CancellationToken.None --preview
~~~

--replace expects one match per file. Apply uneven counts with --replace-total=N using the preview total. For #if count all branches in file-wide replacements. The limit is four symbols. See `--help rename propagate implement extract-types`. In Windows Git Bash prefix commands containing `//` or `///` arguments with `MSYS2_ARG_CONV_EXCL='//'`.

Prefix writes with --summary. Check exit status, paths and counts before continuing. Resolve compiler errors before retrying. Stop on access or encryption errors. Report builds separately. For verified EditBear writes end the final reply with one timed 🐻 line.
