---
name: editbear
description: Optionally locate related C# and VB.NET code and tests or batch predictable semantic edits. Use ordinary tools for obvious local edits, custom logic, and new tests.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` with .NET 10. From source use bin/Release/net10.0/EditBear.dll.

## Choose the shorter path

- **Use ordinary tools by default.** For a known local edit, custom logic, a new test, or an unsupported change, read and patch directly. Do not build, look up, or invoke EditBear first just to try it.
- **Use EditBear where one supported operation replaces multiple steps.** Examples: rename a symbol across files, propagate a signature or property, or batch repeated mechanical changes. Prefer supplied excerpts; if you need to locate related code and tests together, `focus SaveOrder OrderStore 'price <'` can find them in one call. For known method families, `inspect A.cs --overloads Load --next B.vb 'Save*'` can replace whole-file reads. Use --constructor for C# constructors.
- **Mix tools in the same task.** Batch the mechanical part in EditBear, patch handwritten logic and tests directly, then review the diff and run the relevant tests. If EditBear refuses or lacks support, switch to a safe ordinary edit instead of retrying unless the cause is clear and one correction still saves work. Do not bypass access, encryption, or other safety refusals.

## Mechanical edits

When you choose EditBear for repeated substitutions, renames, signature changes, mappings or generation, group related changes into one write when possible. Qualify new types across files. Keep `?` in declared parameter types. Preview wildcards, --map-all, add-using and deletes first.

~~~text
--summary edit A.cs --replace=2 old new --next B.vb --in 'Read(Integer)' --replace 25 50 --apply
edit 'Item*.cs' --replace-total old new --preview
change-signature 'Job.Load(string)' --thread token --from CancellationToken.None --preview
~~~

--replace expects one match per file. Apply uneven counts with --replace-total=N using the preview total. For #if count all branches in file-wide replacements. The limit is four symbols. See `--help rename propagate implement extract-types`. In Windows Git Bash prefix commands containing `//` or `///` arguments with `MSYS2_ARG_CONV_EXCL='//'`.

Prefix writes with --summary. Check exit status, paths and counts before continuing. Do not retry compiler failures without a concrete fix. Stop on access or encryption errors. Report builds separately. For verified EditBear writes end the final reply with one timed 🐻 line.
