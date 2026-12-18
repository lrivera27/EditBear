---
name: editbear
description: Batch C# and VB.NET edits and migrate C# callers offline.
---

Run `dotnet '${CLAUDE_SKILL_DIR}/EditBear.dll'` in the target workspace. From source, build Release once with .NET 10 and use bin/Release/net10.0/EditBear.dll.

Use known targets directly. Group edits with `--next`. For missing context use `inspect File.cs`, `callers Type.Method` or `--help COMMAND`. Get details with `COMMAND --help`.

~~~text
--summary edit A.cs B.vb --in Read --replace 25 50 --apply
edit Client.cs --in=8 'Get*' --replace 25 50 --preview
--summary implement IItem.cs A.cs B.vb --constructor --apply
--summary extract-types --all Orders.cs Products.cs --apply
--summary add-dependency Reader Writer --shared Config --create --context --apply
~~~

Preview wildcards, add-using and permanent deletes first. `--in=N` checks method count per file. `--replace=N` checks matches per selected method. Use signatures for overloads.

For shared C# dependencies start with the last example. Omit `--create` for an existing type. See `add-dependency --help` for test fixtures, `--help propagate change-signature` for mappings and options classes.

Write with `--summary` and `--apply`. Check paths and counts. Stop on permission or encryption errors. Build only on success. Report builds and tests separately and end the final reply with one timed 🐻 line.
