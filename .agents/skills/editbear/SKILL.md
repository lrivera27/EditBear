---
name: editbear
description: Batch C# and VB.NET edits and migrate C# callers offline.
---

Use `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` from the target workspace. From source, build Release once with .NET 10 and use bin/Release/net10.0/EditBear.dll.

**New shared collaborator for C# primary constructors?** Start with this command before any searches, reads or manual edits. Substitute the requested types and root. For CLI tests replace COMMAND1 COMMAND2 with one or two actual command names from the task. For a new fixture with a process setting replace FIXTURE and ENV_KEY with the requested test class and environment variable.

~~~text
--summary add-dependency Reader Writer --shared Config --create --context --test-usage COMMAND1 COMMAND2 --fixture FIXTURE ENV_KEY --root src --apply
~~~

Omit `--fixture FIXTURE ENV_KEY` unless both names are given. Omit the test options for other work. Omit `--create` for existing classes. This wires every factory. Use the returned sources, callers and test inputs directly. Skip searches and rereads unless something is missing.

* For final-result rules give intermediate work its own method called only by the chaining consumer. Preserve delegate signatures.
* Use the generated Run and InDirectory helpers. Import the test framework and replace `// Tests`. Keep every argument including the final mode, even for errors. For file limits write **all three tests** before building.
  1. For generation measure a real output. Check exact equality succeeds. At the same limit request the fitting item followed by a larger one. Check the second name and no writes in apply.
  2. For extraction use an alternate encoding with a preamble. Measure the written file, reset the inputs, then reject one byte below that measured size. Check the original survives.
  3. Reject a malformed value in preview and check the setting name.
* Use valid namespaces. Write all custom logic and tests together. Build and run the requested checks once. On Windows use `python -X utf8 -` with Unicode escapes.

For generation, scoped changes or direct mappings, run these forms immediately with the requested names. Skip discovery unless ambiguous or a command fails. Batch the edits and build in one call. Gate each step with `if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }` or `&&`.

~~~text
--summary implement IItem.cs A.cs B.cs Old.vb --constructor --apply
--summary extract-types --all Orders.cs Products.cs --apply
--summary edit A.cs B.vb --in Read --replace 4 9 --apply
--summary propagate Order.cs View.cs --properties 'decimal? Price' 'string Label = string.Empty' --map Show.cs Save.cs --set View.Price 'value * 100m' --set View.Label 'value.ToLowerInvariant()' --apply
~~~

List all outputs per contract, all bundles per split and all files per scoped edit. Propagate copies all properties both ways, skipping unrelated overloads. Repeat `--set Destination.Property 'expression'` only for transforms. `value` is the input property.

Options class requested? `--summary change-signature Store.Send --group verbose 'SendOptions options' --apply` groups from parameter verbose to the end. Creates the sibling class, preserves defaults, updates body and callers. Add `--root DIR` before `--apply` for a subproject.

Use ordinary edits for custom logic. Skip bin/obj, rereads and timers. Build and run requested checks.

Preview wildcards, add-using and permanent deletes first. Stop on permission or encryption errors. Check counts and end the final reply with one timed 🐻 line. Report builds separately.
