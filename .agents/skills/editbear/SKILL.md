---
name: editbear
description: Find code and tests together and batch C# and VB.NET edits offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source use bin/Release/net10.0/EditBear.dll.

Reuse supplied focus excerpts. Otherwise group `focus Method Type 'literal'` with any other needed reads in one shell call. Choose 2–5 existing names or literals. In PowerShell use rg -g for globs. Read method families with `inspect A.cs --overloads Load --next B.vb 'Save*'`. Use --constructor for C# constructors.

For custom behavior, patch code and regression tests together once the relevant logic and test pattern are clear. Use one checked batch for repetitive edits. Qualify new types across files. Keep `?` in declared parameter types. Preview wildcards, --map-all, add-using and deletes first.

~~~text
--summary edit A.cs --replace=2 old new --next B.vb --in 'Read(Integer)' --replace 25 50 --apply
edit 'Item*.cs' --replace-total old new --preview
~~~

`--replace` expects one match per file. For uneven counts apply `--replace-total=N` using the preview total. For #if count all branches in file-wide replacements. The limit is four symbols. See `--help change-signature rename propagate implement extract-types`. In Windows Git Bash prefix commands containing `//` or `///` arguments with `MSYS2_ARG_CONV_EXCL='//'`.

Prefix writes with --summary. Check exit status, paths and counts before continuing. Stop on access or encryption errors. Run requested tests after editing. Report builds separately. For verified EditBear writes end the final reply with one timed 🐻 line.
