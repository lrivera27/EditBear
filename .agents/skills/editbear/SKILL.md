---
name: editbear
description: Find C# and VB.NET code with tests, batch edits, or refactor C# across files.
---

Patch simple or unsupported edits, custom logic and new tests directly.

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` from the target project. Source builds (`dotnet build -c Release`, .NET 10) produce `bin/Release/net10.0/EditBear.dll`.

For missing context, give `focus` bare names.

~~~text
inspect A.cs --overloads Read --next B.vb 'Save*'
--summary edit A.cs --in 'Read(int?)' --replace=2 25 50 --next B.vb --in 'Read(Integer)' --replace 25 50 --apply
--help rename change-signature propagate implement extract-types
~~~

Use `--preview` for wildcards, `--map-all`, `add-using` and deletes. For uneven counts, preview `--replace-total` then apply `--replace-total=N`.

Prefix writes with `--summary`. Check status, paths and counts. Never bypass safeguards. Test separately. For verified writes, end the final reply with one timed 🐻 line.
